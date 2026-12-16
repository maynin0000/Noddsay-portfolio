using UnityEngine;
using System.Threading;

namespace Noddsay.UI.Flow
{
    /// <summary>
    /// 화면 프리팹 하나의 공통 부모. UIFlowController가 Bind → Enter/Exit 순서로 불러요.
    /// 화면끼리는 서로 직접 부르지 않고 Flow.Go(...)로만 이동해요.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public abstract class FlowScreen : MonoBehaviour
    {
        public abstract FlowScreenId Id { get; }
        protected UIFlowController Flow { get; private set; }
        public CanvasGroup Group { get; private set; }
        private CancellationTokenSource lifetime;
        protected CancellationToken ScreenToken => lifetime?.Token ?? new CancellationToken(true);
        protected bool IsCurrent(CancellationToken token) => this && !token.IsCancellationRequested && gameObject.activeInHierarchy;

        internal void Enter() { lifetime?.Dispose(); lifetime = new CancellationTokenSource(); OnEnter(); }
        internal void Exit() { lifetime?.Cancel(); OnExit(); }
        protected virtual void OnDestroy() { lifetime?.Cancel(); lifetime?.Dispose(); lifetime=null; }

        public void Bind(UIFlowController flow)
        {
            Flow = flow;
            Group = GetComponent<CanvasGroup>();
            OnBind();
        }

        /// <summary>한 번만 호출. 버튼 리스너를 여기서 연결해요.</summary>
        protected virtual void OnBind() { }
        /// <summary>화면이 보일 때마다 호출. 상태를 초기화해요.</summary>
        public virtual void OnEnter() { }
        /// <summary>다른 화면으로 넘어가기 직전에 호출.</summary>
        public virtual void OnExit() { }
    }
}
