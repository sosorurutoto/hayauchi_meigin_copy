using UnityEngine;
using UnityEngine.UI;

namespace Hayauchi
{
    public sealed class PlayerSelectCpuUi : MonoBehaviour
    {
        [Header("CPU Level UI Root")]
        [SerializeField] private GameObject cpuLevelRoot; // レベル3ボタンをまとめた親（枠）

        [Header("Mode Buttons")]
        [SerializeField] private Button cpuButton; // CPUを選ぶボタン
        [SerializeField] private Button p2Button;  // 対人(P2)を選ぶボタン

        [Header("CPU Level Buttons (3 buttons)")]
        [SerializeField] private Button[] cpuLevelButtons; // Easy/Normal/Hardなど3つ

        [Header("Initial State")]
        [SerializeField] private bool defaultCpuMode = false; // 最初からCPUを選ぶならtrue

        private void Awake()
        {
            // 初期状態
            SetCpuMode(defaultCpuMode);

            if (cpuButton) cpuButton.onClick.AddListener(OnCpuSelected);
            if (p2Button)  p2Button.onClick.AddListener(OnP2Selected);
        }

        private void OnDestroy()
        {
            if (cpuButton) cpuButton.onClick.RemoveListener(OnCpuSelected);
            if (p2Button)  p2Button.onClick.RemoveListener(OnP2Selected);
        }

        private void OnCpuSelected()
        {
            AudioManager.PlayClickSfx();
            SetCpuMode(true);
        }

        private void OnP2Selected()
        {
            AudioManager.PlayClickSfx();
            SetCpuMode(false);
        }

        private void SetCpuMode(bool isCpu)
        {
            // 枠ごと表示/非表示
            if (cpuLevelRoot) cpuLevelRoot.SetActive(isCpu);

            // 念のため：枠が消えてる時はレベルボタンも押せないようにする
            if (cpuLevelButtons != null)
            {
                for (int i = 0; i < cpuLevelButtons.Length; i++)
                {
                    if (!cpuLevelButtons[i]) continue;
                    cpuLevelButtons[i].interactable = isCpu;
                }
            }
        }
    }
}
