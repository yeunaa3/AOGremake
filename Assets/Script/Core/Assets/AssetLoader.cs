using System.Collections.Generic;
using UnityEngine;

namespace AOG.Core.Assets
{
    /// <summary>
    /// Kho nạp và cache tài nguyên tập trung (giống AssetLoader của Eatventure).
    /// Hiện dùng Resources.Load; chỉ tìm được file đặt trong thư mục Resources/.
    /// </summary>
    public static class AssetLoader
    {
        private static readonly Dictionary<string, Object> _cache = new();

        /// <summary>
        /// Nạp và cache Prefab theo tên/đường dẫn trong thư mục Resources.
        /// </summary>
        public static GameObject LoadPrefab(string key) => Load<GameObject>(key);

        /// <summary>
        /// Nạp và cache tài nguyên Unity bất kỳ theo tên key trong Resources.
        /// Có trong _cache rồi thì trả ngay từ RAM; chưa có mới đọc từ Resources.
        /// </summary>
        public static T Load<T>(string key) where T : Object
        {
            if (string.IsNullOrWhiteSpace(key)) return null;

            string cacheKey = $"{typeof(T).FullName}:{key}";
            if (_cache.TryGetValue(cacheKey, out Object cached) && cached != null)
            {
                return cached as T;
            }

            T loaded = Resources.Load<T>(key);
            if (loaded != null)
            {
                _cache[cacheKey] = loaded;
            }
            else
            {
                Debug.LogWarning($"[AssetLoader] Không tìm thấy '{key}' trong thư mục Resources.");
            }

            return loaded;
        }
    }
}
