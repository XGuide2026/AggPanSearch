using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AggPanSearch.Business.PanManage;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.PanTool.Quark;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Business.PanManage.Quark
{
    /// <summary>
    /// 描 述：「检查分类」结果（前台"一键转存并分享"面板使用）。
    /// </summary>
    public sealed class QuarkFolderCheckResult
    {
        /// <summary>检查是否通过</summary>
        public bool Success { get; set; }

        /// <summary>结果说明（失败时为可直接展示给用户的提示）</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>网盘中待检查的目录名（默认「采集资源」）</summary>
        public string TargetFolderName { get; set; } = string.Empty;

        /// <summary>「采集资源」下的子文件夹数量</summary>
        public int FolderCount { get; set; }

        /// <summary>后台「资源分类」名称清单（已启用）</summary>
        public List<string> Categories { get; set; } = new List<string>();

        /// <summary>网盘中缺失的分类名称</summary>
        public List<string> Missing { get; set; } = new List<string>();

        /// <summary>「采集资源」文件夹下的子文件夹名称清单（按网盘返回顺序）</summary>
        public List<string> FolderNames { get; set; } = new List<string>();

        /// <summary>根目录是否存在「采集资源」文件夹</summary>
        public bool HasTargetFolder { get; set; }

        /// <summary>实际命中的记录主键（前端传来的 id 可能因 JS 精度丢失被修正过）</summary>
        public long RecordId { get; set; }

        /// <summary>本次检查的执行时间（落库到 CheckCategoryTime 列）</summary>
        public DateTime CheckTime { get; set; }
    }

    /// <summary>
    /// 描 述：「检查分类」业务逻辑。
    /// 流程：用选中的网盘Cookie（pan_invitecookie 记录）读取该网盘根目录 →
    /// 校验是否存在「采集资源」文件夹 → 读取其下子文件夹 →
    /// 与后台「资源分类」（pan_source_category）名称逐一比对，缺失即检查失败。
    /// </summary>
    public sealed class QuarkFolderCheckService
    {
        /// <summary>「夸克默认转存目录」配置项 key（与转存任务共用同一目录名）。</summary>
        private const string TransferFolderConfKey = "quark_transfer_dir";

        /// <summary>配置项为空时的一级目录回退值。</summary>
        private const string DefaultTargetFolderName = "采集资源";

        /// <summary>失败提示中最多列出的缺失分类数量。</summary>
        private const int MaxMissingDisplay = 10;

        /// <summary>检查结果摘要中最多列出的文件夹名称数量。</summary>
        private const int MaxFolderNameDisplay = 30;

        private readonly PanInviteExportService panInviteExportService = new PanInviteExportService();
        private readonly PanSourceCategoryBLL panSourceCategoryBLL = new PanSourceCategoryBLL();
        private readonly PanConfBLL panConfBLL = new PanConfBLL();

        /// <summary>
        /// 执行检查。
        /// </summary>
        /// <param name="recordId">下级上传的网盘Cookie记录 id</param>
        /// <param name="mobile">当前用户手机号（用于校验记录归属，防越权读取他人Cookie）</param>
        /// <param name="token">取消令牌</param>
        public async Task<QuarkFolderCheckResult> CheckAsync(long recordId, string mobile, CancellationToken token)
        {
            QuarkFolderCheckResult result = await CheckCoreAsync(recordId, mobile, token).ConfigureAwait(false);
            result.CheckTime = DateTime.Now;

            // 记录本次检查结果到 pan_invitecookie.CheckCategoryMsg / CheckCategoryTime
            // （写库失败不影响检查结果返回）
            if (result.RecordId > 0)
            {
                try
                {
                    string summary = BuildCheckCategoryMsg(result);
                    await panInviteExportService
                        .UpdateCheckCategoryMsg(result.RecordId, summary, result.CheckTime)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    LogHelper.Error(ex);
                }
            }

            return result;
        }

        /// <summary>
        /// 实际执行检查（不做写库，由 <see cref="CheckAsync"/> 统一落库）。
        /// </summary>
        private async Task<QuarkFolderCheckResult> CheckCoreAsync(long recordId, string mobile, CancellationToken token)
        {
            QuarkFolderCheckResult result = new QuarkFolderCheckResult();

            if (recordId <= 0)
            {
                result.Message = "请选择要使用的网盘Cookie";
                return result;
            }

            PanInviteExportEntity record = await panInviteExportService.GetEntity(recordId).ConfigureAwait(false);
            if (record == null)
            {
                // 兼容前端把雪花ID(19位)当 JS Number 传递导致的精度丢失：
                // 按 (long)(double)Id 反查该用户自己的记录
                record = await FindByRoundedIdAsync(recordId, mobile).ConfigureAwait(false);
            }
            if (record == null)
            {
                result.Message = "所选网盘Cookie记录不存在或已被删除，请重新选择";
                return result;
            }
            if (!string.IsNullOrWhiteSpace(mobile)
                && !string.Equals((record.Mobile ?? string.Empty).Trim(), mobile.Trim(), StringComparison.Ordinal))
            {
                result.Message = "所选网盘Cookie与当前手机号不匹配，请重新选择";
                return result;
            }
            result.RecordId = record.Id ?? 0;

            string cookie;
            try
            {
                cookie = SecurityHelper.AESDecryptFromBase64(record.Cookie ?? string.Empty);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                result.Message = "网盘Cookie解密失败，请重新上传网盘Cookie";
                return result;
            }
            if (string.IsNullOrWhiteSpace(cookie))
            {
                result.Message = "网盘Cookie为空，请重新上传网盘Cookie";
                return result;
            }

            result.TargetFolderName = await GetTargetFolderNameAsync().ConfigureAwait(false);

            QuarkTransferClient client = new QuarkTransferClient(cookie);
            try
            {
                // 先校验登录态，避免 Cookie 失效时给出"目录不存在"的误导提示
                await client.CheckCookieAsync(token).ConfigureAwait(false);
            }
            catch (QuarkPanException ex)
            {
                result.Message = ex.CookieInvalid
                    ? "网盘Cookie已失效，请重新上传后再检查"
                    : "网盘账号校验失败：" + ex.Message;
                return result;
            }

            List<QuarkDriveItem> rootItems;
            List<QuarkDriveItem> subItems;
            try
            {
                rootItems = await client.ListDriveItemsAsync("0", token).ConfigureAwait(false);
                // 根目录目标文件夹：优先用配置的转存目录名，同时兼容默认名「采集资源」
                // （分享链接里的文件夹名以实际保存到用户网盘的名称为准）
                QuarkDriveItem target = null;
                foreach (string candidate in GetTargetFolderCandidates(result.TargetFolderName))
                {
                    target = rootItems.FirstOrDefault(t =>
                        t.IsDir && IsSameFolderName(t.FileName, candidate));
                    if (target != null)
                    {
                        result.TargetFolderName = candidate;
                        break;
                    }
                }
                if (target == null)
                {
                    result.FolderCount = 0;
                    result.HasTargetFolder = false;
                    result.Message = string.Format(
                        "网盘根目录下未找到「{0}」文件夹，请先在网盘中创建或转存该目录",
                        result.TargetFolderName);
                    return result;
                }

                result.HasTargetFolder = true;
                subItems = await client.ListDriveItemsAsync(target.Fid, token).ConfigureAwait(false);
            }
            catch (QuarkPanException ex)
            {
                result.Message = ex.CookieInvalid
                    ? "网盘Cookie已失效，请重新上传后再检查"
                    : "读取网盘目录失败：" + ex.Message;
                return result;
            }

            List<string> folderNames = subItems
                .Where(t => t.IsDir && !string.IsNullOrWhiteSpace(t.FileName))
                .Select(t => t.FileName.Trim())
                .ToList();
            result.FolderCount = folderNames.Count;
            result.FolderNames = folderNames;

            // 读取后台「资源分类」，读取失败必须判为检查失败（不能因为拿不到分类就"通过"）
            List<string> categories;
            try
            {
                categories = await GetCategoryNamesAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                result.Message = "读取后台资源分类失败，请稍后重试";
                return result;
            }
            result.Categories = categories;
            result.Missing = categories
                .Where(name => !folderNames.Any(folder => IsSameFolderName(folder, name)))
                .ToList();

            if (result.Missing.Count > 0)
            {
                string sample = string.Join("、", result.Missing.Take(MaxMissingDisplay));
                if (result.Missing.Count > MaxMissingDisplay)
                {
                    sample += string.Format(" 等 {0} 个", result.Missing.Count);
                }
                result.Message = string.Format(
                    "检查未通过：网盘「{0}」中缺少分类文件夹：{1}",
                    result.TargetFolderName,
                    sample);
                return result;
            }

            result.Success = true;
            result.Message = string.Format(
                "检查通过：网盘「{0}」下已有 {1} 个分类文件夹，与后台资源分类一致",
                result.TargetFolderName,
                result.FolderCount);
            return result;
        }

        /// <summary>
        /// 读取后台「资源分类」（pan_source_category）的分类名称。
        /// 说明：后台「资源分类」与前台展示不同步，前台只展示启用的分类，
        /// 但网盘「采集资源」下的目录是按全部分类建立的，因此这里取全量分类名称参与比对。
        /// 读取失败时抛出异常，由调用方判定检查失败（避免拿不到分类却"通过"）。
        /// </summary>
        private async Task<List<string>> GetCategoryNamesAsync()
        {
            List<string> names = new List<string>();
            TData<List<PanSourceCategoryEntity>> obj =
                await panSourceCategoryBLL.GetList(new PanSourceCategoryListParam()).ConfigureAwait(false);
            if (obj == null || obj.Data == null)
            {
                return names;
            }
            foreach (PanSourceCategoryEntity item in obj.Data)
            {
                if (item == null)
                {
                    continue;
                }
                string name = (item.Name ?? string.Empty).Trim();
                if (name.Length == 0 || names.Contains(name))
                {
                    continue;
                }
                names.Add(name);
            }
            return names;
        }

        /// <summary>
        /// 读取「夸克默认转存目录」配置值；未配置或为空时回退为「采集资源」。
        /// </summary>
        private async Task<string> GetTargetFolderNameAsync()
        {
            try
            {
                TData<Dictionary<string, string>> conf =
                    await panConfBLL.GetConfValues(new List<string> { TransferFolderConfKey }).ConfigureAwait(false);
                string name = string.Empty;
                if (conf != null && conf.Data != null)
                {
                    conf.Data.TryGetValue(TransferFolderConfKey, out name);
                }
                name = (name ?? string.Empty).Trim();
                return name.Length == 0 ? DefaultTargetFolderName : name;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return DefaultTargetFolderName;
            }
        }

        /// <summary>
        /// 拼接「检查分类」结果摘要，写入 pan_invitecookie.CheckCategoryMsg。
        /// 内容包含：检查时间、检查是否通过、根目录是否存在「采集资源」文件夹、
        /// 「采集资源」下的文件夹名称清单（超出部分只列前若干个）、缺失的分类名称。
        /// </summary>
        private static string BuildCheckCategoryMsg(QuarkFolderCheckResult result)
        {
            if (result == null)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("检查时间：").Append(result.CheckTime.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.Append("；检查结果：").Append(result.Success ? "通过" : "未通过");
            sb.Append("；根目录").Append(result.HasTargetFolder
                ? string.Format("存在「{0}」文件夹", result.TargetFolderName)
                : string.Format("不存在「{0}」文件夹", result.TargetFolderName));

            if (result.HasTargetFolder)
            {
                sb.Append("；").Append(string.Format("「{0}」下文件夹({1}个)：", result.TargetFolderName, result.FolderCount));
                if (result.FolderNames == null || result.FolderNames.Count == 0)
                {
                    sb.Append("无");
                }
                else
                {
                    sb.Append(string.Join("、", result.FolderNames.Take(MaxFolderNameDisplay)));
                    if (result.FolderNames.Count > MaxFolderNameDisplay)
                    {
                        sb.Append(string.Format(" 等 {0} 个", result.FolderNames.Count));
                    }
                }
            }

            if (result.Missing != null && result.Missing.Count > 0)
            {
                sb.Append("；缺少分类：").Append(string.Join("、", result.Missing.Take(MaxMissingDisplay)));
                if (result.Missing.Count > MaxMissingDisplay)
                {
                    sb.Append(string.Format(" 等 {0} 个", result.Missing.Count));
                }
            }

            if (!string.IsNullOrWhiteSpace(result.Message))
            {
                sb.Append("；说明：").Append(result.Message);
            }

            return sb.ToString();
        }

        /// <summary>
        /// 按"前端把雪花ID转成 JS Number 后的取值"反查记录。
        /// 前端若把 19 位雪花ID 当数字传递会丢失精度（超出 2^53），
        /// 这里用 (long)(double)Id 做等价匹配，在该用户自己的记录中找回原始记录。
        /// </summary>
        private async Task<PanInviteExportEntity> FindByRoundedIdAsync(long recordId, string mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile))
            {
                return null;
            }
            try
            {
                List<PanInviteExportEntity> list =
                    await panInviteExportService.GetListByMobile(mobile.Trim(), 50).ConfigureAwait(false);
                if (list == null || list.Count == 0)
                {
                    return null;
                }
                foreach (PanInviteExportEntity item in list)
                {
                    if (item?.Id == null)
                    {
                        continue;
                    }
                    if (!string.Equals((item.Mobile ?? string.Empty).Trim(), mobile.Trim(), StringComparison.Ordinal))
                    {
                        continue;
                    }
                    // 与 JS Number 转换后的值一致即认为是同一条记录
                    if ((long)(double)item.Id.Value == recordId)
                    {
                        return item;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
            return null;
        }

        /// <summary>
        /// 根目录目标文件夹的候选名称：配置值优先，兼容默认名「采集资源」。
        /// </summary>
        private static IEnumerable<string> GetTargetFolderCandidates(string configuredName)
        {
            List<string> list = new List<string>();
            string name = (configuredName ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                list.Add(name);
            }
            if (!list.Contains(DefaultTargetFolderName))
            {
                list.Add(DefaultTargetFolderName);
            }
            return list;
        }

        /// <summary>
        /// 目录名比较：先比较原始名称（忽略大小写），再比较净化后的名称
        /// （转存时目录名会做净化处理，如去掉非法字符、限长）。
        /// </summary>
        private static bool IsSameFolderName(string left, string right)
        {
            string a = (left ?? string.Empty).Trim();
            string b = (right ?? string.Empty).Trim();
            if (a.Length == 0 || b.Length == 0)
            {
                return false;
            }
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return string.Equals(
                QuarkFolderName.Sanitize(a),
                QuarkFolderName.Sanitize(b),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
