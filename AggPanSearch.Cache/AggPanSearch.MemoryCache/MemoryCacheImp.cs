using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json;
using AggPanSearch.Cache.Interface;
using AggPanSearch.Util;

namespace AggPanSearch.MemoryCache
{
    /// <summary>
    /// 内存缓存实现（IMemoryCache）
    /// </summary>
    public class MemoryCacheImp : ICache
    {
        private IMemoryCache cache = GlobalContext.ServiceProvider.GetService<IMemoryCache>();

        /// <summary>
        /// 设置缓存
        /// </summary>
        public bool SetCache<T>(string key, T value, DateTime? expireTime = null)
        {
            try
            {
                string json = JsonConvert.SerializeObject(value);
                if (expireTime == null)
                {
                    return cache.Set(key, json) != null;
                }
                else
                {
                    return cache.Set(key, json, expireTime.Value - DateTime.Now) != null;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
            return false;
        }

        /// <summary>
        /// 移除缓存
        /// </summary>
        public bool RemoveCache(string key)
        {
            cache.Remove(key);
            return true;
        }

        /// <summary>
        /// 获取缓存
        /// </summary>
        public T GetCache<T>(string key)
        {
            try
            {
                var value = cache.Get(key);
                if (value == null)
                {
                    return default(T);
                }
                return JsonConvert.DeserializeObject<T>(value.ToString());
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
            return default(T);
        }

        #region Hash

        /// <summary>
        /// 设置 Hash 单个字段
        /// </summary>
        public int SetHashFieldCache<T>(string key, string fieldKey, T fieldValue)
        {
            return SetHashFieldCache(key, new Dictionary<string, T> { { fieldKey, fieldValue } });
        }

        /// <summary>
        /// 批量设置 Hash 字段
        /// </summary>
        public int SetHashFieldCache<T>(string key, Dictionary<string, T> dict)
        {
            int count = 0;
            foreach (string fieldKey in dict.Keys)
            {
                var json = JsonConvert.SerializeObject(dict[fieldKey]);
                Dictionary<string, string> hashFields = GetHashFields(key);
                hashFields[fieldKey] = json;
                if (cache.Set(key, hashFields) != null)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// 获取 Hash 单个字段
        /// </summary>
        public T GetHashFieldCache<T>(string key, string fieldKey)
        {
            var hashValue = GetHashValue(key, fieldKey);
            if (string.IsNullOrEmpty(hashValue))
            {
                return default(T);
            }
            return JsonConvert.DeserializeObject<T>(hashValue);
        }

        /// <summary>
        /// 获取多个 Hash 字段
        /// </summary>
        public Dictionary<string, T> GetHashFieldCache<T>(string key, Dictionary<string, T> dict)
        {
            foreach (string fieldKey in dict.Keys)
            {
                var hashValue = GetHashValue(key, fieldKey);
                if (string.IsNullOrEmpty(hashValue))
                {
                    dict[fieldKey] = default(T);
                }
                else
                {
                    dict[fieldKey] = JsonConvert.DeserializeObject<T>(hashValue);
                }
            }
            return dict;
        }

        /// <summary>
        /// 获取整个 Hash
        /// </summary>
        public Dictionary<string, T> GetHashCache<T>(string key)
        {
            Dictionary<string, T> dict = new Dictionary<string, T>();
            Dictionary<string, string> hashFields = GetHashFields(key);
            foreach (string field in hashFields.Keys)
            {
                dict[field] = JsonConvert.DeserializeObject<T>(hashFields[field]);
            }
            return dict;
        }

        /// <summary>
        /// 获取 Hash 所有值
        /// </summary>
        public List<T> GetHashToListCache<T>(string key)
        {
            List<T> list = new List<T>();
            Dictionary<string, string> hashFields = GetHashFields(key);
            foreach (string field in hashFields.Keys)
            {
                list.Add(JsonConvert.DeserializeObject<T>(hashFields[field]));
            }
            return list;
        }

        /// <summary>
        /// 移除 Hash 单个字段
        /// </summary>
        public bool RemoveHashFieldCache(string key, string fieldKey)
        {
            Dictionary<string, bool> dict = new Dictionary<string, bool> { { fieldKey, false } };
            dict = RemoveHashFieldCache(key, dict);
            return dict[fieldKey];
        }

        /// <summary>
        /// 批量移除 Hash 字段
        /// </summary>
        public Dictionary<string, bool> RemoveHashFieldCache(string key, Dictionary<string, bool> dict)
        {
            Dictionary<string, string> hashFields = GetHashFields(key);
            foreach (string fieldKey in dict.Keys)
            {
                dict[fieldKey] = hashFields.Remove(fieldKey);
            }
            cache.Set(key, hashFields);
            return dict;
        }

        #endregion

        #region 私有方法
        private Dictionary<string, string> GetHashFields(string key)
        {
            var value = cache.Get(key);
            if (value == null)
            {
                return new Dictionary<string, string>();
            }
            return JsonConvert.DeserializeObject<Dictionary<string, string>>(value.ToString());
        }

        private string GetHashValue(string key, string fieldKey)
        {
            var value = cache.Get(key);
            if (value == null)
            {
                return string.Empty;
            }
            Dictionary<string, string> hashFields = JsonConvert.DeserializeObject<Dictionary<string, string>>(value.ToString());
            string fieldValue;
            if (hashFields.TryGetValue(fieldKey, out fieldValue))
            {
                return fieldValue;
            }
            return string.Empty;
        }
        #endregion
    }
}