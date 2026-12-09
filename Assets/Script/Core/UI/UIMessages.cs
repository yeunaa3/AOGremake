using ZBase.Foundation.PubSub;

namespace AOG.Core.UI
{
    /// <summary>Kênh PubSub dành riêng cho điều hướng UI (Screen, Modal, Activity, BackKey).</summary>
    public readonly struct UIScope { }

    /// <summary>Yêu cầu mở một Modal qua ModalContainer của ZBase.UnityScreenNavigator.</summary>
    public readonly struct ShowModalMessage : IMessage
    {
        public readonly string ResourcePath;
        public readonly object Data;
        public readonly bool PlayAnimation;
        public readonly bool LoadAsync;
        public readonly float? BackdropAlpha;
        public readonly bool? CloseOnBackdropClick;

        public ShowModalMessage(
            string resourcePath,
            object data = null,
            bool playAnimation = true,
            bool loadAsync = false,
            float? backdropAlpha = null,
            bool? closeOnBackdropClick = null)
        {
            ResourcePath = resourcePath;
            Data = data;
            PlayAnimation = playAnimation;
            LoadAsync = loadAsync;
            BackdropAlpha = backdropAlpha;
            CloseOnBackdropClick = closeOnBackdropClick;
        }
    }

    /// <summary>Yêu cầu đóng Modal đang nằm trên đỉnh ModalContainer.</summary>
    public readonly struct HideModalMessage : IMessage
    {
        public readonly bool PlayAnimation;
        public HideModalMessage(bool playAnimation = true) => PlayAnimation = playAnimation;
    }

    /// <summary>Yêu cầu đóng toàn bộ các Modal đang mở trong ModalContainer.</summary>
    public readonly struct HideAllModalsMessage : IMessage
    {
        public readonly bool PlayAnimation;
        public HideAllModalsMessage(bool playAnimation = false) => PlayAnimation = playAnimation;
    }

    /// <summary>Yêu cầu đẩy một Screen mới lên ScreenContainer.</summary>
    public readonly struct ShowScreenMessage : IMessage
    {
        public readonly string ResourcePath;
        public readonly object Data;
        public readonly bool PlayAnimation;
        public readonly bool LoadAsync;

        public ShowScreenMessage(string resourcePath, object data = null, bool playAnimation = true, bool loadAsync = false)
        {
            ResourcePath = resourcePath;
            Data = data;
            PlayAnimation = playAnimation;
            LoadAsync = loadAsync;
        }
    }

    /// <summary>Yêu cầu đóng Screen trên cùng của ScreenContainer để lùi về Screen trước.</summary>
    public readonly struct HideScreenMessage : IMessage
    {
        public readonly bool PlayAnimation;
        public HideScreenMessage(bool playAnimation = true) => PlayAnimation = playAnimation;
    }

    /// <summary>Yêu cầu hiển thị một Activity (lớp phủ nổi như Tutorial, Toast, Loading).</summary>
    public readonly struct ShowActivityMessage : IMessage
    {
        public readonly string ResourcePath;
        public readonly object Data;
        public readonly bool PlayAnimation;
        public readonly bool LoadAsync;

        public ShowActivityMessage(string resourcePath, object data = null, bool playAnimation = true, bool loadAsync = false)
        {
            ResourcePath = resourcePath;
            Data = data;
            PlayAnimation = playAnimation;
            LoadAsync = loadAsync;
        }
    }

    /// <summary>Yêu cầu ẩn một Activity đang mở theo ResourcePath.</summary>
    public readonly struct HideActivityMessage : IMessage
    {
        public readonly string ResourcePath;
        public readonly bool PlayAnimation;

        public HideActivityMessage(string resourcePath, bool playAnimation = true)
        {
            ResourcePath = resourcePath;
            PlayAnimation = playAnimation;
        }
    }

    /// <summary>Phát khi người chơi bấm phím Escape / nút Back hệ thống.</summary>
    public readonly struct BackKeyMessage : IMessage
    {
    }

    /// <summary>Báo cho các hệ thống khác biết hiện có Modal nào đang mở hay không.</summary>
    public readonly struct ModalVisibilityChangedMessage : IMessage
    {
        public readonly bool HasOpenModal;
        public ModalVisibilityChangedMessage(bool hasOpenModal) => HasOpenModal = hasOpenModal;
    }
}
