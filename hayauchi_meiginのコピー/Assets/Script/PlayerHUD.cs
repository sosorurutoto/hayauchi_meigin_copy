// File: PlayerHUD.cs
// Namespace: Hayauchi
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Hayauchi
{
    /// <summary>
    /// P1/P2 の HUD を一括管理（名前は固定表示：P1 / P2）。
    /// - RoundController → IPlayerHUD.DecrementHeart(loser, amount) を呼ぶだけで運用可
    /// - Hit/Victory の簡易フラッシュ内蔵（外部SFX/Effect依存なし）
    /// </summary>
    public sealed class PlayerHUD : MonoBehaviour, IPlayerHUD
    {
        [System.Serializable]
        private sealed class SingleHud
        {
            [Header("UI Refs (Single)")]
            public TMP_Text nameText;       // 起動時に固定文字列を設定（P1/P2）
            public Image[] hearts = new Image[3];
            public Sprite heartFull;
            public Sprite heartEmpty;
            public Image faceImage;         // 任意（本スクリプトでは制御しない）

            [Header("Flashes")]
            public CanvasGroup hitFlash;//負けた時の演出
            public CanvasGroup victoryFlash;//勝った時の演出

            // runtime
            [HideInInspector] public int livesRuntime;
            [HideInInspector] public Coroutine hitCo;
            [HideInInspector] public Coroutine vicCo;
        }

        [Header("P1 / P2")]
        [SerializeField] private SingleHud p1;
        [SerializeField] private SingleHud p2;

        [Header("Animation Settings")]
        [SerializeField, Range(0f,1f)] private float hitPeakAlpha = 0.5f;//負けた時の光の値
        [SerializeField, Min(0f)] private float hitFadeIn = 0.05f;//光がピークにまで上がる時間
        [SerializeField, Min(0f)] private float hitHold = 0.05f;//ピークを維持する時間
        [SerializeField, Min(0f)] private float hitFadeOut = 0.15f;//光が消えていくまでの時間

        [Space(6)]
        [SerializeField, Range(0f,1f)] private float victoryPeakAlpha = 0.8f;
        [SerializeField, Min(0f)] private float victoryFadeIn = 0.10f;
        [SerializeField, Min(0f)] private float victoryHold = 0.25f;
        [SerializeField, Min(0f)] private float victoryFadeOut = 0.35f;

        private void Awake()
        {
            InitSingle(p1, "P1");
            InitSingle(p2, "P2");
        }

        private void InitSingle(SingleHud h, string fixedName)
        {
            if (h == null) return;

            if (h.nameText) h.nameText.text = fixedName; // ← 固定名を設定

            h.livesRuntime = (h.hearts != null) ? h.hearts.Length : 0;
            UpdateHeartsVisual(h, h.livesRuntime);

            if (h.hitFlash)     { h.hitFlash.alpha = 0f;     h.hitFlash.gameObject.SetActive(false); }
            if (h.victoryFlash) { h.victoryFlash.alpha = 0f; h.victoryFlash.gameObject.SetActive(false); }
        }

        //================ IPlayerHUD（RoundController が呼ぶ） ================
        /// <summary>敗者のライフを amount 減。敗者にHit、勝者にVictoryフラッシュ。</summary>
        public void DecrementHeart(PlayerId loser, int amount = 1)
        {
            var loserHud  = GetHud(loser);
            var winnerHud = GetHud(Opposite(loser));
            if (loserHud == null) return;

            int max = loserHud.hearts != null ? loserHud.hearts.Length : 0;
            int newLives = Mathf.Clamp(loserHud.livesRuntime - Mathf.Max(1, amount), 0, max);
            SetLivesInternal(loserHud, newLives);

            PlayHitInternal(loserHud);
            if (winnerHud != null) PlayVictoryInternal(winnerHud);
        }

        //================ 任意で呼べる補助API（名前APIは削除） =================
        public void SetLives(PlayerId pid, int lives)
        {
            var h = GetHud(pid);
            if (h == null) return;
            int max = h.hearts != null ? h.hearts.Length : 0;
            SetLivesInternal(h, Mathf.Clamp(lives, 0, max));
        }

        public void PlayHit(PlayerId pid)
        {
            var h = GetHud(pid);
            if (h != null) PlayHitInternal(h);
        }

        public void PlayVictory(PlayerId pid)
        {
            var h = GetHud(pid);
            if (h != null) PlayVictoryInternal(h);
        }

        //================ 内部実装 ====================
        private SingleHud GetHud(PlayerId pid) => pid == PlayerId.P1 ? p1 : p2;
        private static PlayerId Opposite(PlayerId id) => (id == PlayerId.P1) ? PlayerId.P2 : PlayerId.P1;

        private void SetLivesInternal(SingleHud h, int lives)
        {
            h.livesRuntime = lives;
            UpdateHeartsVisual(h, lives);
        }

        private void UpdateHeartsVisual(SingleHud h, int lives)
        {
            if (h.hearts == null) return;
            int max = h.hearts.Length;

            for (int i = 0; i < max; i++)
            {
                var img = h.hearts[i];
                if (!img) continue;

                // i < lives → Full、それ以外は Empty（配列境界は for 範囲で担保）
                if (h.heartFull && h.heartEmpty)
                {
                    img.sprite = (i < lives) ? h.heartFull : h.heartEmpty;
                    img.enabled = true;
                }
                else
                {
                    var c = img.color;
                    c.a = (i < lives) ? 1f : 0.25f; // スプライト未設定時のフォールバック
                    img.color = c;
                }
            }
        }

        private void PlayHitInternal(SingleHud h)
        {
            if (!h.hitFlash) return;
            if (h.hitCo != null) StopCoroutine(h.hitCo);
            h.hitCo = StartCoroutine(FlashOnce(h.hitFlash, hitPeakAlpha, hitFadeIn, hitHold, hitFadeOut));
        }

        private void PlayVictoryInternal(SingleHud h)
        {
            if (!h.victoryFlash) return;
            if (h.vicCo != null) StopCoroutine(h.vicCo);
            h.vicCo = StartCoroutine(FlashOnce(h.victoryFlash, victoryPeakAlpha, victoryFadeIn, victoryHold, victoryFadeOut));
        }

        private static IEnumerator FlashOnce(CanvasGroup cg, float peak, float fadeIn, float hold, float fadeOut)
        {
            cg.gameObject.SetActive(true);
            cg.blocksRaycasts = false;
            cg.interactable = false;

            yield return FadeCanvasGroup(cg, 0f, peak, fadeIn);
            if (hold > 0f) yield return new WaitForSeconds(hold);
            yield return FadeCanvasGroup(cg, peak, 0f, fadeOut);

            cg.gameObject.SetActive(false);
        }

        private static IEnumerator FadeCanvasGroup(CanvasGroup cg, float from, float to, float duration)
        {
            if (duration <= 0f) { cg.alpha = to; yield break; }
            float t = 0f;
            cg.alpha = from;
            while (t < duration)
            {
                t += Time.deltaTime;
                cg.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
                yield return null;
            }
            cg.alpha = to;
        }

#if UNITY_EDITOR
        private void Reset()
        {
            if (p1?.nameText) p1.nameText.text = "P1";
            if (p2?.nameText) p2.nameText.text = "P2";

            if (p1?.hitFlash)     { p1.hitFlash.alpha = 0f;     p1.hitFlash.gameObject.SetActive(false); }
            if (p1?.victoryFlash) { p1.victoryFlash.alpha = 0f; p1.victoryFlash.gameObject.SetActive(false); }
            if (p2?.hitFlash)     { p2.hitFlash.alpha = 0f;     p2.hitFlash.gameObject.SetActive(false); }
            if (p2?.victoryFlash) { p2.victoryFlash.alpha = 0f; p2.victoryFlash.gameObject.SetActive(false); }
        }
#endif
    }
}
