using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Cache.Factory;
using AggPanSearch.Entity.SystemManage;
using AggPanSearch.Service.SystemManage;

namespace AggPanSearch.Business.Cache
{
    /// <summary>
    /// 区域数据缓存
    /// </summary>
    public class AreaCache : BaseBusinessCache
    {
        private AreaService areaService = new AreaService();

        public override string CacheKey
        {
            get
            {
                return this.GetType().Name;
            }
        }

        public async Task<List<AreaEntity>> GetList()
        {
            var cacheList = CacheFactory.Cache.GetCache<List<AreaEntity>>(CacheKey);
            if (cacheList == null)
            {
                var list = await areaService.GetList(null);
                CacheFactory.Cache.SetCache(CacheKey, list);
                return list;
            }
            else
            {
                return cacheList;
            }
        }
    }
}