// File: EffectControllerManager.cs
// Namespace: Hayauchi

using UnityEngine;

namespace Hayauchi
{
    /// <summary>
    /// Start演出専用：
    /// - 最初に表示された時だけ PlayStartIntro(toTop) を呼ぶ
    /// - 毎フレーム Tick() を呼ぶ
    /// - 鳥2匹＋看板を「上」または「下」へY移動させ、到着後は微小上下揺れ
    /// </summary>
    public sealed class EffectControllerManager : MonoBehaviour
    {
        [Header("Targets (RectTransform)")]
        [SerializeField] private RectTransform birdLeft;
        [SerializeField] private RectTransform birdRight;
        [SerializeField] private RectTransform signboard;

        [Header("Move (Y only)")]
        [Tooltip("toTop=true のときの到達Yオフセット（ベース位置に加算）")]
        [SerializeField] private float topOffsetY = 140f;

        [Tooltip("toTop=false のときの到達Yオフセット（ベース位置に加算）")]
        [SerializeField] private float bottomOffsetY = -140f;

        [Tooltip("上/下へ動く所要時間（秒）")]
        [SerializeField] private float moveDuration = 0.6f;

        [Header("Bob (Y)微小な上下の動き")]
        [SerializeField] private float bobAmplitude = 12f;
        [SerializeField] private float bobFrequency = 1.5f;

        private enum State { Idle, Moving, Done }
        private State state = State.Idle;

        private bool basesCaptured;
        private Vector2 birdLeftBase;
        private Vector2 birdRightBase;
        private Vector2 signboardBase;

        private float elapsed;
        private float bobTime;

        private float startOffsetY;
        private float targetOffsetY;
        private float currentOffsetY;

        Animator animator;
        public string moveAnime = "Birdmove";
        public string stopAnime = "BirdStop";
        string nowAnime = "";
        string oldAnime = "";

        private void OnEnable()
        {
            animator = GetComponent<Animator>();
            nowAnime = stopAnime;
            oldAnime = stopAnime;
        }
        void Update()
        {
            Tick();
        }


        /// <summary>
        /// Panelが最初に表示された時だけ呼ぶ。
        /// toTop=true：上へ / false：下へ
        /// </summary>
        public void PlayStartIntro(bool toTop)
        {
            if (!birdLeft || !birdRight || !signboard) return;

            CaptureBasesIfNeeded();

            nowAnime = moveAnime;
            
            startOffsetY = currentOffsetY; // 途中から再開しても破綻しにくい
            targetOffsetY = toTop ? topOffsetY : bottomOffsetY;

            elapsed = 0f;
            bobTime = 0f;



            state = (Mathf.Approximately(startOffsetY, targetOffsetY) || moveDuration <= 0f)
                ? State.Done
                : State.Moving;
            
            if(nowAnime == moveAnime)
            {
                animator.Play(nowAnime);
            }
        }

        /// <summary>
        /// 継続的に呼ぶ（呼び出し側のUpdateなど）。
        /// </summary>
        public void Tick()
        {
            if (state == State.Idle) return;

            nowAnime = moveAnime;

            float dt = Time.unscaledDeltaTime;

            // 1) 上下移動（Y補間）
            if (state == State.Moving)
            {
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / moveDuration);
                u = SmoothStep01(u);

                currentOffsetY = Mathf.LerpUnclamped(startOffsetY, targetOffsetY, u);

                if (u >= 1f)
                    state = State.Done;
            }

            // 2) 微小上下揺れ（到着後だけにしたい場合は state==Done の条件を付ける）
            if(state == State.Done)
            {
                bobTime += dt;
                float bobY = Mathf.Sin(bobTime * bobFrequency * Mathf.PI * 2f) * bobAmplitude;
                ApplyYSmooth(currentOffsetY + bobY, dt);
            } 

            if(nowAnime == moveAnime)
            {
                animator.Play(nowAnime);
            }       
        }

        // -------------------------
        // Internals
        // -------------------------

        private void CaptureBasesIfNeeded()
        {
            if (basesCaptured) return;

            birdLeftBase = birdLeft.anchoredPosition;
            birdRightBase = birdRight.anchoredPosition;
            signboardBase = signboard.anchoredPosition;

            currentOffsetY = 0f; // ベースからの相対オフセット
            basesCaptured = true;
        }

        private void ApplyY(float offsetY)
        {
            birdLeft.anchoredPosition = new Vector2(birdLeft.anchoredPosition.x, birdLeftBase.y + offsetY);
            birdRight.anchoredPosition = new Vector2(birdRight.anchoredPosition.x, birdRightBase.y + offsetY);
            signboard.anchoredPosition = new Vector2(signboard.anchoredPosition.x, signboardBase.y + offsetY);
        }
        // 目標offsetYへ段階的に近づける（ワープしない）
        private void ApplyYSmooth(float targetOffsetY, float dt)
        {
            // dt から「追従の速さ」を作る（値は好みで調整）
            // 数値が大きいほど速く追従（=ほぼ即時）、小さいほどヌルっと遅れる
            float follow = 6f;
            float t = 1f - Mathf.Exp(-follow * dt); // フレームレート依存しにくいスムージング

            float targetY_L = birdLeftBase.y + targetOffsetY;
            float targetY_R = birdRightBase.y + targetOffsetY;
            float targetY_S = signboardBase.y + targetOffsetY;

            var pL = birdLeft.anchoredPosition;
            var pR = birdRight.anchoredPosition;
            var pS = signboard.anchoredPosition;

            pL.y = Mathf.Lerp(pL.y, targetY_L, t);
            pR.y = Mathf.Lerp(pR.y, targetY_R, t);
            pS.y = Mathf.Lerp(pS.y, targetY_S, t);

            birdLeft.anchoredPosition = pL;
            birdRight.anchoredPosition = pR;
            signboard.anchoredPosition = pS;
        }


        private static float SmoothStep01(float t)
        {
            return t * t * (3f - 2f * t);
        }
    }
}
