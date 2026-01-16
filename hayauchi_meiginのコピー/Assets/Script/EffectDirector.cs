
using System.Collections;
using UnityEngine;
using TMPro;

namespace Hayauchi
{
    public sealed class EffectDirector : MonoBehaviour
    {
        // ========= Singleton（任意） =========
        public static EffectDirector Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        // ========= 参照 =========
        [Header("Foul Overlay (画面全体赤フラッシュ)")]
        [Tooltip("反則時に赤く光らせるオーバーレイ（CanvasGroup推奨）")]
        [SerializeField] private CanvasGroup foulOverlay;
        [SerializeField, Min(0f)] private float foulFadeIn  = 0.05f;
        [SerializeField, Min(0f)] private float foulHold    = 0.10f;
        [SerializeField, Min(0f)] private float foulFadeOut = 0.25f;

        [Header("SlowMo Banner (同着演出)")]
        [Tooltip("同着時に表示するバナーの CanvasGroup")]
        [SerializeField] private CanvasGroup slowMoBanner;
        [Tooltip("同着時のメッセージ表示 Text")]
        [SerializeField] private TMP_Text slowMoText;
        [Tooltip("デフォルト表示文言")]
        [SerializeField] private string defaultSlowMoMessage = "同着！";

        [SerializeField, Min(0f)] private float slowMoFadeIn  = 0.15f;
        [SerializeField, Min(0f)] private float slowMoHold    = 0.60f;
        [SerializeField, Min(0f)] private float slowMoFadeOut = 0.35f;

        [Header("Global Win / Hit Flash (任意)")]
        [Tooltip("勝敗決定時など、画面全体を軽く光らせるフラッシュ")]
        [SerializeField] private CanvasGroup winFlash;
        [SerializeField, Range(0f, 1f)] private float winPeakAlpha = 0.7f;
        [SerializeField, Min(0f)] private float winFadeIn  = 0.08f;
        [SerializeField, Min(0f)] private float winHold    = 0.10f;
        [SerializeField, Min(0f)] private float winFadeOut = 0.25f;

        [Header("RoundController（自動連携用・任意）")]
        [Tooltip("セットしておくと RoundResult に応じて自動演出")]
        [SerializeField] private RoundController roundController;

        // ランタイム用コルーチンハンドル
        private Coroutine foulCo;
        private Coroutine slowMoCo;
        private Coroutine winFlashCo;

        // ========= Lifecycle =========
        private void OnEnable()
        {
            if (roundController != null)
                roundController.OnRoundFinished += HandleRoundFinished;
        }

        private void OnDisable()
        {
            if (roundController != null)
                roundController.OnRoundFinished -= HandleRoundFinished;
        }

        private void Start()
        {
            // 初期状態で非表示にしておく
            if (foulOverlay)
            {
                foulOverlay.alpha = 0f;
                foulOverlay.gameObject.SetActive(false);
            }
            if (slowMoBanner)
            {
                slowMoBanner.alpha = 0f;
                slowMoBanner.gameObject.SetActive(false);
            }
            if (winFlash)
            {
                winFlash.alpha = 0f;
                winFlash.gameObject.SetActive(false);
            }
        }

        private void HandleRoundFinished(RoundResult result)
        {
            if (result.IsFoul)
            {
                // 反則：赤オーバーレイ＋反則SE
                PlayFoulOverlay();
                AudioManager.PlayFoulSfx();
            }
            else if (result.IsTie)
            {
                // 引き分け：スロー演出バナー
                PlaySlowMoBanner(result);
                // 引き分け用SE は PanelController 側の sfxTie などに任せてもよい
            }
            else if (result.Winner.HasValue)
            {
                // 通常勝敗：軽く画面をフラッシュ
                PlayWinFlash(result.Winner.Value);
                // 勝利用SEは AudioManager 側に任せるか、
                // 必要ならここに追加で PlaySfxStatic(...) を置く
            }
        }

        // ========= Public API（他スクリプトから直接呼んでもOK） =========

        /// <summary>反則発生時の赤オーバーレイ演出のみを再生。</summary>
        public void PlayFoulOverlay()
        {
            if (!foulOverlay) return;

            if (foulCo != null) StopCoroutine(foulCo);
            foulCo = StartCoroutine(FlashCanvasGroupOnce(
                foulOverlay, 0f, 1f,
                foulFadeIn, foulHold, foulFadeOut,
                deactivateAtEnd: true));
        }

        /// <summary>
        /// 同着（IsTie）のときに出すバナー。
        /// RoundResult.ValidHitCounts を使ってメッセージを変えることも可能。
        /// </summary>
        public void PlaySlowMoBanner(RoundResult result)
        {
            if (!slowMoBanner) return;

            if (slowMoText)
            {
                // 必要ならヒット数を文言に反映（例）
                // var (p1, p2) = result.ValidHitCounts;
                // slowMoText.text = $"同着！ P1:{p1}発 / P2:{p2}発";
                slowMoText.text = string.IsNullOrEmpty(defaultSlowMoMessage)
                    ? "同着！"
                    : defaultSlowMoMessage;
            }

            if (slowMoCo != null) StopCoroutine(slowMoCo);
            slowMoCo = StartCoroutine(FlashCanvasGroupOnce(
                slowMoBanner, 0f, 1f,
                slowMoFadeIn, slowMoHold, slowMoFadeOut,
                deactivateAtEnd: true));
        }

        /// <summary>
        /// 勝敗決定時に画面全体を軽く光らせる演出。
        /// Winner 引数自体は今のところ使っていないが、
        /// 将来「P1勝利なら左側を強く光らせる」等に使える。
        /// </summary>
        public void PlayWinFlash(PlayerId winner)
        {
            if (!winFlash) return;

            if (winFlashCo != null) StopCoroutine(winFlashCo);
            winFlashCo = StartCoroutine(FlashCanvasGroupOnce(
                winFlash, 0f, winPeakAlpha,
                winFadeIn, winHold, winFadeOut,
                deactivateAtEnd: true));
        }

        // ========= Static ラッパ（AudioManager と同じノリで使えるように） =========
        public static void PlayFoulOverlayStatic()
            => Instance?.PlayFoulOverlay();

        public static void PlaySlowMoBannerStatic(RoundResult result)
            => Instance?.PlaySlowMoBanner(result);

        public static void PlayWinFlashStatic(PlayerId winner)
            => Instance?.PlayWinFlash(winner);

        private static IEnumerator FlashCanvasGroupOnce(
            CanvasGroup cg,
            float from,
            float peak,
            float fadeIn,
            float hold,
            float fadeOut,
            bool deactivateAtEnd
        )
        {
            if (!cg) yield break;

            cg.gameObject.SetActive(true);
            cg.blocksRaycasts = false;
            cg.interactable = false;

            // フェードイン
            if (fadeIn > 0f)
            {
                float t = 0f;
                cg.alpha = from;
                while (t < fadeIn)
                {
                    t += Time.unscaledDeltaTime;
                    cg.alpha = Mathf.Lerp(from, peak, Mathf.Clamp01(t / fadeIn));
                    yield return null;
                }
            }
            else
            {
                cg.alpha = peak;
            }

            // ホールド
            if (hold > 0f)
                yield return new WaitForSecondsRealtime(hold);

            // フェードアウト
            if (fadeOut > 0f)
            {
                float t = 0f;
                float start = cg.alpha;
                while (t < fadeOut)
                {
                    t += Time.unscaledDeltaTime;
                    cg.alpha = Mathf.Lerp(start, 0f, Mathf.Clamp01(t / fadeOut));
                    yield return null;
                }
            }
            else
            {
                cg.alpha = 0f;
            }

            if (deactivateAtEnd)
                cg.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        // Inspector の Reset ボタンを押したときに、子から自動で拾ってくる簡易処理
        private void Reset()
        {
            if (!foulOverlay)
                foulOverlay = transform.Find("FoulOverlay")?.GetComponent<CanvasGroup>();

            if (!slowMoBanner)
                slowMoBanner = transform.Find("SlowMoBanner")?.GetComponent<CanvasGroup>();

            if (!slowMoText && slowMoBanner)
                slowMoText = slowMoBanner.GetComponentInChildren<TMP_Text>();

            if (!winFlash)
                winFlash = transform.Find("WinFlash")?.GetComponent<CanvasGroup>();

            if (!roundController)
                roundController = FindObjectOfType<RoundController>();
        }
#endif
    }
}
