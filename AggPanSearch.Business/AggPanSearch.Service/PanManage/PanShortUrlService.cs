using System;
using System.Linq;
using System.Linq.Expressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Data.Common;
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
    /// 描 述：短链接转换数据服务（pan_shorturl）
    /// </summary>
    public class PanShortUrlService : RepositoryFactory
    {
        #region 获取数据

        public async Task<List<PanShortUrlEntity>> GetList(PanShortUrlListParam param)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression);
            return list.ToList();
        }

        public async Task<List<PanShortUrlEntity>> GetPageList(PanShortUrlListParam param, Pagination pagination)
        {
            var expression = ListFilter(param);
            var list = await this.BaseRepository().FindList(expression, pagination);
            return list.ToList();
        }

        public async Task<PanShortUrlEntity> GetEntity(long id)
        {
            return await this.BaseRepository().FindEntity<PanShortUrlEntity>(id);
        }

        /// <summary>按短链接码查询（前台跳转用）</summary>
        public async Task<PanShortUrlEntity> GetEntityByShortKey(string shortKey)
        {
            if (string.IsNullOrWhiteSpace(shortKey))
            {
                return null;
            }
            var expression = LinqExtensions.True<PanShortUrlEntity>()
                .And(t => t.ShortKey == shortKey.Trim());
            var list = await this.BaseRepository().FindList(expression);
            return list.FirstOrDefault();
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 保存转换记录：新增取 share 标识作为短码，编辑强制沿用库中原短码。
        /// </summary>
        /// <param name="entity">转换记录（新增时 Id 为空，编辑时带 Id）</param>
        /// <param name="shortUrlPrefix">短链接前缀，形如 "52pansou.com/quark/"</param>
        /// <param name="shareKey">原网盘链接的 share 标识（如 967781a4d102）</param>
        public async Task SaveForm(PanShortUrlEntity entity, string shortUrlPrefix, string shareKey)
        {
            string prefix = NormalizeShortUrlPrefix(shortUrlPrefix);
            string key = (shareKey ?? string.Empty).Trim();

            if (entity.Id.IsNullOrZero())
            {
                if (key.Length == 0)
                {
                    throw new Exception("未能从原网盘链接中解析出 share 标识");
                }
                entity.Create();
                entity.CreateTime = DateTime.Now;
                entity.ShortKey = key;
                entity.ShortUrl = prefix + entity.ShortKey;
                entity.ViewTimes = 0;
                await this.BaseRepository().Insert(entity);
            }
            else
            {
                // 短码是已分发短链的唯一入口，编辑时沿用库中原值
                PanShortUrlEntity oldEntity = await this.BaseRepository().FindEntity<PanShortUrlEntity>(entity.Id.Value);
                entity.ShortKey = oldEntity != null && !string.IsNullOrWhiteSpace(oldEntity.ShortKey)
                    ? oldEntity.ShortKey
                    : key;
                // 站点域名可能变更，短链接按当前域名重新拼接（短码不变，跳转不受影响）
                entity.ShortUrl = prefix + entity.ShortKey;
                if (oldEntity != null)
                {
                    if (entity.CreateTime == null)
                    {
                        entity.CreateTime = oldEntity.CreateTime;
                    }
                    // 浏览次数由前台跳转累加，编辑表单未回传，需保留库中原值避免被覆盖
                    entity.ViewTimes = oldEntity.ViewTimes;
                }
                await this.BaseRepository().Update(entity);
            }
        }

        public async Task DeleteForm(long[] ids)
        {
            if (ids == null || ids.Length == 0)
            {
                return;
            }
            await this.BaseRepository().Delete<PanShortUrlEntity>(ids);
            // 同步清理这些转换记录的每日统计，避免统计页残留孤儿数据
            // ids 为 long[]，直接拼接安全无注入风险
            await this.BaseRepository().ExecuteBySql(
                "DELETE FROM pan_shorturl_viewstat WHERE ShortUrlId IN (" + string.Join(",", ids) + ")");
        }

        /// <summary>判断 share 标识（短码）是否已被其它转换记录占用。</summary>
        /// <param name="shortKey">待校验的 share 标识</param>
        /// <param name="excludeId">排除的记录 Id（编辑时传自身 Id，新增传 0）</param>
        public async Task<bool> ExistsShortKey(string shortKey, long excludeId)
        {
            if (string.IsNullOrWhiteSpace(shortKey))
            {
                return false;
            }
            DbParameter[] dbParameter = new DbParameter[]
            {
                DbParameterExtension.CreateDbParameter("@shortKey", shortKey.Trim()),
                DbParameterExtension.CreateDbParameter("@excludeId", excludeId)
            };
            object count = await this.BaseRepository().FindObject(
                "SELECT COUNT(1) FROM pan_shorturl WHERE ShortKey = @shortKey AND Id <> @excludeId", dbParameter);
            return count.ParseToInt() > 0;
        }

        /// <summary>规整短链接前缀：去空白并保证以 / 结尾（空值返回空串）。</summary>
        private static string NormalizeShortUrlPrefix(string shortUrlPrefix)
        {
            string prefix = (shortUrlPrefix ?? string.Empty).Trim();
            if (prefix.Length > 0 && !prefix.EndsWith("/", StringComparison.Ordinal))
            {
                prefix += "/";
            }
            return prefix;
        }

        /// <summary>浏览次数累加 1（原子 UPDATE，避免并发丢次数）</summary>
        public async Task IncreaseViewTimes(long id)
        {
            if (id <= 0)
            {
                return;
            }
            DbParameter[] dbParameter = new DbParameter[]
            {
                DbParameterExtension.CreateDbParameter("@id", id)
            };
            await this.BaseRepository().ExecuteBySql(
                "UPDATE pan_shorturl SET ViewTimes = ViewTimes + 1 WHERE Id = @id",
                dbParameter);
        }

        #endregion

        #region 私有方法

        private Expression<Func<PanShortUrlEntity, bool>> ListFilter(PanShortUrlListParam param)
        {
            var expression = LinqExtensions.True<PanShortUrlEntity>();
            if (param != null)
            {
                if (!string.IsNullOrWhiteSpace(param.keyword))
                {
                    expression = expression.And(t =>
                        t.ResourceName.Contains(param.keyword)
                        || t.NetdiskUrl.Contains(param.keyword)
                        || t.ShortKey.Contains(param.keyword));
                }
                // 跳转模式：0=中转页跳转 1=自动跳转 2=推特短链接跳转，取到值才参与过滤
                if (param.auto_redirect != null
                    && (param.auto_redirect.Value == PanShortUrlEntity.JumpModeTransfer
                        || param.auto_redirect.Value == PanShortUrlEntity.JumpModeDirect
                        || param.auto_redirect.Value == PanShortUrlEntity.JumpModeTwitter))
                {
                    int autoRedirect = param.auto_redirect.Value;
                    expression = expression.And(t => t.AutoRedirect == autoRedirect);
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