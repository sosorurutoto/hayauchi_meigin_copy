using UnityEngine;
using UnityEngine.UI;

namespace Hayauchi
{
    public sealed class KeyboardShortcut : MonoBehaviour
    {
        [Header("Target Button")]
        [SerializeField] private Button targetButton;

        [Header("Key Setting")]
        [SerializeField] private KeyCode key = KeyCode.Return; // Enter がデフォルト

        private void Update()
        {
            if (!targetButton) return;
            if (!targetButton.interactable) return;

            if (Input.GetKeyDown(key))
            {
                // UIボタンを「押した」のと同じ挙動
                targetButton.onClick.Invoke();
            }
        }
    }
}
