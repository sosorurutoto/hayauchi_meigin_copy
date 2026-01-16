// File: GameManager.cs
// Namespace: Hayauchi
//
// 役割：ゲーム本体の状態（タイトル中／プレイヤー選択中／対戦中／途中結果表示中／ヘルプ など）を
//       一元管理する“上位のステートマシン”。
// 実際の画面切り替えは ScreenRouter、1ラウンド進行は RoundController に委譲する。
// ボタンは GameManager 経由で ScreenRouter の公開メソッドを叩く想定（既存の配線のままでも動作はする）。
//
// ヒエラルキー想定：
//
//   GameManager (このスクリプト)
//   ├─ ScreenRouter
//   ├─ RoundController
//   ├─ PanelController
//   ├─ PlayerHUD
//   ├─ CpuAgent
//   └─ （AudioManager, EffectDirector, AdController など今後追加）
//
// ※ ひとまず 1 シーン運用前提。DontDestroyOnLoad はお好みで。

using UnityEngine;

namespace Hayauchi
{
    /// <summary>
    /// ゲーム全体の大まかな状態。
    /// </summary>
    public enum GamePhase
    {
        Boot,           // 起動直後
        Title,          // スタート画面（難易度選択）
        PlayerSelect,   // P2: 人/CPU・CPUレベル選択
        InMatch,        // 対戦中（ラウンド進行中）
        Outcome,        // 途中結果/最終結果表示中
        Help,           // ヘルプ画面表示中
        Paused          // 一時停止（将来用）
    }

    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Core References")]
        [SerializeField] private ScreenRouter screenRouter;
        [SerializeField] private RoundController roundController;

        [Header("Config")]
        [Tooltip("シーン開始時に自動でタイトル状態に遷移するか")]
        [SerializeField] private bool autoStartAtTitle = true;

        [Header("Debug (runtime)")]
        [SerializeField] private GamePhase currentPhase = GamePhase.Boot;
        [SerializeField] private int currentMatchIndex = 0;
        [SerializeField] private int currentRoundIndex = 0;
        [SerializeField] private RoundResult lastRoundResult;

        public GamePhase CurrentPhase => currentPhase;
        public int CurrentMatchIndex => currentMatchIndex;
        public int CurrentRoundIndex => currentRoundIndex;
        public RoundResult LastRoundResult => lastRoundResult;

        //==================== Unity Lifecycle ====================

        private void Awake()
        {
            // シングルトン化（1シーン運用なら DontDestroyOnLoad は好みで）
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            // DontDestroyOnLoad(gameObject); // 必要なら有効化

            // 参照が未設定ならシーン内から自動取得
            if (!screenRouter)
                screenRouter = FindObjectOfType<ScreenRouter>(includeInactive: true);
            if (!roundController)
                roundController = FindObjectOfType<RoundController>(includeInactive: true);

            // ラウンド終了イベント購読
            if (roundController != null)
                roundController.OnRoundFinished += HandleRoundFinished;
        }

        private void Start()
        {
            if (autoStartAtTitle)
            {
                GoToTitle();
            }
        }

        private void OnDestroy()
        {
            if (roundController != null)
                roundController.OnRoundFinished -= HandleRoundFinished;

            if (Instance == this)
                Instance = null;
        }

        //==================== 内部状態遷移（フェーズ管理） ====================

        private void GoToTitle()
        {
            currentPhase = GamePhase.Title;

            // ScreenRouter に「タイトルへ戻る」ボタンを押したのと同じ処理をさせる。
            // （内部では Start パネルに戻るだけなので、どのタイミングで呼んでも安全）
            if (screenRouter != null)
            {
                screenRouter.OnClickOutcomeBackToTitle();
            }

            // マッチ/ラウンドカウンタもリセット
            currentMatchIndex = 0;
            currentRoundIndex = 0;
            lastRoundResult = default;
        }

        private void BeginNewMatch()
        {
            currentPhase = GamePhase.InMatch;
            currentMatchIndex++;
            currentRoundIndex = 0;
            lastRoundResult = default;
        }

        private void EnterPlayerSelect()
        {
            currentPhase = GamePhase.PlayerSelect;
        }

        private void EnterOutcome()
        {
            currentPhase = GamePhase.Outcome;
        }

        private void EnterHelp()
        {
            currentPhase = GamePhase.Help;
        }

        //==================== RoundController からの通知 ====================

        /// <summary>
        /// 1ラウンド終了時に RoundController から呼ばれる。
        /// ScreenRouter 側でも同じイベントを使ってライフ減算・試合終了判定を行っている。
        /// GameManager では「ラウンド数のカウント」と「フェーズ更新」だけを行う。
        /// </summary>
        private void HandleRoundFinished(RoundResult result)
        {
            lastRoundResult = result;
            currentRoundIndex++;
            EnterOutcome();
        }

        //==================== UI から呼ぶ公開メソッド ====================
        //
        // 既存の ScreenRouter のボタンクリックメソッドをそのまま呼び出すラッパー。
        // 今後、広告表示・BGM切り替え・セーブ/ロードなどを挟みたくなったとき、
        // GameManager 内で追加すればよく、他のスクリプトを触らずに済む。

        //----- Start パネル（タイトル画面） -----

        public void OnClickStartEasy()
        {
            // 難易度＝Easy でマッチを始める前提
            EnterPlayerSelect();
            if (screenRouter != null)
                screenRouter.OnClickStartEasy();

            // PlayerSelect 画面に遷移したのみ（まだマッチ開始前）
        }

        public void OnClickStartNormal()
        {
            EnterPlayerSelect();
            if (screenRouter != null)
                screenRouter.OnClickStartNormal();
        }

        public void OnClickStartHard()
        {
            EnterPlayerSelect();
            if (screenRouter != null)
                screenRouter.OnClickStartHard();
        }

        public void OnClickStartHelp()
        {
            EnterHelp();
            if (screenRouter != null)
                screenRouter.OnClickStartHelp();
        }

        //----- PlayerSelect パネル -----

        public void OnClickSelectP2Human()
        {
            if (screenRouter != null)
                screenRouter.OnClickSelectP2Human();
        }

        public void OnClickSelectP2CpuAmateur()
        {
            if (screenRouter != null)
                screenRouter.OnClickSelectP2CpuAmateur();
        }

        public void OnClickSelectP2CpuPro()
        {
            if (screenRouter != null)
                screenRouter.OnClickSelectP2CpuPro();
        }

        public void OnClickSelectP2CpuLegend()
        {
            if (screenRouter != null)
                screenRouter.OnClickSelectP2CpuLegend();
        }

        public void OnClickPlayerSelectBackToStart()
        {
            // タイトルへ戻る
            GoToTitle();
            if (screenRouter != null)
                screenRouter.OnClickPlayerSelectBackToStart();
        }

        /// <summary>
        /// 「決定」ボタン用：P2種別・CPUレベルが確定したタイミングでマッチ開始。
        /// </summary>
        public void OnClickPlayerSelectConfirm()
        {
            BeginNewMatch();
            if (screenRouter != null)
                screenRouter.OnClickPlayerSelectConfirm();
        }

        //----- Help パネル -----

        public void OnClickHelpBack()
        {
            // ヘルプ画面からタイトルへ戻る
            GoToTitle();
            if (screenRouter != null)
                screenRouter.OnClickHelpBack();
        }

        //----- 途中結果/結果 パネル -----

        /// <summary>
        /// 「次へ」ボタン用。
        /// ScreenRouter 側で matchOver 判定を持っているため、
        /// GameManager ではフェーズだけをざっくり更新する。
        /// </summary>
        public void OnClickOutcomeNext()
        {
            if (screenRouter != null)
                screenRouter.OnClickOutcomeNext();

            // ScreenRouter が試合継続なら次ラウンド開始、試合終了ならタイトルへ戻す。
            // ここでは「多くの場合 InMatch に戻る」前提でざっくり更新しておく。
            // （実際にタイトルへ戻った場合でも動作に支障はない）
            currentPhase = GamePhase.InMatch;
        }

        /// <summary>
        /// 「タイトルへ」ボタン用：いつでもタイトルへ戻る。
        /// </summary>
        public void OnClickOutcomeBackToTitle()
        {
            GoToTitle();
            if (screenRouter != null)
                screenRouter.OnClickOutcomeBackToTitle();
        }

        //==================== 将来用：一時停止など ====================

        public void Pause()
        {
            if (currentPhase == GamePhase.Paused) return;
            currentPhase = GamePhase.Paused;
            Time.timeScale = 0f;
            // 必要なら ScreenRouter に「ポーズメニュー」を出させる実装を追加
        }

        public void Resume()
        {
            if (currentPhase != GamePhase.Paused) return;
            Time.timeScale = 1f;
            // 再開時は直前が InMatch / Outcome のどちらか など、細かく管理したくなったら拡張
            currentPhase = GamePhase.InMatch;
        }
    }
}
