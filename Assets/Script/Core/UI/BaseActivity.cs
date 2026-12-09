using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using ZBase.Foundation.PubSub;
using ZBase.UnityScreenNavigator.Core.Activities;

namespace AOG.Core.UI
{
    /// <summary>
    /// Lớp nền cho các lớp phủ nổi (Tutorial, Toast, Loading...) kế thừa ZBase.UnityScreenNavigator.Core.Activities.Activity.
    /// </summary>
    public abstract class BaseActivity : Activity
    {
        private readonly List<ISubscription> _subscriptions = new();

        public bool IsShowing { get; private set; }

        public override async UniTask Initialize(Memory<object> args)
        {
            await base.Initialize(args);
            object data = args.Length > 0 ? args.Span[0] : null;
            OnInitialize(data);
        }

        public override async UniTask WillEnter(Memory<object> args)
        {
            await base.WillEnter(args);
            OnShow();
        }

        public override void DidExit(Memory<object> args)
        {
            OnHide();
            base.DidExit(args);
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
