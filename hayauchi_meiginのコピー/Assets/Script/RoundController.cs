// File: RoundController.cs
// Namespace: Hayauchi

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;


namespace Hayauchi
{
    public enum PlayerId { P1, P2 }

    [Serializable]
    public struct RoundResult
    {
        public PlayerId? Winner;
        public bool IsTie;
        public bool IsFoul;
        public (int p1, int p2) ValidHitCounts;

        public int RequiredCount;

        public int CorrectCount;

        public static RoundResult Tie(int p1, int p2) =>
            new RoundResult { Winner = null, IsTie = true, IsFoul = false, ValidHitCounts = (p1, p2) };

        public static RoundResult Foul(PlayerId fouler, int p1, int p2) =>
            new RoundResult
            {
                Winner = fouler == PlayerId.P1 ? PlayerId.P2 : PlayerId.P1,
                IsTie = false,
                IsFoul = true,
                ValidHitCounts = (p1, p2),
                CorrectCount = 0
            };

        public static RoundResult Win(PlayerId winner, int p1, int p2) =>
            new RoundResult { Winner = winner, IsTie = false, IsFoul = false, ValidHitCounts = (p1, p2) };
    }

    public enum RoundState
    {
        Idle, PromptShow, Ready, Aim, Reveal, FireWindow, Resolve, Interim
    }

    public interface ITimeProvider { float time { get; } }
    public sealed class UnityTimeProvider : ITimeProvider { public float time => Time.time; }

    public interface IJudge
    {
        void BeginRound(PromptSet prompt);
        void RegisterPress(PlayerId pid, float pressedAt, bool isRevealedPhase);
        RoundResult Resolve(float revealAt, float windowStart, float windowEnd);
        void Clear();
        int CorrectCount { get; }
    }

    public interface IPanelController
    {
        void SetPromptText(string text);
        void SetPromptIcon(Sprite sprite);     // 単一
        void SetPromptIcons(Sprite[] sprites); // 複数
        void ShowFoulOverlay();
        void HideFoulOverlay();
        void OnRoundStartUI();
        void OnReveal();
        void OnFireWindowOpen();
        void OnFireWindowClose();
        void ShowInterim(RoundResult result);
        void ShowPromptTitle(bool visible);
        void ShowPromptBody(bool visible);
        void ShowSingleIconFrame(bool visible);
        void ShowMultipleIcons(bool visible);
        void ResetRoundUIVisibility();
    }

    public interface IPlayerHUD
    {
        void DecrementHeart(PlayerId loser, int amount = 1);
    }

    public interface ICpuAgent
    {
        // ★CpuAgent.cs と一致：計画方式
        void PlanRound(float plannedRevealTime,
                       float plannedWindowStartTime,
                       float plannedWindowDuration,
                       Action<PlayerId, float> onPressCallback);

        // 後方互換（今回のRCでは未使用だが残してOK）
        void BeginRoundWindow(float startTime, float duration, Action<PlayerId, float> onPressCallback);

        void Cancel();
    }

    [Serializable]
    public class PromptSet
    {
        public string PromptText;

        // 既存互換：単一/複数表示用
        public Sprite PromptIcon;      // 単一表示用
        public Sprite[] PromptIcons;   // 複数表示用（null/空なら単一でフォールバック）

        // ★ 新規：正解アイコンとダミーアイコンのプール
        // PromptRepository からセットされる想定
        public Sprite[] CorrectSprites;    // 正解として判定したいアイコン群
        public Sprite[] DistractorSprites; // ダミー（間違い）として混ぜたいアイコン群

         public int RequiredCount = 1;
    }

    public enum Difficulty { Easy, Normal, Hard }

    public class RoundController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour judgeRef;
        [SerializeField] private MonoBehaviour panelControllerRef;
        [SerializeField] private MonoBehaviour playerHUDRef;
        [SerializeField] private MonoBehaviour cpuAgentRef;
        [SerializeField] private bool isP2Cpu = false;

        private IJudge Judge => (IJudge)judgeRef;
        private IPanelController Panel => (IPanelController)panelControllerRef;
        private IPlayerHUD HUD => (IPlayerHUD)playerHUDRef;
        private ICpuAgent Cpu => (ICpuAgent)cpuAgentRef;

        [Header("Timing (sec)")]
        [Min(0f)] public float PromptShowDelay = 0.6f;
        [Min(0f)] public float AimDelayMin = 0.8f;
        [Min(0f)] public float AimDelayMax = 1.4f;
        [Min(0f)] public float RevealDelayMin = 0.5f;
        [Min(0f)] public float RevealDelayMax = 1.0f;
        [Min(0.05f)] public float FireWindowSeconds = 2.0f;

        [Header("Icon Mode by Difficulty")]
        [Tooltip("Easyで単一表示にする確率（通常0）")]
        [Range(0f, 1f)] public float easySingleIconChance = 0f;
        [Tooltip("Normalで単一表示にする確率（0～1）。0なら常に複数。")]
        [Range(0f, 1f)] public float normalSingleIconChance = 0f;
        [Tooltip("Hardで単一表示にする確率（0～1）。1なら常に単一。")]
        [Range(0f, 1f)] public float hardSingleIconChance = 0.05f;

        [Header("Icon Mix (Correct vs Dummy)")]
        [Min(1)]
        [Tooltip("表示するアイコン総数（正解＋ダミー）。足りなければ可能な範囲で埋める。")]
        public int totalIconsToShow = 5;

        [Min(0)]
        [Tooltip("表示アイコンのうち正解として最低何枚含めるか。")]
        public int minCorrectIcons = 1;

        [Min(0)]
        [Tooltip("表示アイコンのうち正解として最大何枚含めるか。")]
        public int maxCorrectIcons = 3;

        [Header("Debug (runtime)")]
        [SerializeField] private RoundState state = RoundState.Idle;
        [SerializeField] private bool revealed = false;
        [SerializeField] private float tRoundStart;
        [SerializeField] private float tReveal;
        [SerializeField] private float tWindowStart;
        [SerializeField] private float tWindowEnd;

        private int _shownCorrectCount = 0;
        private static readonly HashSet<Sprite> s_correctSet = new HashSet<Sprite>();


        private int p1Count, p2Count;

        public ITimeProvider TimeProvider { get; set; } = new UnityTimeProvider();

        public event Action<RoundResult> OnRoundFinished;

        private Coroutine flow;

        // ランダム抽選用の一時バッファ
        private static readonly List<Sprite> s_spriteBuffer = new List<Sprite>(16);
        private static int[] s_indexBuffer;
        // RoundController.cs のクラス内に追加

        [Header("Keyboard Input (Web/PC)")]
        [SerializeField] private bool useKeyboard = true;
        [SerializeField] private KeyCode p1Key = KeyCode.A;
        [SerializeField] private KeyCode p2Key = KeyCode.L;


        private void Update()
        {
            if (!useKeyboard) return;

            // Idle/Resolve/Interim中は押しても無意味なので、早期returnしてOK（任意）
            if (state == RoundState.Idle || state == RoundState.Resolve || state == RoundState.Interim) return;

            // WebGL/PC：キー押下で発砲
            if (Input.GetKeyDown(p1Key))
                OnPlayerPress(PlayerId.P1, TimeProvider.time);

            if (Input.GetKeyDown(p2Key))
                OnPlayerPress(PlayerId.P2, TimeProvider.time);
        }

        /// <summary>P2 を CPU として扱うかどうかを動的に切り替える。</summary>
        public void SetP2Cpu(bool value)
        {
            isP2Cpu = value;
        }

        // ===== Public API =====
        public void BeginRound(Difficulty diff, PromptSet prompt)
        {
            StopCurrent();
            flow = StartCoroutine(RunRound(diff, prompt));
        }

        public void OnPlayerPress(PlayerId pid, float pressedAt)
        {
            if (state == RoundState.Idle || state == RoundState.Resolve || state == RoundState.Interim) return;
            
            // 開示前は即反則終局
            if (!revealed)
            {
                AudioManager.PlayFoulSfx();
                Judge.RegisterPress(pid, pressedAt, false);
                StopCurrent();
                flow = StartCoroutine(ResolveImmediatelyAsFoul(pid));
                return;
            }
            AudioManager.PlayShotSfx();
            // 開示後：FireWindow内のみ有効カウント
            bool inWindow = (pressedAt >= tWindowStart && pressedAt <= tWindowEnd);
            Judge.RegisterPress(pid, pressedAt, true);
            if (inWindow)
            {
                if (pid == PlayerId.P1) p1Count++;
                else p2Count++;
            }
        }

        // ===== Core Flow =====
        private IEnumerator RunRound(Difficulty difficulty, PromptSet prompt)
        {
            state = RoundState.PromptShow;
            revealed = false;
            p1Count = p2Count = 0;
            Judge.Clear();
            Debug.Log($"[RC] state=PromptShow start t={TimeProvider.time:F2}");


            tRoundStart = TimeProvider.time;
            Panel?.OnRoundStartUI();

            // ★イントロ完了待ち（最大2秒で諦めて進む）
            if (panelControllerRef is PanelController pc)
            {
                float timeout = TimeProvider.time + 2.0f;
                while (!pc.IsGameIntroDone && TimeProvider.time < timeout)
                    yield return null;

                if (!pc.IsGameIntroDone)
                    Debug.LogWarning("[RC] GameIntro wait timed out. Continue flow.");
            }

            // まず「お題」だけ見せる（本文は見せない）
            Panel?.ShowPromptTitle(true);
            Panel?.ShowPromptBody(false);
            Panel?.ShowSingleIconFrame(false);
            Panel?.ShowMultipleIcons(false);

            // お題表示時間
            yield return WaitFor(PromptShowDelay);
            Debug.Log($"[RC] after PromptShowDelay t={TimeProvider.time:F2} -> hide title, show body");


            // お題を消して、本文を出す
            Panel?.ShowPromptTitle(false);
            Panel?.SetPromptText(prompt?.PromptText ?? "");  // ←本文セット（SetPromptTextが本文をONにする）
            Panel?.ShowPromptBody(true);


            // Ready
            state = RoundState.Ready;
            float aimDelay = Random.Range(AimDelayMin, Mathf.Max(AimDelayMin, AimDelayMax));
            yield return WaitFor(aimDelay);

            // Aim
            state = RoundState.Aim;

            // ★ ここで「予定リビール時刻」と「ウィンドウ」を先に確定して CPU に計画させる
            float revealDelay = Random.Range(RevealDelayMin, Mathf.Max(RevealDelayMin, RevealDelayMax));
            float plannedReveal = TimeProvider.time + revealDelay;
            float plannedWindowStart = plannedReveal; // 現仕様：Reveal直後に開く
            float plannedWindowDur = FireWindowSeconds;

            if (isP2Cpu && Cpu != null)
                Cpu.PlanRound(plannedReveal, plannedWindowStart, plannedWindowDur, (pid, t) => OnPlayerPress(pid, t));

            // 実際のリビールまで待機
            yield return WaitFor(revealDelay);

            // Reveal
            state = RoundState.Reveal;
            revealed = true;
            tReveal = TimeProvider.time;
            Debug.Log($"[RC] state=Reveal t={TimeProvider.time:F2}");


            // ★ 正解プール / ダミープールの構築
            // CorrectSprites / DistractorSprites が優先。
            // 未設定なら、従来の PromptIcons / PromptIcon を「正解プール」として扱う。
            Sprite[] correctPool =
                (prompt != null && prompt.CorrectSprites != null && prompt.CorrectSprites.Length > 0)
                    ? prompt.CorrectSprites
                    : ((prompt != null && prompt.PromptIcons != null && prompt.PromptIcons.Length > 0)
                        ? prompt.PromptIcons
                        : (prompt != null && prompt.PromptIcon != null
                            ? new[] { prompt.PromptIcon }
                            : Array.Empty<Sprite>()));

            Sprite[] dummyPool =
                (prompt != null && prompt.DistractorSprites != null && prompt.DistractorSprites.Length > 0)
                    ? prompt.DistractorSprites
                    : Array.Empty<Sprite>();
            
            s_correctSet.Clear();
            if (correctPool != null)
            {
                for (int i = 0; i < correctPool.Length; i++)
                if (correctPool[i] != null) s_correctSet.Add(correctPool[i]);
            }

            _shownCorrectCount = 0;

            bool useSingle = ShouldUseSingleIcon(difficulty);
            Debug.Log($"[RC] useSingle={useSingle} correctPool={correctPool.Length} dummyPool={dummyPool.Length}");
            if (useSingle)
            {
                // 単一表示：
                // - 正解プールからランダム1枚
                // - ない場合はダミープールから1枚
                // - それもなければ従来のフォールバック
                Sprite single = null;

                if (correctPool.Length > 0)
                {
                    single = correctPool[Random.Range(0, correctPool.Length)];
                }
                else if (dummyPool.Length > 0)
                {
                    single = dummyPool[Random.Range(0, dummyPool.Length)];
                }
                else if (prompt != null)
                {
                    single = prompt.PromptIcon;
                    if (single == null && prompt.PromptIcons != null && prompt.PromptIcons.Length > 0)
                        single = prompt.PromptIcons[0];
                }
                Debug.Log($"[RC] single={(single ? single.name : "null")}");

                if (single != null)
                {
                    Panel?.SetPromptIcon(single);
                    Debug.Log($"[RC] SetPromptIcon -> {(single ? single.name : "null")}");
                    Panel?.ShowSingleIconFrame(true);
                    Panel?.ShowMultipleIcons(false);
                    _shownCorrectCount = s_correctSet.Contains(single) ? 1 : 0;
                }
            }
            else
            {
                // 複数表示：
                // 「正解 n 枚 + ダミー m 枚」をランダムに選んでシャッフルして表示
                Sprite[] mixed = BuildMixedIcons(correctPool, dummyPool);
                Debug.Log($"[RC] mixed count={mixed?.Length ?? 0}");
                if (mixed.Length > 0)
                {
                    Panel?.SetPromptIcons(mixed);
                    Panel?.ShowMultipleIcons(true);
                    Panel?.ShowSingleIconFrame(false);
                    int c = 0;
                    for (int i = 0; i < mixed.Length; i++)
                    {
                        var sp = mixed[i];
                        if (sp != null && s_correctSet.Contains(sp)) c++;
                    }
                    _shownCorrectCount = c;
                }
            }
            // ★ここで「撃つべき数」を確定：表示された正解枚数（最低1）
            int requiredNow = Mathf.Max(1, _shownCorrectCount);

            // prompt と Judge に反映
            if (prompt != null) prompt.RequiredCount = requiredNow;

            Judge.BeginRound(prompt);

            Panel?.OnReveal();

            // FireWindow
            state = RoundState.FireWindow;
            tWindowStart = TimeProvider.time;
            tWindowEnd = tWindowStart + FireWindowSeconds;
            Panel?.OnFireWindowOpen();

            // Cpu.BeginRoundWindow(...) はPlanRound方式に置き換え済みのため不要

            while (TimeProvider.time < tWindowEnd)
                yield return null;

            Panel?.OnFireWindowClose();

            // Resolve
            state = RoundState.Resolve;
            var result = Judge.Resolve(tReveal, tWindowStart, tWindowEnd);
            result.ValidHitCounts = (p1Count, p2Count);

            result.RequiredCount = (prompt != null) ? Mathf.Max(1, prompt.RequiredCount) : 1;
            result.CorrectCount  = _shownCorrectCount;

            yield return TransitionToInterim(result);
        }

        private bool ShouldUseSingleIcon(Difficulty diff)
        {
            float chance = 0f;
            switch (diff)
            {
                case Difficulty.Easy:   chance = Mathf.Clamp01(easySingleIconChance); break;
                case Difficulty.Normal: chance = Mathf.Clamp01(normalSingleIconChance); break;
                case Difficulty.Hard:   chance = Mathf.Clamp01(hardSingleIconChance); break;
            }

            float r = Random.value;
            bool useSingle = r < chance;
            Debug.Log($"[RC] diff={diff} singleChance={chance:F2} rand={r:F2} -> useSingle={useSingle}");
            return useSingle;
        }

        // ==== 正解＋ダミー混在表示用ユーティリティ ====

        /// <summary>
        /// 正解プール / ダミープールから、設定に基づいて
        /// 「正解 n 枚 + ダミー m 枚」をランダムに選び、シャッフルして返す。
        /// プールが不足している場合は、可能な範囲で埋める。
        /// </summary>
        private Sprite[] BuildMixedIcons(Sprite[] correctPool, Sprite[] dummyPool)
        {       
            if ((correctPool == null || correctPool.Length == 0) &&
                (dummyPool == null || dummyPool.Length == 0))
                return System.Array.Empty<Sprite>();

            int total = Mathf.Max(1, totalIconsToShow);

            int minCorrect = Mathf.Clamp(minCorrectIcons, 0, total);
            int maxCorrect = Mathf.Clamp(maxCorrectIcons, minCorrect, total);

            int availableCorrect = (correctPool != null) ? correctPool.Length : 0;
            int availableDummy   = (dummyPool != null) ? dummyPool.Length   : 0;

            int nCorrect = (maxCorrect > minCorrect)
                ? Random.Range(minCorrect, maxCorrect + 1)
                : minCorrect;

            int nDummy = Mathf.Min(total - nCorrect, availableDummy);

            s_spriteBuffer.Clear();

            // まず決めた枚数を追加（重複OK）
            if (nCorrect > 0 && availableCorrect > 0)
                PickRandomAllowDuplicate(correctPool, nCorrect, s_spriteBuffer);

            if (nDummy > 0 && availableDummy > 0)
                PickRandomAllowDuplicate(dummyPool, nDummy, s_spriteBuffer);

            // ★ここが重要：足りない分は「重複で」埋める
            while (s_spriteBuffer.Count < total)
            {
                if (availableCorrect > 0)
                {
                    PickRandomAllowDuplicate(correctPool, 1, s_spriteBuffer);
                }
                 else if (availableDummy > 0)
                {
                    PickRandomAllowDuplicate(dummyPool, 1, s_spriteBuffer);
                }
                else
                {
                    break;
                }
            }

            if (s_spriteBuffer.Count == 0)
                return System.Array.Empty<Sprite>();

            // シャッフル
            for (int i = s_spriteBuffer.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (s_spriteBuffer[i], s_spriteBuffer[j]) = (s_spriteBuffer[j], s_spriteBuffer[i]);
            }

            return s_spriteBuffer.ToArray();
        }

        /// <summary>
        /// source から重複なしで count 個の Sprite をランダムに選び、dest に追加する。
        /// null はスキップ。
        /// </summary>
        private void PickRandomDistinct(Sprite[] source, int count, List<Sprite> dest)
        {
            if (source == null || source.Length == 0 || count <= 0) return;

            int len = source.Length;
            if (count >= len)
            {
                // 全部使う
                for (int i = 0; i < len; i++)
                {
                    if (source[i] != null) dest.Add(source[i]);
                }
                return;
            }

            // インデックス配列を使ってシャッフル抽選
            if (s_indexBuffer == null || s_indexBuffer.Length < len)
                s_indexBuffer = new int[len];

            for (int i = 0; i < len; i++)
                s_indexBuffer[i] = i;

            int n = len;
            for (int picked = 0; picked < count && n > 0; picked++)
            {
                int k = Random.Range(0, n);
                int idx = s_indexBuffer[k];

                Sprite s = source[idx];
                if (s != null) dest.Add(s);

                // 使用済み要素を末尾と交換して範囲を縮める
                s_indexBuffer[k] = s_indexBuffer[n - 1];
                n--;
            }
        }
        /// <summary>
        /// source から重複ありで count 個の Sprite をランダムに選び、dest に追加する。
        /// null はスキップ（null が引かれたら引き直す）。
        /// </summary>
      // RoundController.cs のクラス内に追加（既存の s_spriteBuffer とは別）
        private static readonly List<Sprite> s_nonNullPool = new List<Sprite>(32);

        private static void PickRandomAllowDuplicate(Sprite[] source, int count, List<Sprite> dest)
        {
            if (source == null || source.Length == 0 || count <= 0) return;

            // null を除いたプール
            s_nonNullPool.Clear();
            for (int i = 0; i < source.Length; i++)
                if (source[i] != null) s_nonNullPool.Add(source[i]);

            if (s_nonNullPool.Count == 0) return;

            for (int i = 0; i < count; i++)
            {
                int idx = Random.Range(0, s_nonNullPool.Count);
                dest.Add(s_nonNullPool[idx]);
            }
        }




        // ==== ここまでユーティリティ ====

        private IEnumerator ResolveImmediatelyAsFoul(PlayerId fouler)
        {
            state = RoundState.Resolve;
            Panel?.ShowFoulOverlay();

            var foulResult = RoundResult.Foul(fouler, p1Count, p2Count);

            yield return new WaitForSeconds(0.3f);

            Panel?.HideFoulOverlay();
            yield return TransitionToInterim(foulResult);
        }

        private IEnumerator TransitionToInterim(RoundResult result)
        {
            // 方針固定：引き分けは減算なし、反則は減算あり、通常勝敗は敗者-1
            if (!result.IsTie && !result.IsFoul && result.Winner.HasValue)
            {
                var loser = (result.Winner.Value == PlayerId.P1) ? PlayerId.P2 : PlayerId.P1;
                HUD?.DecrementHeart(loser, 1);
            }
            else if (result.IsFoul && result.Winner.HasValue)
            {
                var loser = (result.Winner.Value == PlayerId.P1) ? PlayerId.P2 : PlayerId.P1;
                HUD?.DecrementHeart(loser, 1);
            }

            state = RoundState.Interim;
            Panel?.ShowInterim(result);
            Debug.Log("[PanelController] 呼ばれてます");
            OnRoundFinished?.Invoke(result);
            yield break;
        }

        private void StopCurrent()
        {
            if (flow != null) StopCoroutine(flow);
            flow = null;
            if (isP2Cpu && Cpu != null) Cpu.Cancel();
        }

        private IEnumerator WaitFor(float seconds)
        {
            float end = TimeProvider.time + Mathf.Max(0f, seconds);
            while (TimeProvider.time < end) yield return null;
        }

        // （Inspector から直接配線したい場合の補助）
        public void OnP1ButtonClick() => OnPlayerPress(PlayerId.P1, Time.time);
        public void OnP2ButtonClick() => OnPlayerPress(PlayerId.P2, Time.time);
    }
}
