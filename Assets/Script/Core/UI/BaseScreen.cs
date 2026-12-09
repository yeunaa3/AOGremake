using System;
using System.Collections.Generic;
using AOG.Core.PubSub;
using Cysharp.Threading.Tasks;
using ZBase.Foundation.PubSub;
using ZBase.UnityScreenNavigator.Core.Screens;

namespace AOG.Core.UI
{
    /// <summary>
    /// Lớp nền cho mọi màn hình chính (Screen) kế thừa ZBase.UnityScreenNavigator.Core.Screens.Screen.
    /// Hỗ trợ Stack Push/Pop và tự động dọn vé PubSub khi thoát.
    /// </summary>
    public abstract class BaseScreen : Screen
    {
        private readonly List<ISubscription> _subscriptions = new();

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

        public override async UniTask WillPopEnter(Memory<object> args)
        {
            await base.WillPopEnter(args);
            OnShow();
        }

        public override void DidPushExit(Memory<object> args)
        {
            OnHide();
            base.DidPushExit(args);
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

        public virtual void OnInitialize(object data) { }
        public virtual void OnShow() => IsShowing = true;

        public virtual void OnHide()
        {
            IsShowing = false;
            ClearSubscriptions();
        }

        protected void TrackSubscription(ISubscription subscription)
        {
            if (subscription != null)
            {
                _subscriptions.Add(subscription);
            }
        }

        protected void CloseSelf(bool playAnimation = true)
        {
            if (UIManager.HasInstance)
            {
                WorldMessenger.Publisher.Scope<UIScope>().Publish(new HideScreenMessage(playAnimation));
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
