using System;
using System.Linq;
using System.Linq.Expressions;
using System.Collections.Generic;
using System.Threading.Tasks;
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
    /// 描 述：邀请搜索记录数据服务（pan_invitesearch）
    /// </summary>
    public class PanInviteSearchService : RepositoryFactory
    {
        #region 获取数据

        public async Task<List<PanInviteSearchEntity>> GetList(PanInviteSearchListParam param)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression);
            return list.ToList();
        }

        public async Task<List<PanInviteSearchEntity>> GetPageList(PanInviteSearchListParam param, Pagination pagination)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression, pagination);
            return list.ToList();
        }

        public async Task<PanInviteSearchEntity> GetEntity(long id)
        {
            return await this.BaseRepository().FindEntity<PanInviteSearchEntity>(id);
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 写入一条邀请搜索记录（前台"查询下级"每次查询调用，失败不影响查询结果返回）
        /// </summary>
        /// <param name="keywords">查询手机号</param>
        /// <param name="ip">查询来源IP</param>
        /// <param name="isInvite">是否邀请（接口返回 data.count>=1）</param>
        /// <param name="memberCount">成员数量（data.count）</param>
        /// <param name="msg">接口返回 Msg 字段</param>
        /// <param name="dataJson">接口返回的 data 对象整体 JSON</param>
        public async Task AddRecord(string keywords, string ip, bool isInvite, int memberCount, string msg, string dataJson)
        {
            if (string.IsNullOrWhiteSpace(keywords))
            {
                return;
            }
            PanInviteSearchEntity entity = new PanInviteSearchEntity
            {
                Keywords = keywords.Length > 32 ? keywords.Substring(0, 32) : keywords,
                Ip = string.IsNullOrWhiteSpace(ip) ? null : (ip.Length > 64 ? ip.Substring(0, 64) : ip),
                IsInvite = isInvite ? 1 : 0,
                MemberCount = memberCount,
                Msg = string.IsNullOrWhiteSpace(msg) ? null : (msg.Length > 255 ? msg.Substring(0, 255) : msg),
                DataJson = dataJson,
                CreateTime = DateTime.Now
            };
            entity.Create();
            await this.BaseRepository().Insert(entity);

            // 同步把 datajson 里的成员明细解析写入 pan_invitesuccess（失败或解析不出不影响主记录与查询结果）
            try
            {
                PanInviteSuccessService successService = new PanInviteSuccessService();
                await successService.AddMembersFromDataJson(
                    entity.Keywords,
                    entity.Ip,
                    isInvite,
                    entity.CreateTime,
                    entity.DataJson);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
        }

        public async Task DeleteForm(long[] ids)
        {
            await this.BaseRepository().Delete<PanInviteSearchEntity>(ids);
        }

        /// <summary>
        /// 清空查询记录（truncate 后雪花ID不回退，符合本项目主键策略）
        /// </summary>
        public async Task ClearForm()
        {
            await this.BaseRepository().ExecuteBySql("truncate table pan_invitesearch");
        }

        #endregion

        #region 私有方法

        private Expression<Func<PanInviteSearchEntity, bool>> ListFilter(PanInviteSearchListParam param)
        {
            var expression = LinqExtensions.True<PanInviteSearchEntity>();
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
                // 是否邀请：-1（全部）或空 不参与过滤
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