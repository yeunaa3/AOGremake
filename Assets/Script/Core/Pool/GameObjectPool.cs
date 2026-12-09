using System.Collections.Generic;
using UnityEngine;

namespace AOG.Core.Pool
{
    public interface IPoolable
    {
        void OnReturnToPool();
    }

    /// <summary>
    /// Một ngăn tủ chứa các bản sao của cùng 1 Prefab.
    /// </summary>
    public sealed class GameObjectPool
    {
        private readonly GameObject _prefab;
        private readonly Transform _container;
        private readonly Queue<GameObject> _available = new();
        private readonly HashSet<GameObject> _pooledSet = new();
        private readonly HashSet<GameObject> _activeSet = new();
        private readonly Vector3 _defaultScale;

        public GameObjectPool(GameObject prefab, Transform container)
        {
            _prefab = prefab;
            _container = container;
            _defaultScale = prefab.transform.localScale;
        }

        /// <summary>
        /// Tạo sẵn cho đủ count bản sao đang tắt nằm chờ trong ngăn tủ.
        /// </summary>
        public void Prewarm(int count)
        {
            int missing = count - _available.Count;
            for (int i = 0; i < missing; i++)
            {
                GameObject obj = CreateNewObject();
                _available.Enqueue(obj);
                _pooledSet.Add(obj);
            }
        }

        /// <summary>
        /// Lấy 1 object từ hàng đợi (hết thì tạo mới), đặt vị trí/góc quay rồi trả ra dùng.
        /// </summary>
        public GameObject Rent(Vector3 position, Quaternion rotation, Transform parent = null, bool activate = true)
        {
            GameObject obj = PopAvailable() ?? CreateNewObject();

            Transform t = obj.transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(position, rotation);
            t.localScale = _defaultScale;

            _activeSet.Add(obj);
            if (activate && !obj.activeSelf)
            {
                obj.SetActive(true);
            }

            return obj;
        }

        /// <summary>
        /// Tắt object và cất lại vào hàng đợi của ngăn tủ (chặn trả trùng 2 lần).
        /// </summary>
        public void Return(GameObject obj)
        {
            if (obj == null)
            {
                _activeSet.Remove(obj);
                return;
            }

            if (_pooledSet.Contains(obj)) return;

            var poolables = obj.GetComponents<IPoolable>();
            for (int i = 0; i < poolables.Length; i++)
            {
                poolables[i].OnReturnToPool();
            }

            _activeSet.Remove(obj);
            if (obj.activeSelf) obj.SetActive(false);
            if (_container != null) obj.transform.SetParent(_container, false);
            obj.transform.localScale = _defaultScale;

            _available.Enqueue(obj);
            _pooledSet.Add(obj);
        }

        /// <summary>
        /// Thu hồi toàn bộ các object đang bật của ngăn tủ này về lại kho.
        /// </summary>
        public void ReturnAll()
        {
            if (_activeSet.Count == 0) return;

            var snapshot = new List<GameObject>(_activeSet);
            for (int i = 0; i < snapshot.Count; i++)
            {
                Return(snapshot[i]);
            }
        }

        private GameObject PopAvailable()
        {
            while (_available.Count > 0)
            {
                GameObject candidate = _available.Dequeue();
                _pooledSet.Remove(candidate);
                if (candidate != null) return candidate;
            }
            return null;
        }

        private GameObject CreateNewObject()
        {
            GameObject obj = Object.Instantiate(_prefab, _container);
            obj.name = _prefab.name;
            if (obj.activeSelf) obj.SetActive(false);
            return obj;
        }
    }
}
