using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AggPanSearch.PanTool.Quark
{
    /// <summary>
    /// 描 述：夸克网盘「转存」相关接口客户端。
    /// 负责网盘目录管理（确保目标文件夹存在、读取目录清单）与分享内容转存
    /// （提交转存任务、轮询任务结果），只做 HTTP 与协议解析，不感知业务与数据库。
    /// </summary>
    public class QuarkTransferClient : QuarkShareClient
    {
        /// <summary>转存任务轮询总超时；大文件转存耗时较长，默认 30 分钟，可用环境变量覆盖（单位：分钟）。</summary>
        private static readonly TimeSpan TransferTimeout = ResolveTransferTimeout();

        public QuarkTransferClient(string cookie)
            : base(cookie)
        {
        }

        private static TimeSpan ResolveTransferTimeout()
        {
            string value = Environment.GetEnvironmentVariable("QUARK_TRANSFER_TIMEOUT_MINUTES");
            if (int.TryParse(value, out int minutes) && minutes >= 1 && minutes <= 180)
            {
                return TimeSpan.FromMinutes(minutes);
            }
            return TimeSpan.FromMinutes(30);
        }

        /// <summary>
        /// 在网盘根目录下确保存在指定名称的文件夹，返回其 fid：已存在直接复用，不存在则创建。
        /// </summary>
        public Task<string> EnsureTopFolderAsync(string folderName, CancellationToken token)
        {
            return EnsureChildFolderAsync("0", folderName, token);
        }

        /// <summary>
        /// 在指定父目录下确保存在指定名称的文件夹，返回其 fid：已存在直接复用，不存在则创建。
        /// parentFid 为 "0" 时表示网盘根目录。
        /// </summary>
        public async Task<string> EnsureChildFolderAsync(string parentFid, string folderName, CancellationToken token)
        {
            string pdirFid = string.IsNullOrWhiteSpace(parentFid) ? "0" : parentFid.Trim();
            string name = (folderName ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                throw new QuarkPanException(0, "目标文件夹名称为空");
            }

            string fid = await FindChildFolderAsync(pdirFid, name, token).ConfigureAwait(false);
            if (fid.Length > 0)
            {
                return fid;
            }

            JObject body = new JObject
            {
                ["pdir_fid"] = pdirFid,
                ["file_name"] = name,
                ["dir_path"] = string.Empty,
                ["dir_init_lock"] = false,
            };
            JObject data = await PostAsync("file", DefaultQuery, body, token).ConfigureAwait(false);
            fid = data.Value<string>("fid") ?? string.Empty;
            if (fid.Length == 0)
            {
                throw new QuarkPanException(0, "创建网盘文件夹「" + name + "」失败");
            }
            return fid;
        }

        /// <summary>在指定父目录下按名称精确查找文件夹，找不到返回空字符串。</summary>
        private async Task<string> FindChildFolderAsync(string parentFid, string folderName, CancellationToken token)
        {
            List<QuarkDriveItem> items = await ListDriveItemsAsync(parentFid, token).ConfigureAwait(false);
            foreach (QuarkDriveItem item in items)
            {
                if (item.IsDir
                    && string.Equals(item.FileName, folderName, StringComparison.Ordinal))
                {
                    return item.Fid;
                }
            }
            return string.Empty;
        }

        /// <summary>
        /// 读取「我的网盘」指定目录（parentFid 为 "0" 时为根目录）下的直接子项（文件夹与文件）。
        /// 用于读取网盘目录结构，例如根目录下的「采集资源」文件夹、其下的分类子文件夹。
        /// 单次最多拉取 5 页 × 100 条，避免超大目录长时间阻塞请求。
        /// </summary>
        public async Task<List<QuarkDriveItem>> ListDriveItemsAsync(string parentFid, CancellationToken token)
        {
            List<QuarkDriveItem> result = new List<QuarkDriveItem>();
            string pdir = string.IsNullOrWhiteSpace(parentFid) ? "0" : parentFid.Trim();
            const int pageSize = 100;
            for (int page = 1; page <= 5; page++)
            {
                string query = DefaultQuery
                    + "&pdir_fid=" + Uri.EscapeDataString(pdir) + "&_page=" + page
                    + "&_size=" + pageSize
                    + "&_fetch_total=1&_sort=file_type:asc,file_name:asc";
                JObject data = await GetAsync("file/sort", query, token).ConfigureAwait(false);
                JArray list = data["list"] as JArray;
                if (list == null || list.Count == 0)
                {
                    break;
                }
                foreach (JToken item in list)
                {
                    result.Add(new QuarkDriveItem
                    {
                        Fid = item.Value<string>("fid") ?? string.Empty,
                        FileName = item.Value<string>("file_name") ?? string.Empty,
                        IsDir = IsDirToken(item),
                    });
                }
                if (list.Count < pageSize)
                {
                    break;
                }
            }
            return result;
        }

        /// <summary>
        /// 把分享内的文件转存到目标目录，返回转存任务 id（需再调用 <see cref="WaitTaskAsync"/> 等待完成）。
        /// </summary>
        public async Task<string> SaveAsync(
            QuarkShareLink link,
            string stoken,
            string toPdirFid,
            List<QuarkShareFile> files,
            CancellationToken token)
        {
            if (files == null || files.Count == 0)
            {
                throw new QuarkPanException(0, "分享内容为空，无法转存");
            }
            JObject body = new JObject
            {
                ["fid_list"] = new JArray(files.Select(t => t.Fid)),
                ["fid_token_list"] = new JArray(files.Select(t => t.ShareFidToken)),
                ["to_pdir_fid"] = toPdirFid,
                ["pwd_id"] = link.PwdId,
                ["stoken"] = stoken,
                ["pdir_fid"] = "0",
                ["scene"] = "link",
            };
            JObject data = await PostAsync("share/sharepage/save", DefaultQuery, body, token).ConfigureAwait(false);
            string taskId = data.Value<string>("task_id") ?? string.Empty;
            if (taskId.Length == 0)
            {
                throw new QuarkPanException(0, "提交转存任务失败（未返回 task_id）");
            }
            return taskId;
        }

        /// <summary>
        /// 轮询转存任务直到完成：间隔从 300ms 指数退避到 3s，总超时见 <see cref="TransferTimeout"/>。
        /// 完成后返回转存落地的顶层 fid 列表（用于创建分享）。
        /// </summary>
        public async Task<QuarkTaskResult> WaitTaskAsync(string taskId, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow.Add(TransferTimeout);
            int delayMs = 300;
            int retryIndex = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                string query = DefaultQuery
                    + "&task_id=" + Uri.EscapeDataString(taskId)
                    + "&retry_index=" + retryIndex;
                JObject data = await GetAsync("task", query, token).ConfigureAwait(false);
                int status = data.Value<int?>("status") ?? -1;
                // 0 等待中 1 进行中 2 已完成 3 失败
                if (status == 2)
                {
                    return new QuarkTaskResult
                    {
                        TopFids = ReadTopFids(data),
                        Message = data.Value<string>("message") ?? string.Empty,
                    };
                }
                if (status != 0 && status != 1)
                {
                    string message = data.Value<string>("message") ?? string.Empty;
                    if (message.Length == 0)
                    {
                        message = "转存任务失败（状态 " + status + "）";
                    }
                    throw new QuarkPanException(0, message);
                }

                if (DateTime.UtcNow > deadline)
                {
                    throw new QuarkPanException(0, string.Format(
                        "转存任务超时（超过 {0} 分钟仍在处理，可稍后到网盘确认）",
                        (int)TransferTimeout.TotalMinutes));
                }

                await Task.Delay(delayMs, token).ConfigureAwait(false);
                delayMs = Math.Min(delayMs * 2, 3000);
                retryIndex++;
            }
        }

        private static List<string> ReadTopFids(JObject data)
        {
            List<string> result = new List<string>();
            JObject saveAs = data["save_as"] as JObject;
            JArray topFids = saveAs == null ? null : saveAs["save_as_top_fids"] as JArray;
            if (topFids == null)
            {
                return result;
            }
            foreach (JToken item in topFids)
            {
                string fid = item.Value<string>() ?? string.Empty;
                if (fid.Length > 0)
                {
                    result.Add(fid);
                }
            }
            return result;
        }
    }
}
