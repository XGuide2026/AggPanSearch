using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.PanTool.Quark;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Business.PanManage.Quark
{
    /// <summary>
    /// 描 述：前台用户"一键转存并分享"任务执行器。
    /// 数据源：pan_source 表启用资源（Status=1 且 IsDelete!=1）；
    /// Cookie 由调用方传入 pan_invitecookie 记录 ID（Runner 内解密并校验手机号归属）；
    /// 判重：pan_source_share 中同一用户（PanInviteExportId）+ 同一原始链接（pan_source.Url）已存在则跳过；
    /// 转存一个分享一个，写入 pan_source_share（字段来自 pan_source，另带 Mobile/PanInviteExportId）。
    /// 与后台采集转存（QuarkPanTransferRunner）互不干扰：任务注册表、网盘账号各自独立。
    /// </summary>
    public sealed class QuarkSourceShareTransferRunner
    {
        /// <summary>「夸克默认转存目录」配置项 key。</summary>
        private const string TransferFolderConfKey = "quark_transfer_dir";

        /// <summary>配置项为空时的一级目录回退值。</summary>
        private const string DefaultTargetFolderName = "采集资源";

        private const int ItemDelayMs = 400;
        private const int MaxTitleLength = 255;
        private const int MaxDescriptionLength = 255;
        private const int MaxContentLength = 1000;
        private const int MaxTextLength = 2000;

        private readonly PanSourceService panSourceService = new PanSourceService();
        private readonly PanSourceShareService panSourceShareService = new PanSourceShareService();
        private readonly PanInviteExportService panInviteExportService = new PanInviteExportService();
        private readonly PanSourceCategoryBLL panSourceCategoryBLL = new PanSourceCategoryBLL();
        private readonly PanConfBLL panConfBLL = new PanConfBLL();

        /// <summary>在后台线程启动转存任务。</summary>
        public static void Start(string jobId, long cookieRecordId, string mobile, CancellationToken token)
        {
            QuarkSourceShareTransferRunner runner = new QuarkSourceShareTransferRunner();
            _ = Task.Run(() => runner.RunAsync(jobId, cookieRecordId, mobile, token), CancellationToken.None);
        }

        private async Task RunAsync(string jobId, long cookieRecordId, string mobile, CancellationToken token)
        {
            try
            {
                QuarkPanTransferState state = QuarkSourceShareTransferJobManager.Get(jobId);
                if (state == null || state.Items.Count == 0)
                {
                    FinishFailed(jobId, "转存任务不存在或已失效");
                    return;
                }
                List<long> ids = state.Items.Select(t => t.Id).ToList();

                // Cookie 来自用户的 pan_invitecookie 记录：校验手机号归属后解密
                PanInviteExportEntity record = await panInviteExportService.GetEntity(cookieRecordId).ConfigureAwait(false);
                if (record == null)
                {
                    FinishFailed(jobId, "所选网盘Cookie记录不存在或已被删除，请重新选择");
                    return;
                }
                if (!string.IsNullOrWhiteSpace(mobile)
                    && !string.Equals((record.Mobile ?? string.Empty).Trim(), mobile.Trim(), StringComparison.Ordinal))
                {
                    FinishFailed(jobId, "所选网盘Cookie与当前手机号不匹配，请重新选择");
                    return;
                }
                string cookie;
                try
                {
                    cookie = SecurityHelper.AESDecryptFromBase64(record.Cookie ?? string.Empty);
                }
                catch (Exception ex)
                {
                    LogHelper.Error(ex);
                    FinishFailed(jobId, "网盘Cookie解密失败，请重新上传网盘Cookie");
                    return;
                }
                if (string.IsNullOrWhiteSpace(cookie))
                {
                    FinishFailed(jobId, "网盘Cookie内容为空，请重新上传网盘Cookie");
                    return;
                }

                QuarkTransferClient client = new QuarkTransferClient(cookie);
                LogHelper.Info(string.Format(
                    "前台转存开始：手机号 {0}，Cookie 长度 {1}，含 __puus={2}",
                    mobile,
                    cookie.Length,
                    cookie.Contains("__puus", StringComparison.OrdinalIgnoreCase)));
                string accountInfo;
                try
                {
                    accountInfo = await client.CheckCookieAsync(token);
                }
                catch (QuarkPanException ex) when (ex.CookieInvalid)
                {
                    FinishFailed(jobId, "所选网盘Cookie已失效，请重新上传：" + ex.Message);
                    return;
                }
                catch (QuarkPanException ex)
                {
                    LogHelper.Error(ex);
                    FinishFailed(jobId, "网盘账号校验失败：" + ex.Message);
                    return;
                }

                string targetFolderName = SanitizeFolderName(await GetTargetFolderNameAsync());
                if (targetFolderName.Length == 0)
                {
                    targetFolderName = DefaultTargetFolderName;
                }
                UpdateMessage(jobId, "登录态正常（" + accountInfo + "），正在准备目录「" + targetFolderName + "」");

                string parentFid;
                try
                {
                    parentFid = await client.EnsureTopFolderAsync(targetFolderName, token);
                }
                catch (QuarkPanException ex) when (ex.CookieInvalid)
                {
                    FinishFailed(jobId, "所选网盘Cookie已失效，请重新上传：" + ex.Message);
                    return;
                }
                catch (QuarkPanException ex)
                {
                    FinishFailed(jobId, "准备网盘目录「" + targetFolderName + "」失败：" + ex.Message);
                    return;
                }

                List<PanSourceEntity> records = await panSourceService.GetListByIds(ids);
                Dictionary<long, PanSourceEntity> recordMap = new Dictionary<long, PanSourceEntity>();
                foreach (PanSourceEntity item in records)
                {
                    if (item.Id != null)
                    {
                        recordMap[item.Id.Value] = item;
                    }
                }
                // 分类名称一次取全量后内存映射，避免逐条查库
                Dictionary<long, string> categoryNameMap = await GetCategoryNameMapAsync();
                // (父目录 fid + 分类名) → 子目录 fid，同一批内只解析一次
                Dictionary<string, string> folderFidCache = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (long id in ids)
                {
                    token.ThrowIfCancellationRequested();

                    PanSourceEntity source;
                    if (!recordMap.TryGetValue(id, out source))
                    {
                        QuarkSourceShareTransferJobManager.UpdateItem(
                            jobId, id, QuarkPanTransferItem.StatusFailed, "本地资源不存在，可能已被删除", string.Empty);
                        continue;
                    }

                    string status = QuarkPanTransferItem.StatusFailed;
                    string message = string.Empty;
                    string shareUrl = string.Empty;
                    try
                    {
                        string categoryName = GetCategoryName(source, categoryNameMap);
                        TransferOutcome outcome = await TransferOneAsync(
                            client, source, cookieRecordId, mobile, parentFid, targetFolderName, categoryName, folderFidCache, token);
                        status = outcome.Status;
                        message = outcome.Message;
                        shareUrl = outcome.ShareUrl;
                    }
                    catch (QuarkPanException ex) when (ex.CookieInvalid)
                    {
                        throw;
                    }
                    catch (QuarkPanException ex)
                    {
                        status = QuarkPanTransferItem.StatusFailed;
                        message = ex.Message;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error(ex);
                        status = QuarkPanTransferItem.StatusFailed;
                        message = "转存异常：" + ex.Message;
                    }

                    QuarkSourceShareTransferJobManager.UpdateItem(jobId, id, status, message, shareUrl);
                    await Task.Delay(ItemDelayMs, token).ConfigureAwait(false);
                }

                QuarkPanTransferState final = QuarkSourceShareTransferJobManager.Get(jobId);
                string summary = final == null
                    ? "转存完成"
                    : string.Format("转存完成：共 {0} 条，成功 {1} 条，跳过 {2} 条，失败 {3} 条",
                        final.Total, final.Succeeded, final.Skipped, final.Failed);
                QuarkSourceShareTransferJobManager.Finish(jobId, QuarkSourceShareTransferJobManager.StatusSucceeded, summary);
            }
            catch (OperationCanceledException)
            {
                QuarkSourceShareTransferJobManager.Finish(
                    jobId, QuarkSourceShareTransferJobManager.StatusCanceled, "转存已取消，已完成条目的分享记录保留");
            }
            catch (QuarkPanException ex) when (ex.CookieInvalid)
            {
                FinishFailed(jobId, "所选网盘Cookie已失效，转存已中止：" + ex.Message);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                FinishFailed(jobId, "转存失败：" + ex.Message);
            }
        }

        /// <summary>单条资源的处理结果。</summary>
        private sealed class TransferOutcome
        {
            public string Status { get; set; } = QuarkPanTransferItem.StatusFailed;

            public string Message { get; set; } = string.Empty;

            public string ShareUrl { get; set; } = string.Empty;
        }

        /// <summary>
        /// 处理单条本地资源：解析链接 → 判重（同用户同链接）→ 转存到目标目录 →
        /// 等待任务 → 创建永久分享 → 写入 pan_source_share。
        /// 非夸克链接、已转存过、空分享等按「跳过」返回，不视为失败。
        /// </summary>
        private async Task<TransferOutcome> TransferOneAsync(
            QuarkTransferClient client,
            PanSourceEntity source,
            long cookieRecordId,
            string mobile,
            string parentFid,
            string targetFolderName,
            string categoryName,
            Dictionary<string, string> folderFidCache,
            CancellationToken token)
        {
            string resourceUrl = (source.Url ?? string.Empty).Trim();
            if (!QuarkShareLink.TryParse(resourceUrl, out QuarkShareLink link, out string parseError))
            {
                return new TransferOutcome
                {
                    Status = QuarkPanTransferItem.StatusSkipped,
                    Message = parseError,
                };
            }

            // 判重：同一用户（PanInviteExportId）+ 同一原始链接（pan_source.Url）已存在则跳过
            bool exists = await panSourceShareService.ExistsByOriginalUrl(cookieRecordId, link.RawUrl).ConfigureAwait(false);
            if (exists)
            {
                return new TransferOutcome
                {
                    Status = QuarkPanTransferItem.StatusSkipped,
                    Message = "该资源已转存过，跳过（可查看历史转存记录）",
                };
            }

            QuarkShareToken shareToken = await client.GetShareTokenAsync(link, token);
            List<QuarkShareFile> files = await client.GetShareFilesAsync(link, shareToken.Stoken, token);
            if (files.Count == 0)
            {
                return new TransferOutcome
                {
                    Status = QuarkPanTransferItem.StatusSkipped,
                    Message = "分享内没有可转存的文件（可能已失效）",
                };
            }

            // 目标目录：一级为「采集资源」，二级为资源分类（分类为空时直接存一级目录）
            string folderFid = await ResolveTargetFolderFidAsync(
                client, parentFid, categoryName, folderFidCache, token);

            string taskId = await client.SaveAsync(link, shareToken.Stoken, folderFid, files, token);
            QuarkTaskResult taskResult = await client.WaitTaskAsync(taskId, token);
            string fid = taskResult.TopFids.FirstOrDefault() ?? string.Empty;
            if (fid.Length == 0)
            {
                return new TransferOutcome
                {
                    Status = QuarkPanTransferItem.StatusFailed,
                    Message = "转存已完成但未返回文件 ID，无法创建分享（文件可能已在网盘中）",
                };
            }

            string title = ResolveTitle(source, shareToken, files);
            string shareUrl = await client.CreateShareAsync(fid, title, token);
            // 自检：服务端偶发"任务成功但分享未生效"，避免把不可用链接写进用户分享记录
            string shareWarning = await client.VerifyShareAsync(shareUrl, token);

            PanSourceShareEntity entity = BuildShareEntity(source, title, shareUrl, link.RawUrl, fid, cookieRecordId, mobile);
            await panSourceShareService.SaveTransfer(entity);

            string folderPath = categoryName.Length == 0
                ? targetFolderName
                : targetFolderName + "/" + categoryName;
            return new TransferOutcome
            {
                Status = QuarkPanTransferItem.StatusSucceeded,
                Message = shareWarning.Length == 0
                    ? "转存并分享成功（已存入「" + folderPath + "」）：" + shareUrl
                    : "转存并分享成功（已存入「" + folderPath + "」）：" + shareUrl
                        + "（提示：分享自检未通过 - " + shareWarning + "，请到夸克「我的分享」确认）",
                ShareUrl = shareUrl,
            };
        }

        /// <summary>读取「夸克默认转存目录」配置值；未配置或为空时回退为「采集资源」。</summary>
        private async Task<string> GetTargetFolderNameAsync()
        {
            var conf = await panConfBLL.GetConfValues(new List<string> { TransferFolderConfKey });
            string name = string.Empty;
            if (conf != null && conf.Data != null)
            {
                conf.Data.TryGetValue(TransferFolderConfKey, out name);
            }
            name = (name ?? string.Empty).Trim();
            return name.Length == 0 ? DefaultTargetFolderName : name;
        }

        /// <summary>一次性读取全部分类，构建 分类Id → 分类名称 映射（表数据量小）。</summary>
        private async Task<Dictionary<long, string>> GetCategoryNameMapAsync()
        {
            Dictionary<long, string> map = new Dictionary<long, string>();
            try
            {
                TData<List<PanSourceCategoryEntity>> result =
                    await panSourceCategoryBLL.GetList(new PanSourceCategoryListParam());
                if (result == null || result.Data == null)
                {
                    return map;
                }
                foreach (PanSourceCategoryEntity item in result.Data)
                {
                    if (item.Id != null && item.Id.Value > 0)
                    {
                        map[item.Id.Value] = (item.Name ?? string.Empty).Trim();
                    }
                }
            }
            catch (Exception ex)
            {
                // 分类读取失败不影响转存主流程，全部按无分类处理
                LogHelper.Error(ex);
            }
            return map;
        }

        /// <summary>取资源所属分类名称；未分类或分类已被删除时返回空字符串。</summary>
        private static string GetCategoryName(PanSourceEntity record, Dictionary<long, string> categoryNameMap)
        {
            if (record.SourceCategoryId == null || record.SourceCategoryId.Value <= 0)
            {
                return string.Empty;
            }
            return categoryNameMap.TryGetValue(record.SourceCategoryId.Value, out string name)
                ? (name ?? string.Empty).Trim()
                : string.Empty;
        }

        /// <summary>
        /// 解析本条资源的转存目录 fid：分类名有效时取（或创建）一级目录下的分类子目录，否则直接用一级目录。
        /// 同一批任务内按「父 fid + 分类名」缓存，避免重复请求网盘。
        /// </summary>
        private static async Task<string> ResolveTargetFolderFidAsync(
            QuarkTransferClient client,
            string parentFid,
            string categoryName,
            Dictionary<string, string> folderFidCache,
            CancellationToken token)
        {
            string folderName = SanitizeFolderName(categoryName);
            if (folderName.Length == 0 || string.IsNullOrWhiteSpace(parentFid))
            {
                return parentFid;
            }
            string cacheKey = parentFid + "|" + folderName;
            if (folderFidCache.TryGetValue(cacheKey, out string cached) && !string.IsNullOrEmpty(cached))
            {
                return cached;
            }
            string fid = await client.EnsureChildFolderAsync(parentFid, folderName, token);
            folderFidCache[cacheKey] = fid;
            return fid;
        }

        /// <summary>净化网盘文件夹名称：去掉首尾空白与点、把非法字符替换为下划线并限长。</summary>
        private static string SanitizeFolderName(string name)
        {
            return QuarkFolderName.Sanitize(name);
        }

        /// <summary>标题优先用本地资源名称，其次分享标题，最后用文件名。</summary>
        private static string ResolveTitle(
            PanSourceEntity record,
            QuarkShareToken shareToken,
            List<QuarkShareFile> files)
        {
            string title = Truncate(record.Title, MaxTitleLength);
            if (title.Length == 0)
            {
                title = Truncate(shareToken.Title, MaxTitleLength);
            }
            if (title.Length == 0 && files.Count > 0)
            {
                title = Truncate(files[0].FileName, MaxTitleLength);
            }
            return title.Length == 0 ? "资源分享" : title;
        }

        /// <summary>
        /// 组装写入 pan_source_share 的实体：字段来自 pan_source（本地资源），
        /// 另带 Mobile（用户手机号）与 PanInviteExportId（网盘Cookie记录ID，即用户转存的账号）。
        /// </summary>
        private static PanSourceShareEntity BuildShareEntity(
            PanSourceEntity record,
            string title,
            string shareUrl,
            string originalUrl,
            string fid,
            long cookieRecordId,
            string mobile)
        {
            return new PanSourceShareEntity
            {
                Title = Truncate(title, MaxTitleLength),
                Url = shareUrl,
                OriginalUrl = Truncate(originalUrl, MaxContentLength),
                Fid = fid,
                Code = Truncate(record.Code, MaxDescriptionLength),
                Content = Truncate(record.Content, MaxContentLength),
                IsType = record.IsType ?? 0,
                IsUser = 1,
                Status = 1,
                IsDelete = 0,
                IsTop = record.IsTop,
                IsTime = record.IsTime,
                PageViews = record.PageViews,
                Sort = record.Sort,
                // 转存保留本地资源的分类归属（pan_source_category 主键，int 列）
                SourceCategoryId = record.SourceCategoryId,
                VodContent = Truncate(record.VodContent, MaxTextLength),
                VodPic = Truncate(record.VodPic, MaxContentLength),
                FileCount = record.FileCount,
                FileSize = record.FileSize,
                ShareValidityPeriod = Truncate(record.ShareValidityPeriod, MaxDescriptionLength),
                Mobile = mobile,
                PanInviteExportId = cookieRecordId,
            };
        }

        private static void FinishFailed(string jobId, string message)
        {
            QuarkSourceShareTransferJobManager.Finish(jobId, QuarkSourceShareTransferJobManager.StatusFailed, message);
        }

        private static void UpdateMessage(string jobId, string message)
        {
            QuarkSourceShareTransferJobManager.Update(jobId, state => state.Message = message);
        }

        /// <summary>按数据库字段长度截断（varchar 按字符数计）。</summary>
        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            string text = value.Trim();
            return text.Length <= maxLength ? text : text.Substring(0, maxLength);
        }
    }
}