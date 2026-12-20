using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Cache.Factory;
using AggPanSearch.Entity.SystemManage;
using AggPanSearch.Service.SystemManage;

namespace AggPanSearch.Business.Cache
{
    /// <summary>
    /// 菜单授权数据缓存
    /// </summary>
    public class MenuAuthorizeCache : BaseBusinessCache
    {
        private MenuAuthorizeService menuAuthorizeService = new MenuAuthorizeService();

        public override string CacheKey
        {
            get
            {
                return this.GetType().Name;
            }
        }

        public async Task<List<MenuAuthorizeEntity>> GetList()
        {
            var cacheList = CacheFactory.Cache.GetCache<List<MenuAuthorizeEntity>>(CacheKey);
            if (cacheList == null)
            {
                var list = await menuAuthorizeService.GetList(null);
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