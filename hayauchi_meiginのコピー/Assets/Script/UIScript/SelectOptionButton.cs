using UnityEngine;
using UnityEngine.UI;

namespace Hayauchi
{
    public sealed class SelectOptionButton : MonoBehaviour
    {
        [SerializeField] private Image targetImage;
        [SerializeField] private Color normalColor = Color.white;
        [SerializeField] private Color selectedColor = new Color(0.3f, 0.3f, 0.3f, 1f);

        [SerializeField] private bool resetOnEnable = true;

        private bool isSelected = false;
        private SelectOptionGroup group;

        private void Awake()
        {
            if (!targetImage)
                targetImage = GetComponent<Image>();

            group = GetComponentInParent<SelectOptionGroup>();
        }
        private void OnEnable()
        {
            if (resetOnEnable)
                SetSelected(false); // ★ここが重要（毎回戻す）
            else
                ApplyColor();
        }


        public void OnClick()
        {
            AudioManager.PlayClickSfx();
            if (group)
                group.Select(this);
            else
                SetSelected(true);
        }

        public void SetSelected(bool value)
        {
            isSelected = value;
            if (targetImage)
                targetImage.color = isSelected ? selectedColor : normalColor;
        }
         private void ApplyColor()
        {
            if (targetImage)
                targetImage.color = isSelected ? selectedColor : normalColor;
        }


        public bool IsSelected() => isSelected;
    }
}
