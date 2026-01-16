// File: EffectControllerManager_Game.cs
// Namespace: Hayauchi

using System.Collections;
using UnityEngine;

namespace Hayauchi
{
    public sealed class EffectControllerManager_Game : MonoBehaviour
    {
        [Header("Targets (RectTransform)")]
        [SerializeField] private RectTransform birdLeft;
        [SerializeField] private RectTransform birdRight;
        [SerializeField] private RectTransform signboard;

        [Header("Move (Y only)")]
        [SerializeField] private float topOffsetY = 140f;
        [SerializeField] private float bottomOffsetY = -140f;
        [SerializeField, Range(0.05f, 3f)] private float moveDuration = 0.6f;

        [Header("Step Move")]
        [Tooltip("段階的に見せるための分割数（大きいほど滑らか）")]
        [SerializeField, Range(2, 10)] private int steps = 4;

        [Header("Refs")]
        [SerializeField] private PanelController panel; // IPanelControllerではなくPanelControllerを参照（EndLockを呼ぶため）
        [SerializeField] private AudioManager audioManager; // 未設定なら Instance を使う

        private bool _basesCaptured;
        private Vector2 _birdLeftBase;
        private Vector2 _birdRightBase;
        private Vector2 _signboardBase;
        [SerializeField] private float drumPitchStart = 1.0f;
        [SerializeField] private float drumPitchEnd   = 1.6f;   
        [SerializeField] private float drumRampSeconds = 1.0f;

        private Coroutine _drumRampCo;

        private void HandlePromptBodyShown()    
            {
            AudioManager.PlayReadySfx();

            AudioManager.Instance.ResetLoopPitch();
            AudioManager.PlayDrumLoopSfx(1f);

            if (_drumRampCo != null) StopCoroutine(_drumRampCo);
            _drumRampCo = StartCoroutine(CoRampDrumPitch());
        }

        private IEnumerator CoRampDrumPitch()   
            {
            float t = 0f;
            while (t < drumRampSeconds)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / drumRampSeconds);
                float pitch = Mathf.Lerp(drumPitchStart, drumPitchEnd, u);
                AudioManager.Instance?.SetLoopPitch(pitch);
                yield return null;
            }
        }

        private void HandleRevealShown()
        {
            if (_drumRampCo != null) { StopCoroutine(_drumRampCo); _drumRampCo = null; }
            AudioManager.StopDrumLoopSfx();
            AudioManager.Instance.ResetLoopPitch();
        }


        private Coroutine _moveCo;

        private void Awake()
        {
            CaptureBasesIfNeeded();

            if (!audioManager)
                audioManager = AudioManager.Instance;

            if (!panel)
                panel = FindObjectOfType<PanelController>();

            // PanelController のイベント購読
            if (panel)
            {
                panel.PromptBodyShown += HandlePromptBodyShown;
                panel.RevealShown += HandleRevealShown;
            }
        }

        private void OnDestroy()
        {
            if (panel)
            {
                panel.PromptBodyShown -= HandlePromptBodyShown;
                panel.RevealShown -= HandleRevealShown;
            }
        }

        public void PlayRoundIntro()
        {
            if (!birdLeft || !birdRight || !signboard) return;

            // 太鼓ループが残っていたら止める
            AudioManager.StopDrumLoopSfx();

            if (_moveCo != null) StopCoroutine(_moveCo);
            _moveCo = StartCoroutine(CoMoveToTop());
        }

        private IEnumerator CoMoveToTop()
        {
            CaptureBasesIfNeeded();

            // 毎回下から開始（不要なら消してOK）
            ApplyY(bottomOffsetY);

            float from = bottomOffsetY;
            float to = topOffsetY;

            int s = Mathf.Max(2, steps);
            for (int i = 1; i <= s; i++)
            {
                float u0 = (float)(i - 1) / s;
                float u1 = (float)i / s;

                float segFrom = Mathf.Lerp(from, to, SmoothStep01(u0));
                float segTo   = Mathf.Lerp(from, to, SmoothStep01(u1));

                yield return CoMoveSegment(segFrom, segTo, moveDuration / s);
            }

            // ★ここだけが「到着」
            AudioManager.PlayReadySfx();

            if (panel)
            {
                panel.OnGameIntroArrived(); // ←新しく統一したメソッド（後述）
            }
            else
            {
                Debug.LogError("[EffectControllerManager_Game] panel is null");
            }

            _moveCo = null;
        }

        private IEnumerator CoMoveSegment(float from, float to, float dur)
        {
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float y = Mathf.Lerp(from, to, SmoothStep01(u));
                ApplyY(y);
                yield return null;
            }
            ApplyY(to);
        }

        private void CaptureBasesIfNeeded()
        {
            if (_basesCaptured) return;
            if (!birdLeft || !birdRight || !signboard) return;

            _birdLeftBase = birdLeft.anchoredPosition;
            _birdRightBase = birdRight.anchoredPosition;
            _signboardBase = signboard.anchoredPosition;
            _basesCaptured = true;
        }

        private void ApplyY(float offsetY)
        {
            birdLeft.anchoredPosition  = new Vector2(_birdLeftBase.x,  _birdLeftBase.y  + offsetY);
            birdRight.anchoredPosition = new Vector2(_birdRightBase.x, _birdRightBase.y + offsetY);
            signboard.anchoredPosition = new Vector2(_signboardBase.x, _signboardBase.y + offsetY);
        }

        private static float SmoothStep01(float t) => t * t * (3f - 2f * t);
    }
}
