using UnityEngine;
using UnityEngine.UI;

namespace Hayauchi
{
    public sealed class PlayerSelectGate : MonoBehaviour
    {
        [Header("Start Button")]
        [SerializeField] private Button startButton;          // 「次へ」「開始」ボタン
        [SerializeField] private CanvasGroup startButtonCg;   // 半透明制御用（推奨）

        [Header("Visual Settings")]
        [SerializeField, Range(0f, 1f)]
        private float disabledAlpha = 0.4f; // 押せないときの透明度
        [SerializeField, Range(0f, 1f)]
        private float enabledAlpha = 1.0f;  // 押せるときの透明度

        private bool selectedP2Human = false;
        private bool selectedCpu = false;
        private int cpuLevelIndex = -1; // 0/1/2。未選択は -1

        private void Awake()
        {
            if (!startButton)
                Debug.LogError("[PlayerSelectGate] Start Button が設定されていません");

            // CanvasGroupが未指定なら自動取得（安全）
            if (!startButtonCg && startButton)
                startButtonCg = startButton.GetComponent<CanvasGroup>();

            Refresh();
        }

        // ===== ボタン選択通知 =====

        // 対人ボタン
        public void OnSelectP2Human()
        {
            selectedP2Human = true;
            selectedCpu = false;
            cpuLevelIndex = -1; // CPUレベル不要
            Refresh();
        }

        // CPUボタン
        public void OnSelectCpu()
        {
            selectedCpu = true;
            selectedP2Human = false;
            cpuLevelIndex = -1; // レベル未選択状態
            Refresh();
        }

        // CPUレベル（0/1/2）
        public void OnSelectCpuLevel(int index)
        {
            cpuLevelIndex = index;
            Refresh();
        }

        // ===== 表示＆入力の更新 =====

        private void Refresh()
        {
            bool canStart =
                selectedP2Human ||
                (selectedCpu && cpuLevelIndex >= 0);

            // 入力制御
            if (startButton)
                startButton.interactable = canStart;

            // 見た目制御（半透明）
            if (startButtonCg)
            {
                startButtonCg.alpha = canStart ? enabledAlpha : disabledAlpha;
            }
        }
    }
}
