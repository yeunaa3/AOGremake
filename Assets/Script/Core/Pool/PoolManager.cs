using System.Collections;
using System.Collections.Generic;
using AOG.Core.Assets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOG.Core.Pool
{
    /// <summary>
    /// Kho Pool duy nhất toàn game (giống PoolManager của Eatventure).
    /// Mọi nơi chỉ gọi PoolManager.Instance.Rent(...) và PoolManager.Instance.Return(...).
    /// </summary>
    [DefaultExecutionOrder(-120)]
    public sealed class PoolManager : MonoBehaviour
    {
        private static PoolManager _singleton;
        private static bool _isQuitting;

        /// <summary>
        /// Cổng truy cập duy nhất tới PoolManager toàn game.
        /// </summary>
        public static PoolManager Instance
        {
            get
            {
                if (_isQuitting) return null;
                if (_singleton == null)
                {
                    _singleton = FindFirstObjectByType<PoolManager>();
                    if (_singleton == null)
                    {
                        var go = new GameObject("[Core] PoolManager");
                        _singleton = go.AddComponent<PoolManager>();
                    }
                    DontDestroyOnLoad(_singleton.gameObject);
                }
                return _singleton;
            }
        }

        /// <summary>
        /// Kiểm tra xem PoolManager đang tồn tại hay chưa mà không tự tạo mới.
        /// </summary>
        public static bool HasInstance => _singleton != null && !_isQuitting;

        private readonly Dictionary<GameObject, GameObjectPool> _poolsByPrefab = new();
        private readonly Dictionary<GameObject, GameObjectPool> _objToPool = new();
        private readonly Dictionary<GameObject, Coroutine> _delayedReturns = new();

        private void Awake()
        {
            if (_singleton != null && _singleton != this)
            {
                Destroy(gameObject);
                return;
            }

            _singleton = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;
            if (_singleton == this) _singleton = null;
        }

        private void OnApplicationQuit() => _isQuitting = true;

        /// <summary>
        /// Tạo sẵn count bản sao đang tắt của Prefab để lúc dùng không khựng hình.
        /// </summary>
        public void Prewarm(GameObject prefab, int count)
        {
            if (prefab != null && count > 0)
            {
                GetOrCreatePool(prefab).Prewarm(count);
            }
        }

        /// <summary>
        /// Mượn 1 object bằng tên file trong thư mục Resources (nhờ AssetLoader tìm hộ Prefab).
        /// </summary>
        public GameObject Rent(string resourceKey, Vector3 position, Quaternion rotation, Transform parent = null, bool activate = true)
        {
            GameObject prefab = AssetLoader.LoadPrefab(resourceKey);
            return prefab != null ? Rent(prefab, position, rotation, parent, activate) : null;
        }

        /// <summary>
        /// Mượn 1 bản sao từ Prefab tại vị trí và góc quay chỉ định.
        /// </summary>
        public GameObject Rent(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null, bool activate = true)
        {
            if (prefab == null) return null;

            GameObjectPool pool = GetOrCreatePool(prefab);
            GameObject spawned = pool.Rent(position, rotation, parent, activate);
            _objToPool[spawned] = pool;
            CancelDelayedReturn(spawned);
            return spawned;
        }

        /// <summary>
        /// Mượn 1 bản sao và lấy luôn Component kiểu T gắn trên nó (ví dụ Arrow, ParticleSystem).
        /// </summary>
        public T Rent<T>(T prefabComponent, Vector3 position, Quaternion rotation, Transform parent = null, bool activate = true) where T : Component
        {
            if (prefabComponent == null) return null;
            GameObject spawned = Rent(prefabComponent.gameObject, position, rotation, parent, activate);
            return spawned != null ? spawned.GetComponent<T>() : null;
        }

        /// <summary>
        /// Trả object đang dùng về đúng ngăn tủ cũ của nó.
        /// </summary>
        public void Return(GameObject targetObj)
        {
            if (targetObj == null) return;
            CancelDelayedReturn(targetObj);

            if (_objToPool.TryGetValue(targetObj, out GameObjectPool pool))
            {
                pool.Return(targetObj);
            }
            else
            {
                Destroy(targetObj);
            }
        }

        /// <summary>
        /// Hẹn giờ sau delaySeconds giây thì tự động trả object về kho.
        /// </summary>
        public void ReturnAfterDelay(GameObject targetObj, float delaySeconds)
        {
            if (targetObj == null) return;
            CancelDelayedReturn(targetObj);

            if (delaySeconds <= 0f || !gameObject.activeInHierarchy)
            {
                Return(targetObj);
                return;
            }

            _delayedReturns[targetObj] = StartCoroutine(DelayedReturnRoutine(targetObj, delaySeconds));
        }

        /// <summary>
        /// Thu hồi toàn bộ mọi object đang active của tất cả các ngăn về kho (hay dùng khi hết trận).
        /// </summary>
        public void ReturnAll()
        {
            foreach (Coroutine routine in _delayedReturns.Values)
            {
                if (routine != null) StopCoroutine(routine);
            }
            _delayedReturns.Clear();

            foreach (GameObjectPool pool in _poolsByPrefab.Values)
            {
                pool.ReturnAll();
            }
        }

        private GameObjectPool GetOrCreatePool(GameObject prefab)
        {
            // Nếu người gọi lỡ truyền vào 1 bản sao đang active (như TrapObject đẻ bẫy con),
            // tự tra ngược về đúng ngăn kho gốc thay vì tạo ngăn kho trùng.
            if (_objToPool.TryGetValue(prefab, out GameObjectPool sourcePool))
            {
                return sourcePool;
            }

            if (_poolsByPrefab.TryGetValue(prefab, out GameObjectPool existing))
            {
                return existing;
            }

            var bucket = new GameObject($"Pool_{prefab.name}");
            bucket.transform.SetParent(transform, false);

            var newPool = new GameObjectPool(prefab, bucket.transform);
            _poolsByPrefab.Add(prefab, newPool);
            return newPool;
        }

        private void CancelDelayedReturn(GameObject targetObj)
        {
            if (targetObj != null && _delayedReturns.TryGetValue(targetObj, out Coroutine routine))
            {
                if (routine != null) StopCoroutine(routine);
                _delayedReturns.Remove(targetObj);
            }
        }

        private IEnumerator DelayedReturnRoutine(GameObject targetObj, float delaySeconds)
        {
            yield return new WaitForSeconds(delaySeconds);
            _delayedReturns.Remove(targetObj);
            if (targetObj != null) Return(targetObj);
        }

        /// <summary>
        /// Thu hồi toàn bộ object và dọn các khóa đã bị Destroy sau khi tháo gỡ Arena Prefab hoặc unload Scene.
        /// </summary>
        public void CleanupAfterArenaUnload()
        {
            ReturnAll();

            var deadKeys = new List<GameObject>();
            foreach (var kv in _objToPool)
            {
                if (kv.Key == null) deadKeys.Add(kv.Key);
            }
            for (int i = 0; i < deadKeys.Count; i++)
            {
                _objToPool.Remove(deadKeys[i]);
            }
        }

        private void HandleSceneUnloaded(Scene unloadedScene)
        {
            CleanupAfterArenaUnload();
        }
    }
}
