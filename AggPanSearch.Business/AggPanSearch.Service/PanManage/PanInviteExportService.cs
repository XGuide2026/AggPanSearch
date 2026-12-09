using System;
using System.Linq;
using System.Linq.Expressions;
using System.Collections.Generic;
using System.Data.Common;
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
    /// 描 述：下级上传网盘 Cookie 的资源导出记录数据服务（pan_invitecookie，原表名 pan_inviteexport）
    /// </summary>
    public class PanInviteExportService : RepositoryFactory
    {
        #region 获取数据

        public async Task<List<PanInviteExportEntity>> GetList(PanInviteExportListParam param)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression);
            return list.ToList();
        }

        public async Task<List<PanInviteExportEntity>> GetPageList(PanInviteExportListParam param, Pagination pagination)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression, pagination);
            return list.ToList();
        }

        public async Task<PanInviteExportEntity> GetEntity(long id)
        {
            return await this.BaseRepository().FindEntity<PanInviteExportEntity>(id);
        }

        /// <summary>
        /// 按用户标识（Mobile 列）查询该用户已提交的网盘Cookie记录，按上传时间倒序取前 topCount 条。
        /// 前台"一键搭建静态资源站点"的下拉框数据源使用；调用方只取元信息，不外发 Cookie 密文。
        /// </summary>
        public async Task<List<PanInviteExportEntity>> GetListByMobile(string mobile, int topCount)
        {
            if (string.IsNullOrWhiteSpace(mobile))
            {
                return new List<PanInviteExportEntity>();
            }
            string keyword = mobile.Trim();
            var list = await this.BaseRepository().FindList<PanInviteExportEntity>(t => t.Mobile.Contains(keyword));
            int take = topCount > 0 ? topCount : 20;
            return list.OrderByDescending(t => t.CreateTime).Take(take).ToList();
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 写入一条资源导出记录（Cookie 加密后存储，避免明文落库）
        /// </summary>
        /// <param name="name">用户自定义名称（可为空，存 Name 列）</param>
        /// <param name="mobile">用户手机号（存 Mobile 列，作为该记录的用户标识）</param>
        public async Task AddExport(string name, string mobile, string cookie, string panType, bool isExportSite, bool isExportTable, string ip)
        {
            if (string.IsNullOrWhiteSpace(cookie))
            {
                return;
            }

            string cipher = SecurityHelper.AESEncryptToBase64(cookie);
            if (string.IsNullOrEmpty(cipher))
            {
                // 加密失败时直接抛错，不落明文
                throw new Exception("Cookie 加密失败");
            }

            PanInviteExportEntity entity = new PanInviteExportEntity
            {
                Mobile = string.IsNullOrWhiteSpace(mobile) ? null : (mobile.Length > 20 ? mobile.Substring(0, 20) : mobile),
                Name = string.IsNullOrWhiteSpace(name) ? null : (name.Length > 64 ? name.Substring(0, 64) : name),
                Cookie = cipher,
                PanType = string.IsNullOrWhiteSpace(panType) ? null : (panType.Length > 32 ? panType.Substring(0, 32) : panType),
                IsExportSite = isExportSite ? 1 : 0,
                IsExportTable = isExportTable ? 1 : 0,
                Ip = string.IsNullOrWhiteSpace(ip) ? null : (ip.Length > 64 ? ip.Substring(0, 64) : ip),
                CreateTime = DateTime.Now
            };
            entity.Create();
            await this.BaseRepository().Insert(entity);
        }

        /// <summary>
        /// 更新记录的「检查分类」结果（CheckCategoryMsg 列）与检查时间（CheckCategoryTime 列）。
        /// 前台「一键转存并分享」点击「检查分类」后调用，把检查结论落库便于后台排查。
        /// 只更新这两列，不影响其他字段。
        /// </summary>
        public async Task UpdateCheckCategoryMsg(long id, string msg, DateTime checkTime)
        {
            if (id <= 0)
            {
                return;
            }
            string value = msg ?? string.Empty;
            // 摘要可能较长，列本身为 text，这里再兜底截断，避免超出列定义
            if (value.Length > 4000)
            {
                value = value.Substring(0, 4000);
            }
            DbParameter[] dbParameter = new DbParameter[]
            {
                DbParameterExtension.CreateDbParameter("@msg", value),
                DbParameterExtension.CreateDbParameter("@time", checkTime),
                DbParameterExtension.CreateDbParameter("@id", id)
            };
            await this.BaseRepository().ExecuteBySql(
                "UPDATE pan_invitecookie SET CheckCategoryMsg = @msg, CheckCategoryTime = @time WHERE Id = @id",
                dbParameter);
        }

        /// <summary>
        /// 删除选中的记录
        /// </summary>
        public async Task DeleteForm(long[] ids)
        {
            await this.BaseRepository().Delete<PanInviteExportEntity>(ids);
        }

        /// <summary>
        /// 清空记录（truncate 后雪花ID不回退，符合本项目主键策略）
        /// </summary>
        public async Task ClearForm()
        {
            await this.BaseRepository().ExecuteBySql("truncate table pan_invitecookie");
        }

        /// <summary>
        /// 标记「已导出静态站点」：置 IsExportSite=1 并回写导出时间 ExportSiteTime。
        /// 前台「一键搭建静态资源站点」成功生成后调用（失败/预览不回调）。
        /// </summary>
        public async Task MarkExportSite(long id, DateTime time)
        {
            if (id <= 0)
            {
                return;
            }
            DbParameter[] dbParameter = new DbParameter[]
            {
                DbParameterExtension.CreateDbParameter("@time", time),
                DbParameterExtension.CreateDbParameter("@id", id)
            };
            await this.BaseRepository().ExecuteBySql(
                "UPDATE pan_invitecookie SET IsExportSite = 1, ExportSiteTime = @time WHERE Id = @id",
                dbParameter);
        }

        /// <summary>
        /// 标记「已导出资源表格」：置 IsExportTable=1 并回写导出时间 ExportTableTime。
        /// 前台「一键导出资源表格」成功生成后调用。
        /// </summary>
        public async Task MarkExportTable(long id, DateTime time)
        {
            if (id <= 0)
            {
                return;
            }
            DbParameter[] dbParameter = new DbParameter[]
            {
                DbParameterExtension.CreateDbParameter("@time", time),
                DbParameterExtension.CreateDbParameter("@id", id)
            };
            await this.BaseRepository().ExecuteBySql(
                "UPDATE pan_invitecookie SET IsExportTable = 1, ExportTableTime = @time WHERE Id = @id",
                dbParameter);
        }

        #endregion

        #region 私有方法

        private Expression<Func<PanInviteExportEntity, bool>> ListFilter(PanInviteExportListParam param)
        {
            var expression = LinqExtensions.True<PanInviteExportEntity>();
            if (param != null)
            {
                if (!string.IsNullOrWhiteSpace(param.keyword))
                {
                    expression = expression.And(t => t.Mobile.Contains(param.keyword));
                }
                if (!string.IsNullOrWhiteSpace(param.panType))
                {
                    expression = expression.And(t => t.PanType == param.panType);
                }
                // 是否导出静态站点：-1（全部）或空 不参与过滤
                if (param.is_export_site != null && param.is_export_site.Value >= 0)
                {
                    int isExportSite = param.is_export_site.Value == 1 ? 1 : 0;
                    expression = expression.And(t => t.IsExportSite == isExportSite);
                }
                // 是否导出资源表格：-1（全部）或空 不参与过滤
                if (param.is_export_table != null && param.is_export_table.Value >= 0)
                {
                    int isExportTable = param.is_export_table.Value == 1 ? 1 : 0;
                    expression = expression.And(t => t.IsExportTable == isExportTable);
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
