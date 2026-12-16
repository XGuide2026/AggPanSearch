using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util;
using AggPanSearch.Util.Extension;
using AggPanSearch.Util.Model;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：短链接转换业务逻辑（pan_shorturl）
    /// </summary>
    public class PanShortUrlBLL
    {
        private PanShortUrlService panShortUrlService = new PanShortUrlService();

        #region 获取数据

        public async Task<TData<List<PanShortUrlEntity>>> GetList(PanShortUrlListParam param)
        {
            TData<List<PanShortUrlEntity>> obj = new TData<List<PanShortUrlEntity>>();
            obj.Data = await panShortUrlService.GetList(param);
            obj.Total = obj.Data.Count;
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<List<PanShortUrlEntity>>> GetPageList(PanShortUrlListParam param, Pagination pagination)
        {
            TData<List<PanShortUrlEntity>> obj = new TData<List<PanShortUrlEntity>>();
            obj.Data = await panShortUrlService.GetPageList(param, pagination);
            obj.Total = pagination.TotalCount;
            obj.Tag = 1;
            return obj;
        }

        public async Task<TData<PanShortUrlEntity>> GetEntity(long id)
        {
            TData<PanShortUrlEntity> obj = new TData<PanShortUrlEntity>();
            obj.Data = await panShortUrlService.GetEntity(id);
            if (obj.Data == null)
            {
                obj.Message = "请求失败，记录不存在";
            }
            else
            {
                obj.Tag = 1;
            }
            return obj;
        }

        /// <summary>按短链接码查询（前台跳转用，不要求登录）</summary>
        public async Task<PanShortUrlEntity> GetEntityByShortKey(string shortKey)
        {
            return await panShortUrlService.GetEntityByShortKey(shortKey);
        }

        #endregion

        #region 提交数据

        /// <summary>保存转换记录：新增时短码禁止重复，编辑时短码锁定不变。</summary>
        /// <param name="entity">转换记录</param>
        /// <param name="shortUrlPrefix">短链接前缀，形如 "52pansou.com/quark/"</param>
        /// <param name="shareKey">原网盘链接的 share 标识</param>
        public async Task<TData<string>> SaveForm(PanShortUrlEntity entity, string shortUrlPrefix, string shareKey)
        {
            TData<string> obj = new TData<string>();
            long excludeId = entity.Id.IsNullOrZero() ? 0 : entity.Id.Value;
            string key = (shareKey ?? string.Empty).Trim();
            try
            {
                // 同一 share 标识只允许一条转换记录（新增按 0 排除；编辑排除自身，避免改成他人已占用的链接）
                if (key.Length > 0 && await panShortUrlService.ExistsShortKey(key, excludeId))
                {
                    obj.Tag = 0;
                    obj.Message = "该链接已存在（短码 " + key + "），无需重复添加";
                    return obj;
                }

                await panShortUrlService.SaveForm(entity, shortUrlPrefix, key);
                obj.Tag = 1;
                obj.Message = "保存成功";
            }
            catch (Exception ex)
            {
                // 记录完整异常便于排查，前端只返回友好提示，避免暴露 SQL 细节
                LogHelper.Error(ex);
                obj.Tag = 0;
                // 并发下判重可能被绕过，唯一索引 uk_short_key 报重复键时同样给中文提示
                obj.Message = IsDuplicateKeyException(ex)
                    ? "该链接已存在，无需重复添加"
                    : "保存失败，请稍后重试";
            }
            return obj;
        }

        /// <summary>是否为唯一键冲突（并发重复提交 share 标识时由数据库兜底报出）。</summary>
        private static bool IsDuplicateKeyException(Exception ex)
        {
            for (Exception current = ex; current != null; current = current.InnerException)
            {
                string message = current.Message ?? string.Empty;
                if (message.IndexOf("Duplicate entry", StringComparison.OrdinalIgnoreCase) >= 0
                    || message.IndexOf("uk_short_key", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        public async Task<TData> DeleteForm(string ids)
        {
            TData obj = new TData();
            if (string.IsNullOrWhiteSpace(ids))
            {
                obj.Message = "参数错误，未选择要删除的记录";
                return obj;
            }
            long[] idArr = TextHelper.SplitToArray<long>(ids, ',');
            if (idArr.Length == 0)
            {
                obj.Message = "参数错误，未选择要删除的记录";
                return obj;
            }
            await panShortUrlService.DeleteForm(idArr);
            obj.Tag = 1;
            return obj;
        }

        /// <summary>浏览次数累加（前台跳转时由防刷判定后调用，按记录 Id 精确累加）</summary>
        public async Task IncreaseViewTimes(long id)
        {
            await panShortUrlService.IncreaseViewTimes(id);
        }

        #endregion
    }
}