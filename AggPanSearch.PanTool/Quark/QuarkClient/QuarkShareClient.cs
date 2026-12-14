using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>
    /// 描 述：夸克网盘「分享」相关接口客户端。
    /// 负责分享 token 获取、分享内容清单读取、创建分享、分享短链解析与链接有效性校验，
    /// 只做 HTTP 与协议解析，不感知业务与数据库。
    /// </summary>
    public class QuarkShareClient : QuarkPanClient
    {
        /// <summary>创建分享任务轮询总超时（服务端通常 1 秒内完成）。</summary>
        private static readonly TimeSpan ShareTaskTimeout = TimeSpan.FromSeconds(60);

        public QuarkShareClient(string cookie)
            : base(cookie)
        {
        }

        /// <summary>用分享标识与提取码换取 stoken。</summary>
        public async Task<QuarkShareToken> GetShareTokenAsync(QuarkShareLink link, CancellationToken token)
        {
            JObject body = new JObject
            {
                ["pwd_id"] = link.PwdId,
                ["passcode"] = link.Passcode ?? string.Empty,
            };
            JObject data = await PostAsync("share/sharepage/token", DefaultQuery, body, token).ConfigureAwait(false);
            string stoken = data.Value<string>("stoken") ?? string.Empty;
            if (stoken.Length == 0)
            {
                throw new QuarkPanException(0, "获取分享 token 失败，链接可能已失效");
            }
            return new QuarkShareToken
            {
                Stoken = stoken,
                Title = data.Value<string>("title") ?? string.Empty,
                AuthorName = data.Value<string>("author_name") ?? string.Empty,
            };
        }

        /// <summary>读取分享根目录（pdir_fid=0）下的文件/目录清单。</summary>
        public Task<List<QuarkShareFile>> GetShareFilesAsync(QuarkShareLink link, string stoken, CancellationToken token)
        {
            return GetShareFilesAsync(link, stoken, "0", token);
        }

        /// <summary>
        /// 读取分享内指定目录（pdirFid）下的文件/目录清单。
        /// 分享常见形态是「一个大目录包着所有文件」，需要下钻一层时使用该重载。
        /// </summary>
        public async Task<List<QuarkShareFile>> GetShareFilesAsync(QuarkShareLink link, string stoken, string pdirFid, CancellationToken token)
        {
            List<QuarkShareFile> result = new List<QuarkShareFile>();
            string parentFid = string.IsNullOrWhiteSpace(pdirFid) ? "0" : pdirFid.Trim();
            const int pageSize = 50;
            for (int page = 1; page <= 4; page++)
            {
                string query = DefaultQuery
                    + "&pwd_id=" + Uri.EscapeDataString(link.PwdId)
                    + "&stoken=" + Uri.EscapeDataString(stoken)
                    + "&pdir_fid=" + Uri.EscapeDataString(parentFid) + "&force=0&_page=" + page
                    + "&_size=" + pageSize
                    + "&_fetch_total=1&_sort=file_type:asc,updated_at:desc";
                JObject data = await GetAsync("share/sharepage/detail", query, token).ConfigureAwait(false);
                JArray list = data["list"] as JArray;
                if (list == null || list.Count == 0)
                {
                    break;
                }
                foreach (JToken item in list)
                {
                    result.Add(ToShareFile(item));
                }
                if (list.Count < pageSize)
                {
                    break;
                }
            }
            return result;
        }

        private static QuarkShareFile ToShareFile(JToken item)
        {
            return new QuarkShareFile
            {
                Fid = item.Value<string>("fid") ?? string.Empty,
                ShareFidToken = item.Value<string>("share_fid_token") ?? string.Empty,
                FileName = item.Value<string>("file_name") ?? string.Empty,
                IsDir = IsDirToken(item),
                Size = item.Value<long?>("size") ?? 0,
            };
        }

        /// <summary>
        /// 为指定文件/目录创建永久、无提取码的分享，返回分享链接。
        /// 注意：夸克该接口是异步任务，必须传 expired_type（1=永久），否则返回 41000「未知过期类型」；
        /// 提交成功只返回 task_id，需轮询 task 取 share_id。
        /// </summary>
        public async Task<string> CreateShareAsync(string fid, string title, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(fid))
            {
                throw new QuarkPanException(0, "缺少转存后的文件 ID，无法创建分享");
            }
            JObject body = new JObject
            {
                ["fid_list"] = new JArray(fid),
                ["title"] = NormalizeShareTitle(title),
                ["url_type"] = 1,
                ["expired_type"] = 1,
            };
            JObject data = await PostAsync("share", DefaultQuery, body, token).ConfigureAwait(false);
            string shareId = data.Value<string>("share_id") ?? string.Empty;
            if (shareId.Length == 0)
            {
                string taskId = data.Value<string>("task_id") ?? string.Empty;
                if (taskId.Length > 0)
                {
                    JObject taskData = await WaitShareTaskAsync(taskId, token).ConfigureAwait(false);
                    shareId = taskData.Value<string>("share_id") ?? string.Empty;
                }
            }
            if (shareId.Length == 0)
            {
                throw new QuarkPanException(0, "创建分享失败（未返回 share_id）");
            }
            return await ResolveShareUrlAsync(shareId, token).ConfigureAwait(false);
        }

        /// <summary>
        /// 把分享任务返回的内部 share_id（32 位 UUID）换成对外可访问的短链。
        /// 说明：任务里的 share_id 不是链接 ID，直接用它会得到无效链接；
        /// 网页端创建分享后也是调用 share/password 拿 share_url / pwd_id。
        /// </summary>
        public async Task<string> ResolveShareUrlAsync(string shareId, CancellationToken token)
        {
            try
            {
                JObject body = new JObject
                {
                    ["share_id"] = shareId,
                };
                JObject data = await PostAsync("share/password", DefaultQuery, body, token).ConfigureAwait(false);
                string shareUrl = data.Value<string>("share_url") ?? string.Empty;
                if (shareUrl.Length > 0)
                {
                    return shareUrl;
                }
                string pwdId = data.Value<string>("pwd_id") ?? string.Empty;
                if (pwdId.Length > 0)
                {
                    return "https://pan.quark.cn/s/" + pwdId;
                }
            }
            catch (QuarkPanException)
            {
                // 查询短链失败时退回内部 share_id 拼装，避免整条记录失败
            }
            return "https://pan.quark.cn/s/" + shareId;
        }

        /// <summary>分享标题规范化：压缩换行/空白，并按服务端长度限制截断（过长会创建失败）。</summary>
        private static string NormalizeShareTitle(string title)
        {
            string text = Regex.Replace(title ?? string.Empty, @"\s+", " ").Trim();
            if (text.Length == 0)
            {
                return "资源分享";
            }
            const int MaxLength = 50;
            return text.Length <= MaxLength ? text : text.Substring(0, MaxLength);
        }

        /// <summary>
        /// 校验分享链接是否真正可用：个别情况下服务端任务成功但分享未生效（审核中/被拦截）。
        /// 返回空字符串表示通过，否则返回失败原因。
        /// </summary>
        public async Task<string> VerifyShareAsync(string shareUrl, CancellationToken token)
        {
            string shareId = ExtractShareId(shareUrl);
            if (shareId.Length == 0)
            {
                return "分享链接格式不正确";
            }
            try
            {
                JObject body = new JObject
                {
                    ["pwd_id"] = shareId,
                    ["passcode"] = string.Empty,
                };
                JObject data = await PostAsync("share/sharepage/token", DefaultQuery, body, token).ConfigureAwait(false);
                string stoken = data.Value<string>("stoken") ?? string.Empty;
                return stoken.Length > 0 ? string.Empty : "分享未返回访问令牌";
            }
            catch (QuarkPanException ex)
            {
                return ex.Message;
            }
        }

        /// <summary>从分享链接（https://pan.quark.cn/s/xxxx）中取出分享 ID。</summary>
        private static string ExtractShareId(string shareUrl)
        {
            string text = (shareUrl ?? string.Empty).Trim();
            int queryIndex = text.IndexOf('?');
            if (queryIndex >= 0)
            {
                text = text.Substring(0, queryIndex);
            }
            text = text.TrimEnd('/');
            int slashIndex = text.LastIndexOf('/');
            return slashIndex >= 0 ? text.Substring(slashIndex + 1) : string.Empty;
        }

        /// <summary>轮询创建分享任务，完成后返回任务数据（含 share_id）。</summary>
        private async Task<JObject> WaitShareTaskAsync(string taskId, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow.Add(ShareTaskTimeout);
            int delayMs = 200;
            int retryIndex = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                string query = DefaultQuery
                    + "&task_id=" + Uri.EscapeDataString(taskId)
                    + "&retry_index=" + retryIndex;
                JObject data = await GetAsync("task", query, token).ConfigureAwait(false);
                int status = data.Value<int?>("status") ?? -1;
                if (status == 2)
                {
                    return data;
                }
                if (status != 0 && status != 1)
                {
                    string message = data.Value<string>("message") ?? string.Empty;
                    throw new QuarkPanException(0, message.Length > 0
                        ? "创建分享失败：" + message
                        : "创建分享失败（任务状态 " + status + "）");
                }
                if (DateTime.UtcNow > deadline)
                {
                    throw new QuarkPanException(0, "创建分享超时，请稍后到夸克网盘「我的分享」确认");
                }
                await Task.Delay(delayMs, token).ConfigureAwait(false);
                delayMs = Math.Min(delayMs * 2, 2000);
                retryIndex++;
            }
        }
    }
}
