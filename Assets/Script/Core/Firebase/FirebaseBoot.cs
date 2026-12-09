using Firebase;
using Firebase.Extensions;
using UnityEngine;

namespace AOG.Core.FirebaseService
{
    /// <summary>
    /// Khoi tao Firebase Core ngay khi mo game va kiem tra trang thai ket noi SDK.
    /// </summary>
    public sealed class FirebaseBoot : MonoBehaviour
    {
        public static FirebaseBoot Instance { get; private set; }
        public static bool IsReady => Instance != null && Instance.isReady;

        private static bool _isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBoot()
        {
            if (_isQuitting || Instance != null) return;
            FirebaseBoot existing = FindFirstObjectByType<FirebaseBoot>();
            if (existing != null)
            {
                Instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject go = new GameObject("FirebaseBoot");
            go.AddComponent<FirebaseBoot>();
            go.AddComponent<FirebasePracticeLab>();
        }

        [Header("Trang Thai Firebase (Xem truc tiep khi Play)")]
        [SerializeField] private bool isReady;
        [SerializeField] private string appName;
        [SerializeField] private string projectId;
        [SerializeField] private string dependencyStatusText = "Checking...";

        private void Awake()
        {
            _isQuitting = false;
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            Debug.Log("[Firebase] Dang kiem tra Firebase dependencies...");
            FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(task =>
            {
                DependencyStatus status = task.Result;
                dependencyStatusText = status.ToString();

                if (status == DependencyStatus.Available)
                {
                    FirebaseApp app = FirebaseApp.DefaultInstance;
                    isReady = true;
                    appName = app.Name;
                    projectId = app.Options != null ? app.Options.ProjectId : string.Empty;
                    Debug.Log($"<color=green>[Firebase] Ket noi thanh cong! App={appName}, ProjectId={projectId}</color>");
                }
                else
                {
                    isReady = false;
                    Debug.LogError($"[Firebase] Loi khoi tao dependencies: {status}");
                }
            });
        }

        private void OnApplicationQuit() => _isQuitting = true;

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
