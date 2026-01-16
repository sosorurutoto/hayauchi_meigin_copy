using UnityEngine;

namespace Hayauchi
{
    public sealed class SelectOptionGroup : MonoBehaviour
    {
        private SelectOptionButton[] buttons;

        private void Awake()
        {
            buttons = GetComponentsInChildren<SelectOptionButton>(true);
        }

        public void Select(SelectOptionButton selected)
        {
            foreach (var b in buttons)
            {
                if (!b) continue;
                b.SetSelected(b == selected);
            }
        }
    }
}
