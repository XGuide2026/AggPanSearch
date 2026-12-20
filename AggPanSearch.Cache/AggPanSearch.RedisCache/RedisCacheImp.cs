using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using StackExchange.Redis;
using AggPanSearch.Cache.Interface;
using AggPanSearch.Util;

namespace AggPanSearch.RedisCache
{
    /// <summary>
    /// Redis 缓存实现（StackExchange.Redis）
    /// </summary>
    public class RedisCacheImp : ICache, IDisposable
    {
        private IDatabase cache;
        private ConnectionMultiplexer connection;

        public RedisCacheImp()
        {
            connection = ConnectionMultiplexer.Connect(GlobalContext.SystemConfig.RedisConnectionString);
            cache = connection.GetDatabase();
        }

        /// <summary>
        /// 设置缓存
        /// </summary>
        public bool SetCache<T>(string key, T value, DateTime? expireTime = null)
        {
            try
            {
                var jsonOption = new JsonSerializerSettings()
                {
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                };
                string strValue = JsonConvert.SerializeObject(value, jsonOption);
                if (string.IsNullOrEmpty(strValue))
                {
                    return false;
                }
                if (expireTime == null)
                {
                    return cache.StringSet(key, strValue);
                }
                else
                {
                    return cache.StringSet(key, strValue, expireTime.Value - DateTime.Now);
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
            return cache.KeyDelete(key);
        }

        /// <summary>
        /// 获取缓存
        /// </summary>
        public T GetCache<T>(string key)
        {
            var t = default(T);
            try
            {
                var value = cache.StringGet(key);
                if (string.IsNullOrEmpty(value))
                {
                    return t;
                }
                t = JsonConvert.DeserializeObject<T>(value);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }
            return t;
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
            var jsonOption = new JsonSerializerSettings()
            {
                ReferenceLoopHandling = ReferenceLoopHandling.Ignore
            };
            foreach (string fieldKey in dict.Keys)
            {
                string fieldValue = JsonConvert.SerializeObject(dict[fieldKey], jsonOption);
                if (cache.HashSet(key, fieldKey, fieldValue))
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
            var dict = GetHashFieldCache(key, new Dictionary<string, T> { { fieldKey, default(T) } });
            return dict[fieldKey];
        }

        /// <summary>
        /// 获取多个 Hash 字段
        /// </summary>
        public Dictionary<string, T> GetHashFieldCache<T>(string key, Dictionary<string, T> dict)
        {
            foreach (string fieldKey in dict.Keys)
            {
                RedisValue fieldValue = cache.HashGet(key, fieldKey);
                if (fieldValue.HasValue)
                {
                    dict[fieldKey] = JsonConvert.DeserializeObject<T>(fieldValue);
                }
                else
                {
                    dict[fieldKey] = default(T);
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
            var hashFields = cache.HashGetAll(key);
            foreach (HashEntry field in hashFields)
            {
                dict[field.Name] = JsonConvert.DeserializeObject<T>(field.Value);
            }
            return dict;
        }

        /// <summary>
        /// 获取 Hash 所有值
        /// </summary>
        public List<T> GetHashToListCache<T>(string key)
        {
            List<T> list = new List<T>();
            var hashFields = cache.HashGetAll(key);
            foreach (HashEntry field in hashFields)
            {
                list.Add(JsonConvert.DeserializeObject<T>(field.Value));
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
            foreach (string fieldKey in dict.Keys)
            {
                dict[fieldKey] = cache.HashDelete(key, fieldKey);
            }
            return dict;
        }

        #endregion

        public void Dispose()
        {
            if (connection != null)
            {
                connection.Close();
            }
            GC.SuppressFinalize(this);
        }
    }
}