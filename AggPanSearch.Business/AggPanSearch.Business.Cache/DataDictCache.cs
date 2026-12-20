using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Cache.Factory;
using AggPanSearch.Entity.SystemManage;
using AggPanSearch.Service.SystemManage;

namespace AggPanSearch.Business.Cache
{
    /// <summary>
    /// 数据字典缓存
    /// </summary>
    public class DataDictCache : BaseBusinessCache
    {
        private DataDictService dataDictService = new DataDictService();

        public override string CacheKey
        {
            get
            {
                return this.GetType().Name;
            }
        }

        public async Task<List<DataDictEntity>> GetList()
        {
            var cacheList = CacheFactory.Cache.GetCache<List<DataDictEntity>>(CacheKey);
            if (cacheList == null)
            {
                var list = await dataDictService.GetList(null);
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