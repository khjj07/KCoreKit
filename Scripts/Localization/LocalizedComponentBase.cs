using UnityEngine;

namespace KCoreKit
{
    public abstract class LocalizedComponentBase :  MonoBehaviour
    {  
        public virtual void Awake()
        {
            LocalizationManager.onChange += OnChange;
        }

        // onChange 는 언어가 바뀔 때만 오므로, 언어가 정해진 뒤에 생성/활성화된 오브젝트는
        // 여기서 한 번 갱신한다. (데이터 테이블 로드 전이면 로드 직후에 호출된다.)
        public virtual void Start()
        {
            DataTableManager.AddOnLoadAction(RefreshIfAlive);
        }

        private void RefreshIfAlive()
        {
            // 로드를 기다리는 사이에 파괴됐을 수 있다.
            if (!this) return;
            OnChange();
        }

        public void OnDestroy()
        {
            LocalizationManager.onChange -= OnChange;
        }

        public abstract void OnChange();
    }
}