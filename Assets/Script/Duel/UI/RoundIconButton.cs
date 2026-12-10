using AOG.Core.Assets;
using UnityEngine;
using UnityEngine.UI;

namespace AOG.Duel
{
    /// <summary>
    /// Kiểu nút biểu tượng thống nhất cho toàn game (dấu X, nút Dừng, nút ?, nút Cài đặt...):
    /// hình TRÒN, to hơn một chút cho dễ bấm trên điện thoại, viền sáng + nền đỏ sẫm.
    /// Gọi Apply() nhiều lần vẫn an toàn (chỉ áp dụng một lần cho mỗi nút).
    /// </summary>
    public static class RoundIconButton
    {
        private static readonly Color RingColor = new Color(0.95f, 0.90f, 0.90f, 0.95f);
        private static readonly Color FillColor = new Color(0.16f, 0.05f, 0.07f, 0.97f);
        private const float RingThickness = 3f;

        /// <summary>Màu đỏ dùng cho mọi nút đóng (dấu X).</summary>
        public static readonly Color CloseRed = new Color(0.86f, 0.16f, 0.18f, 1f);

        private static Sprite _circle;

        private sealed class AppliedMarker : MonoBehaviour { }

        /// <param name="minSize">Đường kính tối thiểu (đơn vị canvas 1920x1080).</param>
        /// <param name="growth">Hệ số phóng so với cạnh lớn nhất hiện tại.</param>
        /// <param name="fillColor">Màu nền bên trong vòng viền; null = đỏ sẫm mặc định.</param>
        public static void Apply(Button button, float minSize = 72f, float growth = 1.12f, Color? fillColor = null)
        {
            if (button == null) return;
            if (button.GetComponent<AppliedMarker>() != null) return;

            RectTransform rt = button.transform as RectTransform;
            Image image = button.targetGraphic as Image;
            if (image == null) image = button.GetComponent<Image>();
            if (rt == null || image == null) return;

            button.gameObject.AddComponent<AppliedMarker>();

            Vector2 oldSize = rt.rect.size;
            float oldMax = Mathf.Max(1f, Mathf.Max(oldSize.x, oldSize.y));
            float newSize = Mathf.Max(minSize, oldMax * growth);

            // Chỉ đổi kích thước khi nút có kích thước cố định (không kéo giãn theo cha).
            bool fixedSize = rt.anchorMin == rt.anchorMax;
            if (fixedSize)
            {
                rt.sizeDelta = new Vector2(newSize, newSize);

                // Biểu tượng/chữ bên trong cũng phóng theo để không bị nhỏ lọt thỏm.
                float ratio = newSize / oldMax;
                foreach (Transform child in rt)
                {
                    RectTransform childRect = child as RectTransform;
                    if (childRect != null && childRect.anchorMin == childRect.anchorMax)
                    {
                        childRect.localScale *= ratio;
                    }
                }
            }

            // Nền ngoài = viền sáng hình tròn; lớp "Fill" thụt vào một chút tạo thành vòng viền.
            Sprite circle = GetCircleSprite();
            image.sprite = circle;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.color = RingColor;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(rt, false);
            fillGo.transform.SetAsFirstSibling();
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(RingThickness, RingThickness);
            fillRect.offsetMax = new Vector2(-RingThickness, -RingThickness);
            var fillImage = fillGo.GetComponent<Image>();
            fillImage.sprite = circle;
            fillImage.type = Image.Type.Simple;
            fillImage.color = fillColor ?? FillColor;
            fillImage.raycastTarget = false;

            // Ảnh con kiểu khung cũ (nếu có) không còn cần: bỏ để khỏi đè lên hình tròn.
            Outline oldOutline = button.GetComponent<Outline>();
            if (oldOutline != null) Object.Destroy(oldOutline);

            // Đưa nút lên lớp vẽ trên cùng: nhiều nút (như dấu X) nằm trước các khung nội dung trong danh sách con
            // nên bị các khung đó vẽ đè lên, nhất là sau khi được phóng to.
            rt.SetAsLastSibling();
        }

        private static Sprite GetCircleSprite()
        {
            if (_circle != null) return _circle;

            LoadoutDatabase db = AssetLoader.Load<LoadoutDatabase>("LoadoutDatabase");
            if (db != null && db.CircleSprite != null)
            {
                _circle = db.CircleSprite;
                return _circle;
            }

            // Dự phòng: tự vẽ một hình tròn mịn.
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            float radius = size * 0.5f - 1f;
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _circle = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _circle;
        }
    }
}
