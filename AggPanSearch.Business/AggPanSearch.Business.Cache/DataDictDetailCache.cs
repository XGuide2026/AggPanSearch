using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Cache.Factory;
using AggPanSearch.Entity.SystemManage;
using AggPanSearch.Service.SystemManage;

namespace AggPanSearch.Business.Cache
{
    /// <summary>
    /// 数据字典明细缓存
    /// </summary>
    public class DataDictDetailCache : BaseBusinessCache
    {
        private DataDictDetailService dataDictDetailService = new DataDictDetailService();

        public override string CacheKey
        {
            get
            {
                return this.GetType().Name;
            }
        }

        public async Task<List<DataDictDetailEntity>> GetList()
        {
            var cacheList = CacheFactory.Cache.GetCache<List<DataDictDetailEntity>>(CacheKey);
            if (cacheList == null)
            {
                var list = await dataDictDetailService.GetList(null);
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