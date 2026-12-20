using AggPanSearch.Cache.Interface;
using AggPanSearch.MemoryCache;
using AggPanSearch.RedisCache;
using AggPanSearch.Util;

namespace AggPanSearch.Cache.Factory
{
    /// <summary>
    /// 缓存工厂：依据 SystemConfig.CacheProvider 选择 Memory / Redis 实现
    /// </summary>
    public class CacheFactory
    {
        private static ICache cache = null;
        private static readonly object lockHelper = new object();

        /// <summary>
        /// 全局唯一缓存实例
        /// </summary>
        public static ICache Cache
        {
            get
            {
                if (cache == null)
                {
                    lock (lockHelper)
                    {
                        if (cache == null)
                        {
                            switch (GlobalContext.SystemConfig?.CacheProvider)
                            {
                                case "Redis":
                                    cache = new RedisCacheImp();
                                    break;
                                default:
                                case "Memory":
                                    cache = new MemoryCacheImp();
                                    break;
                            }
                        }
                    }
                }
                return cache;
            }
        }
    }
}