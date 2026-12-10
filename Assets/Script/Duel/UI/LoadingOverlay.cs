using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Màn hình Loading phủ toàn màn hình khi chuyển giữa Menu và trận đấu.
    /// Mỗi lần hiện chọn ngẫu nhiên 1 ảnh trong thư mục Assets/Resources/Loading (không lặp lại ảnh vừa dùng).
    /// Muốn thêm/bớt ảnh chỉ cần thả file ảnh vào thư mục đó.
    /// </summary>
    public sealed class LoadingOverlay : MonoBehaviour
    {
        private const string ResourceFolder = "Loading";
        private const float FadeInSeconds = 0.15f;
        private const float FadeOutSeconds = 0.3f;

        private static LoadingOverlay _instance;
        private static Texture2D[] _textures;
        private static int _lastIndex = -1;

        /// <summary>Đang hiện (kể cả lúc đang mờ dần). GameManager chờ biến này tắt rồi mới đếm ngược.</summary>
        public static bool IsBusy => _instance != null && _instance._visible;

        private CanvasGroup _group;
        private RawImage _art;
        private TMP_Text _label;
        private bool _visible;
        private float _shownAt;
        private int _showToken;

        /// <summary>Hiện màn Loading với ảnh ngẫu nhiên. Trả về sau khi đã hiện rõ để che mọi thay đổi phía sau.</summary>
        public static async UniTask ShowAsync()
        {
            LoadingOverlay overlay = GetOrCreate();
            overlay._showToken++;
            overlay.PickRandomArt();
            overlay._visible = true;
            overlay._shownAt = Time.unscaledTime;
            overlay.gameObject.SetActive(true);
            await overlay.FadeAsync(1f, FadeInSeconds);
        }

        /// <summary>Ẩn màn Loading, nhưng đảm bảo đã hiện tối thiểu <paramref name="minVisibleSeconds"/> giây để người chơi kịp thấy.</summary>
        public static async UniTask HideAsync(float minVisibleSeconds)
        {
            LoadingOverlay overlay = _instance;
            if (overlay == null || !overlay._visible) return;

            int token = overlay._showToken;
            float remaining = minVisibleSeconds - (Time.unscaledTime - overlay._shownAt);
            if (remaining > 0f)
            {
                await UniTask.Delay(Mathf.CeilToInt(remaining * 1000f), ignoreTimeScale: true);
            }

            // Nếu trong lúc chờ có lần Show mới thì để lần Show đó tự quyết định.
            if (overlay == null || token != overlay._showToken) return;

            await overlay.FadeAsync(0f, FadeOutSeconds);
            if (overlay != null && token == overlay._showToken)
            {
                overlay._visible = false;
                overlay.gameObject.SetActive(false);
            }
        }

        private static LoadingOverlay GetOrCreate()
        {
            if (_instance != null) return _instance;

            var go = new GameObject("LoadingOverlay");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LoadingOverlay>();
            _instance.Build();
            return _instance;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            gameObject.AddComponent<GraphicRaycaster>();
            _group = gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;

            // Nền đen phòng khi chưa có ảnh nào
            RectTransform bg = CreateStretch("Background", transform as RectTransform);
            Image bgImage = bg.gameObject.AddComponent<Image>();
            bgImage.color = Color.black;

            RectTransform art = CreateStretch("Art", transform as RectTransform);
            _art = art.gameObject.AddComponent<RawImage>();
            _art.color = Color.white;
            _art.raycastTarget = false;

            // Dải tối ở đáy để chữ LOADING dễ đọc
            var shade = new GameObject("BottomShade", typeof(RectTransform));
            shade.transform.SetParent(transform, false);
            RectTransform shadeRt = shade.GetComponent<RectTransform>();
            shadeRt.anchorMin = new Vector2(0f, 0f);
            shadeRt.anchorMax = new Vector2(1f, 0f);
            shadeRt.pivot = new Vector2(0.5f, 0f);
            shadeRt.sizeDelta = new Vector2(0f, 200f);
            Image shadeImage = shade.AddComponent<Image>();
            shadeImage.color = new Color(0f, 0f, 0f, 0.55f);
            shadeImage.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(transform, false);
            RectTransform labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = new Vector2(0.5f, 0f);
            labelRt.anchorMax = new Vector2(0.5f, 0f);
            labelRt.pivot = new Vector2(0.5f, 0f);
            labelRt.anchoredPosition = new Vector2(0f, 70f);
            labelRt.sizeDelta = new Vector2(700f, 80f);
            var tmp = labelGo.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
            tmp.fontSize = 54f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            tmp.text = "LOADING";
            _label = tmp;

            gameObject.SetActive(false);
        }

        private static RectTransform CreateStretch(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private void PickRandomArt()
        {
            if (_textures == null)
            {
                _textures = Resources.LoadAll<Texture2D>(ResourceFolder);
            }

            if (_textures == null || _textures.Length == 0)
            {
                _art.texture = null;
                _art.enabled = false;
                return;
            }

            int index = Random.Range(0, _textures.Length);
            if (_textures.Length > 1 && index == _lastIndex)
            {
                index = (index + 1 + Random.Range(0, _textures.Length - 1)) % _textures.Length;
            }
            _lastIndex = index;

            Texture2D texture = _textures[index];
            _art.texture = texture;
            _art.enabled = true;

            // Phủ kín màn hình theo kiểu "cover": cắt phần dư thay vì kéo méo ảnh.
            float screenAspect = Screen.width / Mathf.Max(1f, Screen.height);
            float textureAspect = texture.width / Mathf.Max(1f, texture.height);
            Rect uv;
            if (screenAspect > textureAspect)
            {
                float h = textureAspect / screenAspect;
                uv = new Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
            else
            {
                float w = screenAspect / textureAspect;
                uv = new Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
            _art.uvRect = uv;
        }

        private async UniTask FadeAsync(float target, float seconds)
        {
            float start = _group.alpha;
            float elapsed = 0f;
            while (elapsed < seconds && this != null)
            {
                elapsed += Time.unscaledDeltaTime;
                _group.alpha = Mathf.Lerp(start, target, Mathf.Clamp01(elapsed / seconds));
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
            if (this != null) _group.alpha = target;
        }

        private void Update()
        {
            if (!_visible || _label == null) return;
            int dots = (int)(Time.unscaledTime * 2.5f) % 4;
            _label.text = "LOADING" + new string('.', dots);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }
}
