using System;
using System.Collections.Generic;
using AOG.Core.PubSub;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ZBase.Foundation.PubSub;
using ZBase.UnityScreenNavigator.Core.Modals;

namespace AOG.Core.UI
{
    /// <summary>
    /// Lớp nền cho mọi Popup/Modal kế thừa ZBase.UnityScreenNavigator.Core.Modals.Modal.
    /// Chuẩn hóa vòng đời Initialize / WillPushEnter / DidPopExit và tự dọn vé PubSub khi đóng.
    /// </summary>
    public abstract class BaseModal : Modal
    {
        [Header("Cấu hình Modal")]
        [SerializeField] private bool closeOnBackdropClick = true;
        [SerializeField] private bool closeOnEscape = true;

        private readonly List<ISubscription> _subscriptions = new();

        public bool CloseOnBackdropClick => closeOnBackdropClick;
        public bool CloseOnEscape => closeOnEscape;
        public bool IsShowing { get; private set; }

        public override async UniTask Initialize(Memory<object> args)
        {
            await base.Initialize(args);
            object data = args.Length > 0 ? args.Span[0] : null;
            OnInitialize(data);
        }

        public override async UniTask WillPushEnter(Memory<object> args)
        {
            await base.WillPushEnter(args);
            OnShow();
        }

        public override void DidPopExit(Memory<object> args)
        {
            OnHide();
            base.DidPopExit(args);
        }

        public override async UniTask Cleanup(Memory<object> args)
        {
            ClearSubscriptions();
            await base.Cleanup(args);
        }

        /// <summary>
        /// Gọi 1 lần mỗi khi Modal được mở và nhận dữ liệu truyền vào (nếu có).
        /// </summary>
        public virtual void OnInitialize(object data)
        {
        }

        /// <summary>
        /// Gọi trước khi Modal chạy hiệu ứng mở lên màn hình.
        /// </summary>
        public virtual void OnShow()
        {
            IsShowing = true;
        }

        /// <summary>
        /// Gọi sau khi Modal đóng xong. Tự động hủy toàn bộ vé PubSub đã đăng ký qua TrackSubscription.
        /// </summary>
        public virtual void OnHide()
        {
            IsShowing = false;
            ClearSubscriptions();
        }

        /// <summary>
        /// Đăng ký và giữ lại vé PubSub để tự động hủy an toàn khi Modal đóng lại.
        /// </summary>
        protected void TrackSubscription(ISubscription subscription)
        {
            if (subscription != null)
            {
                _subscriptions.Add(subscription);
            }
        }

        /// <summary>
        /// Đóng chính Modal này thông qua UIScope PubSub (nên gắn vào nút Close [X]).
        /// </summary>
        protected void CloseSelf(bool playAnimation = true)
        {
            if (UIManager.HasInstance)
            {
                WorldMessenger.Publisher.Scope<UIScope>().Publish(new HideModalMessage(playAnimation));
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        protected override void OnDestroy()
        {
            ClearSubscriptions();
            base.OnDestroy();
        }

        private void ClearSubscriptions()
        {
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                _subscriptions[i]?.Dispose();
            }
            _subscriptions.Clear();
        }
    }
}
