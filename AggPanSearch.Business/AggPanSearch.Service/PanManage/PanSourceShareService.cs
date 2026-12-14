using System;
using System.Linq;
using System.Linq.Expressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Util;
using AggPanSearch.Util.Extension;
using AggPanSearch.Util.Model;
using AggPanSearch.Data.Repository;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;

namespace AggPanSearch.Service.PanManage
{
    /// <summary>
    /// 描 述：前台用户"一键转存并分享"记录服务类。
    /// 负责转存分享记录的判重、写入与分页查询。
    /// 判重依据：网盘CookieID（PanInviteExportId）+ 原始分享链接（OriginalUrl），
    /// 即同一用户使用同一网盘账号转存过同一条本地资源则不再重复转存。
    /// </summary>
    public class PanSourceShareService : RepositoryFactory
    {
        /// <summary>
        /// 判断某用户（网盘CookieID）是否已经转存并分享过该原始链接。
        /// </summary>
        public async Task<bool> ExistsByOriginalUrl(long? panInviteExportId, string originalUrl)
        {
            if (panInviteExportId == null || string.IsNullOrWhiteSpace(originalUrl))
            {
                return false;
            }
            string url = originalUrl.Trim();
            var list = await this.BaseRepository().FindList<PanSourceShareEntity>(t => t.PanInviteExportId == panInviteExportId && t.OriginalUrl == url);
            return list.Any();
        }

        /// <summary>
        /// 写入一条转存分享记录。
        /// </summary>
        public async Task<bool> SaveTransfer(PanSourceShareEntity entity)
        {
            if (entity == null)
            {
                return false;
            }
            try
            {
                await entity.Create();
                await this.BaseRepository().Insert(entity);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                return false;
            }
        }

        /// <summary>
        /// 分页查询某用户的转存分享记录。
        /// </summary>
        public async Task<TData<List<PanSourceShareEntity>>> GetPageListByMobile(string mobile, int pageIndex, int pageSize)
        {
            TData<List<PanSourceShareEntity>> obj = new TData<List<PanSourceShareEntity>>();
            if (string.IsNullOrWhiteSpace(mobile))
            {
                obj.Message = "参数错误";
                obj.Tag = 0;
                return obj;
            }
            Pagination pagination = new Pagination()
            {
                PageSize = pageSize,
                PageIndex = pageIndex,
                Sort = "Id",
                SortType = " desc ",
            };
            var expression = LinqExtensions.True<PanSourceShareEntity>();
            expression = expression.And(t => t.Mobile == mobile.Trim());
            expression = expression.And(t => t.IsDelete == null || t.IsDelete != 1);
            List<PanSourceShareEntity> list = (await this.BaseRepository().FindList<PanSourceShareEntity>(expression, pagination)).ToList();
            obj.Data = list;
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        /// <summary>
        /// 全量查询某用户在某网盘Cookie记录下转存的分享记录（静态站点生成使用）。
        /// 过滤：手机号完全匹配 + 网盘Cookie记录主键匹配 + 非软删除。
        /// </summary>
        public async Task<List<PanSourceShareEntity>> FindListByMobileAndExport(string mobile, long panInviteExportId)
        {
            if (string.IsNullOrWhiteSpace(mobile) || panInviteExportId <= 0)
            {
                return new List<PanSourceShareEntity>();
            }
            var expression = LinqExtensions.True<PanSourceShareEntity>();
            expression = expression.And(t => t.Mobile == mobile.Trim());
            expression = expression.And(t => t.PanInviteExportId == panInviteExportId);
            expression = expression.And(t => t.IsDelete == null || t.IsDelete != 1);
            var list = await this.BaseRepository().FindList<PanSourceShareEntity>(expression);
            return list.ToList();
        }

        /// <summary>
        /// 分页查询全部转存分享记录（后台"下级分享转存"页签使用）。
        /// 支持手机号模糊、网盘类型、创建时间区间过滤，并排除软删除记录。
        /// </summary>
        public async Task<List<PanSourceShareEntity>> GetPageList(PanSourceShareListParam param, Pagination pagination)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression, pagination);
            return list.ToList();
        }

        /// <summary>
        /// 批量删除（物理删除；转存分享记录为业务流水，删除不可恢复）。
        /// </summary>
        public async Task DeleteForm(long[] ids)
        {
            await this.BaseRepository().Delete<PanSourceShareEntity>(ids);
        }

        /// <summary>
        /// 清空全部转存分享记录（truncate 后雪花ID不回退，符合本项目主键策略）
        /// </summary>
        public async Task ClearForm()
        {
            await this.BaseRepository().ExecuteBySql("truncate table pan_source_share");
        }

        #region 私有方法

        private Expression<Func<PanSourceShareEntity, bool>> ListFilter(PanSourceShareListParam param)
        {
            var expression = LinqExtensions.True<PanSourceShareEntity>();
            expression = expression.And(t => t.IsDelete == null || t.IsDelete != 1);
            if (param != null)
            {
                if (!string.IsNullOrWhiteSpace(param.keyword))
                {
                    expression = expression.And(t => t.Mobile.Contains(param.keyword.Trim()));
                }
                if (param.is_type != null && param.is_type.Value >= 0)
                {
                    expression = expression.And(t => t.IsType == param.is_type.Value);
                }
                if (param.startTime != null)
                {
                    DateTime start = param.startTime.Value.Date;
                    expression = expression.And(t => t.BaseCreateTime >= start);
                }
                if (param.endTime != null)
                {
                    DateTime end = param.endTime.Value.Date.AddDays(1);
                    expression = expression.And(t => t.BaseCreateTime < end);
                }
            }
            return expression;
        }

        #endregion
    }
}