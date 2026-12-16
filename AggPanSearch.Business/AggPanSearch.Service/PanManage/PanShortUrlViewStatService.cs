using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AggPanSearch.Data;
using AggPanSearch.Data.Repository;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Service.PanManage
{
    /// <summary>
    /// 描 述：短链接每日浏览统计数据服务（pan_shorturl_viewstat）
    /// </summary>
    public class PanShortUrlViewStatService : RepositoryFactory
    {
        /// <summary>聚合列表允许排序的列（均为聚合子查询暴露的别名列，防止拼入非法列名）</summary>
        private static readonly HashSet<string> RecordSortFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Id", "ShortKey", "ResourceName", "NetdiskUrl", "ShortUrl",
            "MobileCount", "DesktopCount", "UnknownCount", "TotalCount",
            "StatDays", "FirstStatDate", "LastStatDate", "ModifyTime"
        };

        #region 获取数据

        /// <summary>
        /// 分页查询每日浏览统计（每条短链每天一行）
        /// </summary>
        public async Task<List<PanShortUrlViewStatEntity>> GetPageList(PanShortUrlViewStatListParam param, Pagination pagination)
        {
            List<DbParameter> parameter = new List<DbParameter>();
            string strSql = BuildDailyQuerySql(param, parameter);

            var list = await this.BaseRepository().FindList<PanShortUrlViewStatEntity>(
                strSql,
                parameter.Count > 0 ? parameter.ToArray() : null,
                pagination);
            return list.ToList();
        }

        /// <summary>查询某个短码的每日明细（不分页，统计日期降序），供统计列表展开行使用。</summary>
        public async Task<List<PanShortUrlViewStatEntity>> GetDailyList(PanShortUrlViewStatListParam param)
        {
            List<DbParameter> parameter = new List<DbParameter>();
            string strSql = BuildDailyQuerySql(param, parameter) + " ORDER BY StatDate DESC";

            var list = await this.BaseRepository().FindList<PanShortUrlViewStatEntity>(
                strSql,
                parameter.Count > 0 ? parameter.ToArray() : null);
            return list.ToList();
        }

        /// <summary>
        /// 分页查询「短码维度」统计：一个短码一行，统计区间内按客户端类型求和，
        /// 并给出统计天数与首末统计日期；原网盘链接 / 短链接取自 pan_shorturl。
        /// </summary>
        public async Task<List<PanShortUrlViewStatSummaryEntity>> GetRecordPageList(PanShortUrlViewStatListParam param, Pagination pagination)
        {
            // 外层再包一层 SELECT *：框架分页的总数 SQL 对单层查询会改写成
            // "SELECT COUNT(*) ... GROUP BY ..."（只能取到第一个分组的值），
            // 包一层后走 "SELECT COUNT(1) FROM (子查询) t"，分组总数才正确
            StringBuilder strSql = new StringBuilder();
            strSql.Append("SELECT * FROM (");
            strSql.Append("SELECT v.ShortKey AS ShortKey, MAX(v.ShortUrlId) AS Id, MAX(v.ResourceName) AS ResourceName,");
            // 转换表按主键 1:1 关联，取值用 MAX() 显式聚合，兼容 sql_mode=only_full_group_by
            strSql.Append(" MAX(s.NetdiskUrl) AS NetdiskUrl, MAX(s.ShortUrl) AS ShortUrl,");
            strSql.Append(" SUM(v.MobileCount) AS MobileCount, SUM(v.DesktopCount) AS DesktopCount, SUM(v.UnknownCount) AS UnknownCount,");
            strSql.Append(" SUM(v.MobileCount + v.DesktopCount + v.UnknownCount) AS TotalCount,");
            strSql.Append(" COUNT(1) AS StatDays, MIN(v.StatDate) AS FirstStatDate, MAX(v.StatDate) AS LastStatDate,");
            strSql.Append(" MAX(v.ModifyTime) AS ModifyTime");
            strSql.Append(" FROM pan_shorturl_viewstat v LEFT JOIN pan_shorturl s ON s.Id = v.ShortUrlId");
            strSql.Append(" WHERE 1 = 1");

            List<DbParameter> parameter = new List<DbParameter>();
            if (param != null)
            {
                if (!string.IsNullOrWhiteSpace(param.keyword))
                {
                    strSql.Append(" AND (v.ResourceName LIKE @keyword OR v.ShortKey LIKE @keyword OR s.NetdiskUrl LIKE @keyword)");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@keyword", "%" + param.keyword.Trim() + "%"));
                }
                if (param.startTime != null)
                {
                    strSql.Append(" AND v.StatDate >= @statDateBegin");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@statDateBegin", param.startTime.Value.Date));
                }
                if (param.endTime != null)
                {
                    // 统计日期为 date 类型，结束日期含当天，直接比较即可
                    strSql.Append(" AND v.StatDate <= @statDateEnd");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@statDateEnd", param.endTime.Value.Date));
                }
            }
            strSql.Append(" GROUP BY v.ShortKey");
            strSql.Append(") t");

            if (pagination != null)
            {
                pagination.Sort = ResolveRecordSort(pagination.Sort);
            }

            var list = await this.BaseRepository().FindList<PanShortUrlViewStatSummaryEntity>(
                strSql.ToString(),
                parameter.Count > 0 ? parameter.ToArray() : null,
                pagination);
            return list.ToList();
        }

        #endregion

        #region 提交数据

        /// <summary>
        /// 当日浏览统计累加：同一短链同一天一行，按客户端类型 +1（依赖唯一索引 uk_shorturl_date，并发安全）。
        /// </summary>
        /// <param name="shortUrlId">短链接转换记录 Id</param>
        /// <param name="shortKey">短链接码</param>
        /// <param name="resourceName">资源名称（冗余快照）</param>
        /// <param name="statDate">统计日期（取调用方当天）</param>
        /// <param name="clientType">客户端类型：ShortUrlClientType 常量</param>
        public async Task IncreaseViewStat(long shortUrlId, string shortKey, string resourceName, DateTime statDate, int clientType)
        {
            if (shortUrlId <= 0)
            {
                return;
            }

            PanShortUrlViewStatEntity entity = new PanShortUrlViewStatEntity();
            entity.Create();

            int mobile = clientType == ShortUrlClientType.Mobile ? 1 : 0;
            int desktop = clientType == ShortUrlClientType.Desktop ? 1 : 0;
            int unknown = clientType == ShortUrlClientType.Unknown ? 1 : 0;

            StringBuilder strSql = new StringBuilder();
            strSql.Append("INSERT INTO pan_shorturl_viewstat");
            strSql.Append(" (Id, ShortUrlId, ShortKey, ResourceName, StatDate, MobileCount, DesktopCount, UnknownCount, CreateTime)");
            strSql.Append(" VALUES (@id, @shortUrlId, @shortKey, @resourceName, @statDate, @mobile, @desktop, @unknown, NOW())");
            strSql.Append(" ON DUPLICATE KEY UPDATE");
            strSql.Append(" MobileCount = MobileCount + @mobile,");
            strSql.Append(" DesktopCount = DesktopCount + @desktop,");
            strSql.Append(" UnknownCount = UnknownCount + @unknown,");
            // 冗余字段刷新为短链当前值，便于列表直接展示
            strSql.Append(" ShortKey = @shortKey,");
            strSql.Append(" ResourceName = @resourceName,");
            strSql.Append(" ModifyTime = NOW()");

            DbParameter[] dbParameter = new DbParameter[]
            {
                DbParameterExtension.CreateDbParameter("@id", entity.Id.Value),
                DbParameterExtension.CreateDbParameter("@shortUrlId", shortUrlId),
                DbParameterExtension.CreateDbParameter("@shortKey", shortKey ?? string.Empty),
                DbParameterExtension.CreateDbParameter("@resourceName", resourceName ?? string.Empty),
                DbParameterExtension.CreateDbParameter("@statDate", statDate.Date),
                DbParameterExtension.CreateDbParameter("@mobile", mobile),
                DbParameterExtension.CreateDbParameter("@desktop", desktop),
                DbParameterExtension.CreateDbParameter("@unknown", unknown)
            };
            await this.BaseRepository().ExecuteBySql(strSql.ToString(), dbParameter);
        }

        #endregion

        #region 私有方法

        /// <summary>构造每日统计明细查询 SQL（一条短链每天一行），条件由 param 决定。</summary>
        private static string BuildDailyQuerySql(PanShortUrlViewStatListParam param, List<DbParameter> parameter)
        {
            StringBuilder strSql = new StringBuilder();
            // 必须选出 Id 列：分页排序默认按 Id（pagination.Sort 默认 "Id"）
            strSql.Append("SELECT Id, ShortUrlId, ShortKey, ResourceName, StatDate,");
            strSql.Append(" MobileCount, DesktopCount, UnknownCount,");
            strSql.Append(" (MobileCount + DesktopCount + UnknownCount) AS TotalCount,");
            strSql.Append(" CreateTime, ModifyTime");
            strSql.Append(" FROM pan_shorturl_viewstat WHERE 1 = 1");

            if (param != null)
            {
                // 展开行按短码查明细（与「一个短码一行」的聚合口径一致）
                if (!string.IsNullOrWhiteSpace(param.shortKey))
                {
                    strSql.Append(" AND ShortKey = @shortKey");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@shortKey", param.shortKey.Trim()));
                }
                if (param.shortUrlId != null && param.shortUrlId.Value > 0)
                {
                    strSql.Append(" AND ShortUrlId = @shortUrlId");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@shortUrlId", param.shortUrlId.Value));
                }
                if (!string.IsNullOrWhiteSpace(param.keyword))
                {
                    strSql.Append(" AND (ResourceName LIKE @keyword OR ShortKey LIKE @keyword)");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@keyword", "%" + param.keyword.Trim() + "%"));
                }
                if (param.startTime != null)
                {
                    strSql.Append(" AND StatDate >= @statDateBegin");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@statDateBegin", param.startTime.Value.Date));
                }
                if (param.endTime != null)
                {
                    strSql.Append(" AND StatDate <= @statDateEnd");
                    parameter.Add(DbParameterExtension.CreateDbParameter("@statDateEnd", param.endTime.Value.Date));
                }
            }
            return strSql.ToString();
        }

        /// <summary>聚合列表排序字段校验：只允许聚合子查询暴露的别名列，未知列回退 Id，避免注入。</summary>
        private static string ResolveRecordSort(string sort)
        {
            string field = (sort ?? string.Empty).Trim();
            if (field.Length == 0)
            {
                return "Id";
            }
            string name = field.Split(' ')[0];
            if (!RecordSortFields.Contains(name))
            {
                return "Id";
            }
            // 保留前端传入的方向（如 "MobileCount ASC"），未带方向时由分页参数决定升降序
            string direction = field.Length > name.Length ? field.Substring(name.Length).Trim().ToUpper() : string.Empty;
            if (direction == "ASC" || direction == "DESC")
            {
                return name + " " + direction;
            }
            return name;
        }

        #endregion
    }
}
