using System.Collections;
using AOG.Core.Pool;
using UnityEngine;

namespace AOG.Duel
{
    /// <summary>
    /// Tự động trả GameObject về PoolManager sau lifetime giây.
    /// </summary>
    public sealed class AutoDestroy : MonoBehaviour
    {
        [Tooltip("Thời gian tồn tại trước khi tự trả về Pool (giây)")]
        [SerializeField] private float lifetime = 1.5f;

        private Coroutine returnRoutine;

        private void OnEnable()
        {
            ParticleSystem[] particles = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i].Clear(true);
                particles[i].Play(true);
            }

            if (returnRoutine != null) StopCoroutine(returnRoutine);
            returnRoutine = StartCoroutine(ReturnAfterDelay());
        }

        private void OnDisable()
        {
            if (returnRoutine != null)
            {
                StopCoroutine(returnRoutine);
                returnRoutine = null;
            }

            ParticleSystem[] particles = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private IEnumerator ReturnAfterDelay()
        {
            yield return new WaitForSeconds(Mathf.Max(0f, lifetime));
            returnRoutine = null;

            if (PoolManager.HasInstance)
            {
                PoolManager.Instance.Return(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }
}
