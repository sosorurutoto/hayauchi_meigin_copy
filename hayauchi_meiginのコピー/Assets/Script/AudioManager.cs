// File: AudioManager.cs
// Namespace: Hayauchi
//
// 役割：BGM / SE を一元管理するシングルトン。
// - ヒエラルキーの「Audio」オブジェクトにアタッチ
// - 子に BGM 用 / SFX 用 AudioSource をぶら下げて利用
// - GameManager / ScreenRouter / Panel などから直接呼び出して使う想定
//
// 用途例：
//   AudioManager.Instance.PlayBgm(BgmType.Title);
//   AudioManager.Instance.PlayClick();
//   AudioManager.Instance.PlayFoul();
//   AudioManager.Instance.PlayCustomSfx(myClip);

using UnityEngine;

namespace Hayauchi
{
    public enum BgmType
    {
        None,
        Title,
        Game,
        Result
    }

    public sealed class AudioManager : MonoBehaviour
    {
        // ===== Singleton =====
        public static AudioManager Instance { get; private set; }

        [Header("Audio Sources")]
        [Tooltip("BGM 再生専用 AudioSource（loop ON 推奨）")]
        [SerializeField] private AudioSource bgmSource;
        [Tooltip("SE 再生専用 AudioSource（PlayOneShot 用）")]
        [SerializeField] private AudioSource sfxSource;

        [Header("BGM Clips")]
        [Tooltip("スタート画面などで流すBGM")]
        [SerializeField] private AudioClip titleBgm;
        [Tooltip("ゲーム中に流すBGM")]
        [SerializeField] private AudioClip gameBgm;
        [Tooltip("結果画面用BGM")]
        [SerializeField] private AudioClip resultBgm;

        [Header("Common SFX Clips")]
        [Tooltip("ボタンを押した時などのクリック音")]
        [SerializeField] private AudioClip clickSfx;
        [Tooltip("『構えろ』など準備フェーズの合図音")]
        [SerializeField] private AudioClip readySfx;
        [Tooltip("絵の開示タイミングの効果音")]
        [SerializeField] private AudioClip revealSfx;
        [Tooltip("銃を撃つボタンを押した時の効果音")]
        [SerializeField] private AudioClip shotSfx;
        [Tooltip("フライングなど反則が発生した時の効果音")]
        [SerializeField] private AudioClip foulSfx;

        [Header("BGM Volume")]
        [SerializeField, Range(0f, 1f)] private float titleBgmVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float gameBgmVolume  = 0.6f; // ←ここを下げる
        [SerializeField, Range(0f, 1f)] private float resultBgmVolume = 1f;


        // 今流している BGM を把握するための状態
        private BgmType currentBgmType = BgmType.None;
        private AudioClip currentBgmClip = null;

        // AudioManager.cs に追加/変更（クラス内）

        [SerializeField] private AudioSource loopSfxSource;

        [Header("Loop SFX Clips")]
        [SerializeField] private AudioClip drumLoopSfx;

        public void SetLoopPitch(float pitch)
        {
            if (!loopSfxSource) return;
            loopSfxSource.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
        }

        public void ResetLoopPitch()
        {
            if (!loopSfxSource) return;
            loopSfxSource.pitch = 1f;
        }


        // ループSE開始
        public void PlayLoopSfx(AudioClip clip, float volume = 1f)
        {
            if (!loopSfxSource || !clip) return;

            // 同じのが鳴ってるなら何もしない
            if (loopSfxSource.isPlaying && loopSfxSource.clip == clip) return;

            loopSfxSource.clip = clip;
            loopSfxSource.loop = true;
            loopSfxSource.volume = Mathf.Clamp01(volume);
            loopSfxSource.Play();
        }

        // ループSE停止
        public void StopLoopSfx()
        {
            if (!loopSfxSource) return;
            loopSfxSource.Stop();
            loopSfxSource.clip = null;
        }


        public void PlayDrumLoop(float volume = 1f) => PlayLoopSfx(drumLoopSfx, volume);
        public void StopDrumLoop() => StopLoopSfx();

        // Staticラッパ
        public static void PlayDrumLoopSfx(float volume = 1f) => Instance?.PlayDrumLoop(volume);
        public static void StopDrumLoopSfx() => Instance?.StopDrumLoop();


        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject); // シーンをまたいでも生き残る
        }

        // ====== BGM 制御 ======

        /// <summary>
        /// BGM 種類を指定して再生。
        /// 同じ種類を連続で指定した場合は何もしない。
        /// </summary>
        public void PlayBgm(BgmType type)
        {
            if (bgmSource == null)
            {
                Debug.LogWarning("[AudioManager] BGM Source が設定されていません。");
                return;
            }

            if (type == currentBgmType && bgmSource.isPlaying)
                return; // すでに再生中
            bgmSource.volume = GetBgmVolume(type);
            AudioClip clip = GetBgmClip(type);
            currentBgmType = type;
            currentBgmClip = clip;

            if (clip == null)
            {
                // 指定種別に対応する Clip がない場合は停止
                bgmSource.Stop();
                return;
            }

            bgmSource.clip = clip;
            bgmSource.loop = true;
            bgmSource.Play();
        }

        /// <summary>
        /// BGM を明示的に停止。
        /// </summary>
        public void StopBgm()
        {
            if (!bgmSource) return;
            bgmSource.Stop();
            currentBgmType = BgmType.None;
            currentBgmClip = null;
        }
        private float GetBgmVolume(BgmType type)
        {
            return type switch
            {
                BgmType.Title  => titleBgmVolume,
                BgmType.Game   => gameBgmVolume,
                BgmType.Result => resultBgmVolume,
                _              => 1f
            };
        }


        private AudioClip GetBgmClip(BgmType type)
        {
            return type switch
            {
                BgmType.Title  => titleBgm,
                BgmType.Game   => gameBgm,
                BgmType.Result => resultBgm,
                _              => null
            };
        }

        // ====== SFX 制御（共通関数 + ショートカット） ======

        /// <summary>
        /// 任意の AudioClip を SE として再生。
        /// </summary>
        public void PlaySfx(AudioClip clip, float volumeScale = 1f)
        {
            if (sfxSource == null || clip == null) return;
            sfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
        }

        public void PlayClick()  => PlaySfx(clickSfx);
        public void PlayReady()  => PlaySfx(readySfx);
        public void PlayReveal() => PlaySfx(revealSfx);
        public void PlayShot()   => PlaySfx(shotSfx);
        public void PlayFoul()   => PlaySfx(foulSfx);

        // ====== 便利な Static ラッパ（呼び出し側を楽にする用） ======

        public static void PlayClickSfx()  => Instance?.PlayClick();
        public static void PlayReadySfx()  => Instance?.PlayReady();
        public static void PlayRevealSfx() => Instance?.PlayReveal();
        public static void PlayShotSfx()   => Instance?.PlayShot();
        public static void PlayFoulSfx()   => Instance?.PlayFoul();

        public static void PlaySfxStatic(AudioClip clip, float volumeScale = 1f)
            => Instance?.PlaySfx(clip, volumeScale);

        public static void PlayBgmStatic(BgmType type)
            => Instance?.PlayBgm(type);

        public static void StopBgmStatic()
            => Instance?.StopBgm();
    }
}
