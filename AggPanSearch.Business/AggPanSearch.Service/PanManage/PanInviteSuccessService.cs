using System;
using System.Linq;
using System.Linq.Expressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.Json;
using AggPanSearch.Data;
using AggPanSearch.Data.Repository;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Extension;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Service.PanManage
{
    /// <summary>
    /// 描 述：邀请成功成员明细数据服务（pan_invitesuccess）
    /// 前台"查询下级"命中成员时，由 PanInviteSearchService.AddRecord 同时解析 datajson 并批量写入本表，
    /// 后台"我的下级 / 我的下级"Tab 从本表分页展示成员。
    /// </summary>
    public class PanInviteSuccessService : RepositoryFactory
    {
        #region 获取数据

        public async Task<List<PanInviteSuccessEntity>> GetList(PanInviteSuccessListParam param)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression);
            return list.ToList();
        }

        public async Task<List<PanInviteSuccessEntity>> GetPageList(PanInviteSuccessListParam param, Pagination pagination)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression, pagination);
            return list.ToList();
        }

        public async Task<PanInviteSuccessEntity> GetEntity(long id)
        {
            return await this.BaseRepository().FindEntity<PanInviteSuccessEntity>(id);
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 解析 pan_invitesearch 的 datajson（接口返回 data 对象整体 JSON）并批量落库成员明细。
        /// datajson 结构：{ count, data:[{uid,level,name,phone,has_next_team,invited_open_vip,status,created_at,cy_money,money,cj_num}...], zx_count, is_all_invite }
        /// 解析失败或没有成员时静默跳过（不影响查询链路）。
        /// </summary>
        /// <param name="keywords">查询手机号</param>
        /// <param name="ip">查询来源IP</param>
        /// <param name="isInvite">是否邀请</param>
        /// <param name="createTime">查询时间</param>
        /// <param name="dataJson">接口返回的 data 对象整体 JSON（存于 pan_invitesearch.DataJson）</param>
        public async Task AddMembersFromDataJson(string keywords, string ip, bool isInvite, DateTime? createTime, string dataJson)
        {
            if (string.IsNullOrWhiteSpace(dataJson))
            {
                return;
            }

            List<PanInviteSuccessEntity> members = new List<PanInviteSuccessEntity>();
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(dataJson))
                {
                    if (!FindDataArray(doc.RootElement, out JsonElement dataToken))
                    {
                        return;
                    }
                    if (dataToken.ValueKind != JsonValueKind.Array)
                    {
                        return;
                    }

                    foreach (JsonElement item in dataToken.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }
                        members.Add(FromMember(item, keywords, ip, isInvite, createTime));
                    }
                }
            }
            catch (JsonException ex)
            {
                LogHelper.Debug("pan_invitesuccess 解析 datajson 失败：" + ex.Message);
                return;
            }

            if (members.Count == 0)
            {
                LogHelper.Debug("pan_invitesuccess 未解析到成员明细，keywords=" + (keywords ?? string.Empty));
                return;
            }

            // 去重：同一查询手机号下同一成员（按 Uid）已存在则跳过，避免同一成员被重复查询后重复落库
            HashSet<string> existingKeys = await GetExistingKeys(keywords, members);
            List<PanInviteSuccessEntity> toInsert = members
                .Where(m => !string.IsNullOrEmpty(m.Uid) && !existingKeys.Contains(MemberKey(keywords, m.Uid)))
                .ToList();

            if (toInsert.Count == 0)
            {
                LogHelper.Debug("pan_invitesuccess 成员均已存在，跳过写入，keywords=" + (keywords ?? string.Empty));
                return;
            }

            const int maxBatch = 200;
            for (int i = 0; i < toInsert.Count; i += maxBatch)
            {
                List<PanInviteSuccessEntity> batch = toInsert.Skip(i).Take(maxBatch).ToList();
                await InsertBatchQuietly(batch);
            }
        }

        public async Task DeleteForm(long[] ids)
        {
            await this.BaseRepository().Delete<PanInviteSuccessEntity>(ids);
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 取 data 成员数组：兼容三种形态，datajson 数据源较多，
        /// 1) { data:[...] }；2) { data:{ data:[...] } }；3) { data:{ list:[...] } }
        /// </summary>
        private static bool FindDataArray(JsonElement root, out JsonElement result)
        {
            result = default;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }
            if (!root.TryGetProperty("data", out JsonElement dataToken))
            {
                return false;
            }
            if (dataToken.ValueKind == JsonValueKind.Array)
            {
                result = dataToken;
                return true;
            }
            if (dataToken.ValueKind == JsonValueKind.Object)
            {
                if (dataToken.TryGetProperty("data", out JsonElement innerArr) && innerArr.ValueKind == JsonValueKind.Array)
                {
                    result = innerArr;
                    return true;
                }
                if (dataToken.TryGetProperty("list", out JsonElement innerList) && innerList.ValueKind == JsonValueKind.Array)
                {
                    result = innerList;
                    return true;
                }
            }
            return false;
        }

        /// <summary>把 datajson.data 数组元素转成成员实体（字段缺失给默认值，不抛异常）。</summary>
        private static PanInviteSuccessEntity FromMember(JsonElement item, string keywords, string ip, bool isInvite, DateTime? createTime)
        {
            PanInviteSuccessEntity entity = new PanInviteSuccessEntity
            {
                Keywords = keywords,
                Ip = ip,
                IsInvite = isInvite ? 1 : 0,
                CreateTime = createTime,
                Uid = Truncate(Str(item, "uid"), 32),
                Level = Truncate(Str(item, "level"), 8),
                Name = Truncate(Str(item, "name"), 64),
                Phone = Truncate(Str(item, "phone"), 16),
                HasNextTeam = Truncate(Str(item, "has_next_team"), 4),
                InvitedOpenVip = Int(item, "invited_open_vip"),
                Status = Truncate(Str(item, "status"), 4),
                MemberCreateTime = DateTimeValue(item, "created_at"),
                Money = Int(item, "money"),
                CyMoney = Int(item, "cy_money"),
                CjNum = Int(item, "cj_num"),
            };
            entity.Create();
            return entity;
        }

        /// <summary>
        /// 查询指定查询手机号下、指定成员 Uid 集合中已存在的记录键（keywords+uid），用于落库前判重。
        /// 按 Uid 分批 IN 查询，避免 SQL 参数超限。
        /// </summary>
        private async Task<HashSet<string>> GetExistingKeys(string keywords, List<PanInviteSuccessEntity> members)
        {
            HashSet<string> result = new HashSet<string>();
            if (string.IsNullOrEmpty(keywords) || members == null || members.Count == 0)
            {
                return result;
            }

            List<string> uids = members
                .Where(m => !string.IsNullOrEmpty(m.Uid))
                .Select(m => m.Uid.Trim())
                .Distinct()
                .ToList();
            if (uids.Count == 0)
            {
                return result;
            }

            const int batchSize = 200;
            for (int i = 0; i < uids.Count; i += batchSize)
            {
                List<string> batch = uids.Skip(i).Take(batchSize).ToList();
                var expression = LinqExtensions.True<PanInviteSuccessEntity>();
                expression = expression.And(t => t.Keywords == keywords);
                expression = expression.And(t => batch.Contains(t.Uid));
                List<PanInviteSuccessEntity> list = (await this.BaseRepository().FindList(expression)).ToList();
                foreach (PanInviteSuccessEntity entity in list)
                {
                    if (!string.IsNullOrEmpty(entity.Uid))
                    {
                        result.Add(MemberKey(entity.Keywords, entity.Uid));
                    }
                }
            }
            return result;
        }

        private static string MemberKey(string keywords, string uid)
        {
            return (keywords ?? string.Empty).Trim() + "_" + (uid ?? string.Empty).Trim();
        }

        private async Task InsertBatchQuietly(List<PanInviteSuccessEntity> batch)
        {
            try
            {
                await this.BaseRepository().Insert(batch);
            }
            catch (Exception ex)
            {
                // 明细落库失败不阻断主流程（前台查询结果已返回）
                LogHelper.Error(ex);
            }
        }

        private static string Str(JsonElement item, string prop)
        {
            return item.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String
                ? el.GetString() ?? string.Empty
                : string.Empty;
        }

        private static int? Int(JsonElement item, string prop)
        {
            if (item.TryGetProperty(prop, out JsonElement el))
            {
                if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int val))
                {
                    return val;
                }
                if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out int parsed))
                {
                    return parsed;
                }
            }
            return null;
        }

        private static DateTime? DateTimeValue(JsonElement item, string prop)
        {
            string raw = Str(item, prop);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }
            if (DateTime.TryParse(raw, out DateTime value))
            {
                return value;
            }
            return null;
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }
            return value.Length > maxLength ? value.Substring(0, maxLength) : value;
        }

        private Expression<Func<PanInviteSuccessEntity, bool>> ListFilter(PanInviteSuccessListParam param)
        {
            var expression = LinqExtensions.True<PanInviteSuccessEntity>();
            if (param != null)
            {
                if (!string.IsNullOrWhiteSpace(param.keyword))
                {
                    expression = expression.And(t => t.Keywords.Contains(param.keyword));
                }
                if (!string.IsNullOrWhiteSpace(param.ip))
                {
                    expression = expression.And(t => t.Ip.Contains(param.ip));
                }
                if (!string.IsNullOrWhiteSpace(param.phone))
                {
                    expression = expression.And(t => t.Phone.Contains(param.phone));
                }
                if (param.is_invite != null && param.is_invite.Value >= 0)
                {
                    int isInvite = param.is_invite.Value == 1 ? 1 : 0;
                    expression = expression.And(t => t.IsInvite == isInvite);
                }
                if (param.startTime != null)
                {
                    DateTime start = param.startTime.Value.Date;
                    expression = expression.And(t => t.CreateTime >= start);
                }
                if (param.endTime != null)
                {
                    DateTime end = param.endTime.Value.Date.AddDays(1);
                    expression = expression.And(t => t.CreateTime < end);
                }
            }
            return expression;
        }

        #endregion
    }
}