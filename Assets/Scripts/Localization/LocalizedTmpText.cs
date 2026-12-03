using TMPro;
using UnityEngine;

namespace MmorpgClient.Localization
{
    /// <summary>
    /// 静态 <see cref="TMP_Text"/> 多语言绑定组件：挂在静态标签或按钮文本上，
    /// 在 <see cref="OnEnable"/> 自动订阅 <see cref="UiText.LanguageChanged"/> 并立即刷新，
    /// 在 <see cref="OnDisable"/> 对称解绑，杜绝对象销毁后的悬挂回调泄漏。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalizedTmpText : MonoBehaviour
    {
        [SerializeField] private TMP_Text targetText;
        [SerializeField] private uint textId;

        public uint TextId => textId;

        public void Bind(TMP_Text target, uint id)
        {
            targetText = target;
            textId = id;
            Refresh();
        }

        public void SetTextId(uint id)
        {
            textId = id;
            Refresh();
        }

        public void Refresh()
        {
            if (targetText == null)
            {
                targetText = GetComponent<TMP_Text>();
            }
            if (targetText != null && textId != UiTextIds.None)
            {
                targetText.text = UiText.Get(textId);
            }
        }

        private void OnEnable()
        {
            UiText.LanguageChanged += HandleLanguageChanged;
            Refresh();
        }

        private void OnDisable()
        {
            UiText.LanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _)
        {
            if (this == null || !isActiveAndEnabled) return;
            Refresh();
        }
    }
}
