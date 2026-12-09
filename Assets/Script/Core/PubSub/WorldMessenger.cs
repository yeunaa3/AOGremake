using System;
using UnityEngine;
using ZBase.Foundation.PubSub;
using ZPubSubLogger = ZBase.Foundation.PubSub.ILogger;

namespace AOG.Core.PubSub
{
    /// <summary>
    /// Điểm truy cập PubSub chuẩn dùng ZBase.Foundation.PubSub (tương tự WorldMessenger của Eatventure).
    /// Tách rõ Publisher / Subscriber và hỗ trợ phân kênh theo Scope&lt;TScope&gt;() hoặc Global().
    /// </summary>
    public static class WorldMessenger
    {
        private sealed class QuietWarningLogger : ZPubSubLogger
        {
            public void LogWarning(string message) { }
            public void LogError(string message) => Debug.LogError(message);
            public void LogException(Exception exception) => Debug.LogException(exception);
        }

        private static Messenger _instance;

        /// <summary>
        /// Logger bỏ qua cảnh báo "chưa có người nghe" cho các broadcast tùy chọn giữa các scene,
        /// vẫn giữ nguyên Debug.LogError và Debug.LogException.
        /// </summary>
        public static readonly ZPubSubLogger QuietLogger = new QuietWarningLogger();

        private static Messenger Instance => _instance ??= new Messenger();

        /// <summary>Cổng phát tin nhắn (chỉ có quyền Publish / PublishAsync).</summary>
        public static MessagePublisher Publisher => Instance.MessagePublisher;

        /// <summary>Cổng lắng nghe tin nhắn (chỉ có quyền Subscribe).</summary>
        public static MessageSubscriber Subscriber => Instance.MessageSubscriber;

        /// <summary>Cổng phát tin ẩn danh không cần kiểu dữ liệu cụ thể.</summary>
        public static AnonPublisher AnonPublisher => Instance.AnonPublisher;

        /// <summary>Cổng lắng nghe tin ẩn danh.</summary>
        public static AnonSubscriber AnonSubscriber => Instance.AnonSubscriber;

        /// <summary>
        /// Khởi tạo lại tổng đài mỗi lần bấm Play trong Editor (hỗ trợ tắt Domain Reload).
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            _instance?.Dispose();
            _instance = new Messenger();
        }
    }
}
