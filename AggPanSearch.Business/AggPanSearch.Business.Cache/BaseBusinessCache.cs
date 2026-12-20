using AggPanSearch.Cache.Factory;

namespace AggPanSearch.Business.Cache
{
    /// <summary>
    /// 业务缓存基类
    /// </summary>
    public abstract class BaseBusinessCache
    {
        /// <summary>
        /// 缓存键（子类默认使用类名）
        /// </summary>
        public abstract string CacheKey { get; }

        /// <summary>
        /// 移除缓存
        /// </summary>
        public virtual bool Remove()
        {
            return CacheFactory.Cache.RemoveCache(CacheKey);
        }
    }
}