using System.Collections.Generic;
using System.Threading.Tasks;
using AggPanSearch.Cache.Factory;
using AggPanSearch.Entity.SystemManage;
using AggPanSearch.Service.SystemManage;

namespace AggPanSearch.Business.Cache
{
    /// <summary>
    /// 菜单数据缓存
    /// </summary>
    public class MenuCache : BaseBusinessCache
    {
        private MenuService menuService = new MenuService();

        public override string CacheKey
        {
            get
            {
                return this.GetType().Name;
            }
        }

        public async Task<List<MenuEntity>> GetList()
        {
            var cacheList = CacheFactory.Cache.GetCache<List<MenuEntity>>(CacheKey);
            if (cacheList == null)
            {
                var list = await menuService.GetList(null);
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