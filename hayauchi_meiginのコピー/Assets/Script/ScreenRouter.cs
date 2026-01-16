// File: ScreenRouter.cs
// Namespace: Hayauchi
//
// 役割：ゲーム全体の画面遷移と試合フローを管理する。
// フロー：
//  Start(難易度選択)
//    → PlayerSelect(P2が人かCPUか・CPUならレベル選択)
//    → Game(ラウンド開始)
//    → Outcome(途中結果/最終結果)
//    → 「次へ」で次ラウンド or 試合終了でタイトルへ
//
// 画面の見た目の切り替えは PanelController に任せ、
// ラウンド進行は RoundController、ライフ表示は PlayerHUD に任せる。

using UnityEngine;
using UnityEngine.UI;

namespace Hayauchi
{
    public enum ScreenState
    {
        Start,
        PlayerSelect,
        Game,
        Outcome,  // 途中結果/最終結果表示中
        Help
    }

    public sealed class ScreenRouter : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private PanelController panelController;   // 各Panelの表示切替
        [SerializeField] private RoundController roundController;   // ラウンド進行
        [SerializeField] private PlayerHUD playerHUD;               // ハート表示
        [SerializeField] private PromptRepository promptRepository; // お題データ
        [SerializeField] private CpuAgent cpuAgent;                 // P2がCPUのときのエージェント

        [Header("Match Settings")]
        [Tooltip("P1/P2 の初期ライフ（ハート数と揃えておく）")]
        [SerializeField] private int initialLives = 3;

        [Header("難易度ボタン")]
        [SerializeField] private Button buttonAmateur;
        [SerializeField] private Button buttonPro;
        [SerializeField] private Button buttonLegend;

        [Header("Debug (runtime)")]
        [SerializeField] private ScreenState currentState = ScreenState.Start;
        [SerializeField] private Difficulty currentDifficulty = Difficulty.Normal;
        [SerializeField] private bool isP2CpuSelected = true;
        [SerializeField] private CpuLevel selectedCpuLevel = CpuLevel.Amateur;
        [SerializeField] private int p1Lives;
        [SerializeField] private int p2Lives;
        [SerializeField] private bool matchOver = false;



        private void Awake()
        {
            if (roundController != null)
            {
                // 1ラウンド終了時に通知を受け取る
                roundController.OnRoundFinished += HandleRoundFinished;
            }
        }

        private void Start()
        {
            // 起動時はスタート画面へ
            GoToStartScreen();
        }

        private void OnDestroy()
        {
            if (roundController != null)
            {
                roundController.OnRoundFinished -= HandleRoundFinished;
            }
        }

        // ================== 画面遷移 ==================

        private void GoToStartScreen()
        {
            currentState = ScreenState.Start;
            matchOver = false;
            panelController?.ShowStart();
        }

        private void GoToPlayerSelect()
        {
            currentState = ScreenState.PlayerSelect;
            panelController?.ShowPlayerSelect();
            buttonAmateur.gameObject.SetActive(false);
            buttonPro.gameObject.SetActive(false);
            buttonLegend.gameObject.SetActive(false);
        }

        private void GoToGameScreen()
        {
            currentState = ScreenState.Game;
            panelController?.ShowGame();
        }

        private void GoToHelp()
        {
            currentState = ScreenState.Help;
            panelController?.ShowHelp();
        }

        private void GoToOutcomeScreen()
        {
            currentState = ScreenState.Outcome;
            // 実際の表示自体は RoundController → PanelController.ShowInterim が行う。
        }

        // ================== 試合開始・ラウンド管理 ==================

        /// <summary>新しい試合を開始（ライフを初期値に戻して第1ラウンドへ）。</summary>
        private void StartNewMatch(Difficulty diff)
        {
            currentDifficulty = diff;
            matchOver = false;

            ResetLivesAndHUD();
            ApplyPlayerSettingsToControllers();
            StartNextRound();
        }

        /// <summary>内部ライフと PlayerHUD のハートを初期化。</summary>
        private void ResetLivesAndHUD()
        {
            p1Lives = Mathf.Max(1, initialLives);
            p2Lives = Mathf.Max(1, initialLives);

            if (playerHUD != null)
            {
                playerHUD.SetLives(PlayerId.P1, p1Lives);
                playerHUD.SetLives(PlayerId.P2, p2Lives);
            }
        }

        /// <summary>P2が人かCPUか、CPUレベルなどを RoundController/CpuAgent に反映。</summary>
        private void ApplyPlayerSettingsToControllers()
        {
            if (roundController != null)
            {
                // ★ RoundController に public void SetP2Cpu(bool value) を追加しておく前提
                roundController.SetP2Cpu(isP2CpuSelected);
            }

            if (cpuAgent != null)
            {
                // ★ CpuAgent に public void SetLevel(CpuLevel lv) を追加しておく前提
                cpuAgent.SetLevel(selectedCpuLevel);
            }
        }

        /// <summary>次のラウンドを開始。</summary>
        private void StartNextRound()
        {
            if (roundController == null)
            {
                Debug.LogWarning("[ScreenRouter] RoundController が設定されていません。");
                return;
            }

            if (promptRepository == null)
            {
                Debug.LogWarning("[ScreenRouter] PromptRepository が設定されていません。");
                return;
            }

            var prompt = promptRepository.GetRandom(currentDifficulty);

            GoToGameScreen();
            roundController.BeginRound(currentDifficulty, prompt);
        }

        // ================== RoundController からの通知 ==================

        /// <summary>
        /// 1ラウンド終了時に RoundController から呼ばれる。
        /// ・Winner が存在する（引き分けでない）場合のみライフを減らす。
        /// ・反則勝ちも Winner がいるので同じ扱い。
        /// ・実際のハート減少演出は RoundController → PlayerHUD で済んでいる前提で、
        ///   ScreenRouter は内部の数値だけ更新する。
        /// </summary>
        private void HandleRoundFinished(RoundResult result)
        {
            if (!result.IsTie && result.Winner.HasValue)
            {
                var loser = (result.Winner.Value == PlayerId.P1) ? PlayerId.P2 : PlayerId.P1;

                if (loser == PlayerId.P1)
                {
                    p1Lives = Mathf.Max(0, p1Lives - 1);
                }
                else
                {
                    p2Lives = Mathf.Max(0, p2Lives - 1);
                }

                if (p1Lives <= 0 || p2Lives <= 0)
                {
                    matchOver = true;
                }
            }

            GoToOutcomeScreen();
        }

        // ================== Start パネル用メソッド ==================
        //
        // ★ Unity のボタンにアサインして使う想定。
        //   ・難易度ボタン：押された時点で難易度を記録し、PlayerSelect画面へ遷移。
        //   ・ヘルプボタン：ヘルプ画面へ遷移。
        // =========================================================

        public void OnClickStartEasy()
        {
            currentDifficulty = Difficulty.Easy;
            GoToPlayerSelect();
        }

        public void OnClickStartNormal()
        {
            currentDifficulty = Difficulty.Normal;
            GoToPlayerSelect();
        }

        public void OnClickStartHard()
        {
            currentDifficulty = Difficulty.Hard;
            GoToPlayerSelect();
        }

        public void OnClickStartHelp()
        {
            GoToHelp();
        }

        // ================== PlayerSelect パネル用メソッド ==================
        //
        // UIイメージ：
        //   ・「P2: 人間」ボタン → OnClickSelectP2Human()
        //   ・「P2: CPU（アマ）」ボタン → OnClickSelectP2CpuAmateur()
        //   ・「P2: CPU（プロ）」ボタン → OnClickSelectP2CpuPro()
        //   ・「P2: CPU（レジェンド）」ボタン → OnClickSelectP2CpuLegend()
        //   ・「決定」ボタン → OnClickPlayerSelectConfirm()
        //   ・「戻る」ボタン → OnClickPlayerSelectBackToStart()
        // ==============================================================

        public void OnClickSelectP2Human()
        {
            isP2CpuSelected = false;
        }
        public void OnClickSelectCPU()
        {
            buttonAmateur.gameObject.SetActive(true);
            buttonPro.gameObject.SetActive(true);
            buttonLegend.gameObject.SetActive(true);
        }

        public void OnClickSelectP2CpuAmateur()
        {
            isP2CpuSelected = true;
            selectedCpuLevel = CpuLevel.Amateur;
        }

        public void OnClickSelectP2CpuPro()
        {
            isP2CpuSelected = true;
            selectedCpuLevel = CpuLevel.Pro;
        }

        public void OnClickSelectP2CpuLegend()
        {
            isP2CpuSelected = true;
            selectedCpuLevel = CpuLevel.Legend;
        }

        public void OnClickPlayerSelectBackToStart()
        {
            GoToStartScreen();
        }

        public void OnClickPlayerSelectConfirm()
        {
            // 「難易度 + P2タイプ + CPUレベル」が確定したので試合開始
            StartNewMatch(currentDifficulty);
        }

        // ================== ヘルプ パネル用メソッド ==================

        public void OnClickHelpBack()
        {
            // シンプルにスタート画面に戻る想定
            GoToStartScreen();
        }

        // ================== 途中結果/結果 パネル用メソッド ==================
        //
        // 途中結果/最終結果パネルには少なくとも：
        //   ・「次へ」ボタン → OnClickOutcomeNext()
        //   ・「タイトルへ」ボタン → OnClickOutcomeBackToTitle()
        // を置いておくと運用しやすい。
        // ===========================================================

        /// <summary>
        /// 「次へ」ボタン用。
        /// matchOver=false → 次ラウンド開始
        /// matchOver=true  → 試合終了としてタイトルに戻る（必要なら Result専用画面を噛ませてもOK）。
        /// </summary>
        public void OnClickOutcomeNext()
        {
            if (!matchOver)
            {
                StartNextRound();
            }
            else
            {
                // 最終ラウンド後の「次へ」はタイトルに戻すシンプル仕様
                GoToStartScreen();
            }
        }

        /// <summary>
        /// 「タイトルへ」ボタン用。途中でも即タイトルに戻りたいとき。
        /// </summary>
        public void OnClickOutcomeBackToTitle()
        {
            GoToStartScreen();
        }
    }
}
