using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Hayauchi
{
    
    public sealed class PanelController : MonoBehaviour, IPanelController
    {
        [Header("Panels (SafeArea children)")]
        [SerializeField] private GameObject panelStart;
        [SerializeField] private GameObject panelPlayerSelect;
        [SerializeField] private GameObject panelGame;
        [Tooltip("途中結果パネル。統合運用時は未設定でもOK（Resultを使用）。")]
        [SerializeField] private GameObject panelInterim;
        [Tooltip("最終結果パネル（Outcomeの基準）。")]
        [SerializeField] private GameObject panelResult;
        [SerializeField] private GameObject panelHelp;

        [Header("Outcome Panel Unify")]
        [Tooltip("true: Interim/Result を同一パネル(Result)で表示")]
        [SerializeField] private bool unifyInterimAndResult = true;

        [Header("RoundUI Roots")]
        [SerializeField] private RectTransform iconRoot;
        [SerializeField] private RectTransform iconRowTop;
        [SerializeField] private RectTransform iconRowBottom;
        [SerializeField] private TMP_Text promptTitleText; // 任意見出し（"お題" など）
        [SerializeField] private TMP_Text promptBodyText;  // 本文
        [SerializeField] private Image promptIconImage;    // 単体表示用の枠（Image）

        [Header("Outcome UI (Interim/Result 共用)")]
        [SerializeField] private TMP_Text outcomeTitleText;   // "P1 勝利" / "引き分け" / "勝者確定（反則）" 等
        [SerializeField] private TMP_Text outcomeDetailText;  // "次のラウンドへ" / "反則により敗北" 等

        [Header("SFX (optional)")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip sfxLose;  // 負けた側フェード時に再生（任意）
        [SerializeField] private AudioClip sfxTie;   // 引き分け時に再生（任意）

        [Header("Player Fade Targets (assign HUD areas)")]
        [Tooltip("P1の顔/ネーム/枠などまとめて載る親（CanvasGroup付き）")]
        [SerializeField] private CanvasGroup p1Area;
        [Tooltip("P2の顔/ネーム/枠などまとめて載る親（CanvasGroup付き）")]
        [SerializeField] private CanvasGroup p2Area;
        [SerializeField, Range(0.05f, 1.0f)] private float fadeDuration = 0.35f;

        [Header("Icon Pool (for Multiple)")]
        [SerializeField] private Image iconItemPrefab; // 複数表示用のテンプレート（Image）

        [Header("Icon Size")]
        [SerializeField] private Vector2 singleIconSize = new Vector2(64f, 64f);
        [SerializeField] private Vector2 multiIconSize  = new Vector2(16f, 16f);

        // PanelController.cs に追加（クラス内）
        [Header("Start Intro (optional)")]
        [SerializeField] private CanvasGroup startButtonsGroup; // Start画面のボタン親（ButtonGroup）
        [SerializeField] private Animator startTitleAnimator;   // TitleRoot の Animator
        [SerializeField] private string introStateName = "Intro";
        [SerializeField] private string idleStateName  = "Idle";
        [SerializeField, Range(0.2f, 5f)] private float introWaitSeconds = 1.2f;

        private static bool s_playedStartIntro = false;
        private Coroutine _startIntroCo;


        private readonly List<Image> _iconPool = new List<Image>();

        private readonly List<GameObject> _allPanels = new List<GameObject>();
        private Coroutine _fadeCoP1;
        private Coroutine _fadeCoP2;

        // PanelController.cs クラス内に追加

        [Header("Game Intro Effect (optional)")]
        [SerializeField] private EffectControllerManager_Game gameEffect;

        // お題表示を演出に合わせて遅延させるためのロック
        private bool _promptVisibilityLocked = false;
        private bool _pendingTitleVisible = false;
        private bool _pendingBodyVisible = false;

        // EffectControllerManager_Game に通知するイベント
        public System.Action PromptBodyShown;
        public System.Action RevealShown;

        // 勝敗後の演出ディレイ
        [Header("Outcome Sequence")]
        [SerializeField, Range(0f, 2f)] private float outcomeDelayBeforeFade = 0.35f;
        [SerializeField, Range(0f, 2f)] private float outcomeDelayAfterFade  = 0.35f; // ←追加

        // PanelController.cs クラス内に追加
        private bool _gameIntroDone = false;
        public bool IsGameIntroDone => _gameIntroDone;


        private void BeginPromptVisibilityLock()
        {
            _promptVisibilityLocked = true;
            _pendingTitleVisible = false;
            _pendingBodyVisible = false;

            ShowPromptTitle(false);
            ShowPromptBody(false);

            _gameIntroDone = false;
        }

        public void CompleteGameIntro_ShowTitle()
        {
            _gameIntroDone = true;

            // ロック方式を採用しているなら解除
            // 例：EndPromptVisibilityLock();

            // 「お題」を確実に出す（ここで必ず表示ON）
            ShowPromptTitle(true);
        }

        public void MarkGameIntroDone()
        {
            _gameIntroDone = true;

            // 看板が上がり切った瞬間に「お題」を出すなら、
            // ここで ReadySE と同時に「お題」を ON にするのが最も確実
            ShowPromptTitle(true);
        }

        public System.Collections.IEnumerator WaitForGameIntroDone()
        {
            while (!_gameIntroDone) yield return null;
        }



        private void Awake()
        {
            _allPanels.Clear();
            if (panelStart)        _allPanels.Add(panelStart);
            if (panelPlayerSelect) _allPanels.Add(panelPlayerSelect);
            if (panelGame)         _allPanels.Add(panelGame);
            if (panelInterim)      _allPanels.Add(panelInterim);
            if (panelResult)       _allPanels.Add(panelResult);
            if (panelHelp)         _allPanels.Add(panelHelp);

            foreach (var p in _allPanels) if (p) p.SetActive(false);

            // 初期状態は何も表示しない
            if (promptIconImage)
            {
                promptIconImage.sprite = null;
                promptIconImage.enabled = false;
            }
            ReturnAllIconsToPool();

            // HUDフェードの初期化（常に可視に）
            ResetPlayerAreasAlpha();

            ResetRoundUIVisibility();

            if (promptTitleText) promptTitleText.text = "お題";
        }
        private void SetStartButtonsInteractable(bool value)
        {
            if (!startButtonsGroup) return;
            startButtonsGroup.interactable = value;
            startButtonsGroup.blocksRaycasts = value;
            // 見た目も少し変えるなら（任意）
            // startButtonsGroup.alpha = value ? 1f : 0.9f;
        }       


        // ===== Screen Switching =====
        // ===== Screen Switching =====
        public void ShowStart()
        {
            ShowOnly(panelStart);
            EffectControllerManager effect = FindObjectOfType<EffectControllerManager>();
            effect.PlayStartIntro(false);

            AudioManager.PlayBgmStatic(BgmType.Title);
            // 既に再生済み、または参照がないなら普通に操作可
            if (s_playedStartIntro || !startTitleAnimator || !startButtonsGroup)
            {       
                SetStartButtonsInteractable(true);
                return;
            }

            // 途中で連打遷移が起きても安全に
            if (_startIntroCo != null) StopCoroutine(_startIntroCo);
            _startIntroCo = StartCoroutine(CoPlayStartIntroOnce());
        }

        public void ShowPlayerSelect()
        {
            ShowOnly(panelPlayerSelect);
            AudioManager.PlayBgmStatic(BgmType.Title); // 好みで None でもOK
        }

        public void ShowGame()
        {
            ShowOnly(panelGame);
            AudioManager.PlayBgmStatic(BgmType.Game);
        }

        public void ShowInterim(RoundResult result)
        {
            // Outcomeの文言は先に作っておく（既存ロジックを流用）
            string title;
            string detail;

            if (result.IsFoul)
            {
                if (result.Winner.HasValue)
                {
                    var winner = result.Winner.Value == PlayerId.P1 ? "P1" : "P2";
                    var loser  = result.Winner.Value == PlayerId.P1 ? "P2" : "P1";
                    title  = $"{winner} 勝利（{loser} の反則）";
                    detail = $"{loser} の反則により {winner} が勝利しました\n" + BuildCountLines(result);
                }
                else
                {
                    title  = "反則発生";
                    detail = "いずれかのプレイヤーが反則しました";
                }

                if (outcomeTitleText)  outcomeTitleText.text = title;
                if (outcomeDetailText) outcomeDetailText.text = detail;

                // 反則も「負け側を消して→結果へ」
                StartOutcomeSequence(result);
                return;
            }

            if (result.IsTie)
            {
                title  = "引き分け";
                detail = "次のラウンドへ\n" + BuildCountLines(result);

                if (outcomeTitleText)  outcomeTitleText.text = title;
                if (outcomeDetailText) outcomeDetailText.text = detail;

                // 引き分けは両者消すか、演出だけにするか好み。今回は両者フェード→結果へ。
                StartOutcomeSequence(result);
                return;
            }

            // 通常勝敗
            if (result.Winner.HasValue)
            {
                title  = (result.Winner.Value == PlayerId.P1) ? "P1 勝利" : "P2 勝利";
                detail = "次のラウンドへ\n" + BuildCountLines(result);

                if (outcomeTitleText)  outcomeTitleText.text = title;
                if (outcomeDetailText) outcomeDetailText.text = detail;

                StartOutcomeSequence(result);
                return;
            }

            // フォールバック
            if (outcomeTitleText)  outcomeTitleText.text = "ラウンド結果";
            if (outcomeDetailText) outcomeDetailText.text = "次のラウンドへ";
            StartOutcomeSequence(result);
        }

        private void StartOutcomeSequence(RoundResult result)
        {
            // 既に走ってたら止める
            if (_fadeCoP1 != null) { StopCoroutine(_fadeCoP1); _fadeCoP1 = null; }
            if (_fadeCoP2 != null) { StopCoroutine(_fadeCoP2); _fadeCoP2 = null; }

            StartCoroutine(CoOutcomeSequence(result));
        }

        private System.Collections.IEnumerator CoOutcomeSequence(RoundResult result)
        {
            // Step5: 勝敗決定→少し待つ
            float end = Time.unscaledTime + Mathf.Max(0f, outcomeDelayBeforeFade);
            while (Time.unscaledTime < end) yield return null;

            // Step5: 負け側（or 引き分けなら両方）をSEと共にフェード
            if (result.IsTie || !result.Winner.HasValue)
            {
                // 引き分け：両方フェード
                AudioManager.PlaySfxStatic(sfxTie);
                if (p1Area) _fadeCoP1 = StartCoroutine(CoFade(p1Area, 1f, 0f, fadeDuration));
                if (p2Area) _fadeCoP2 = StartCoroutine(CoFade(p2Area, 1f, 0f, fadeDuration));
            }
            else
            {
                var loser = (result.Winner.Value == PlayerId.P1) ? PlayerId.P2 : PlayerId.P1;

                // ReadySEではなく、ここは負け演出SE（既存sfxLoseを使う）
                AudioManager.PlaySfxStatic(sfxLose);

                if (loser == PlayerId.P1 && p1Area)
                    _fadeCoP1 = StartCoroutine(CoFade(p1Area, 1f, 0f, fadeDuration));
                else if (loser == PlayerId.P2 && p2Area)
                    _fadeCoP2 = StartCoroutine(CoFade(p2Area, 1f, 0f, fadeDuration));
            }

            // Step6: フェード完了を待つ
            float waitFade = Mathf.Max(0.01f, fadeDuration);
            float endFade = Time.unscaledTime + waitFade;
            while (Time.unscaledTime < endFade) yield return null;

            float endAfter = Time.unscaledTime + Mathf.Max(0f, outcomeDelayAfterFade);
            while (Time.unscaledTime < endAfter) yield return null;
            // Step6: 結果画面へ移行
            ShowResult();
        }


        public void ShowResult()
        {
            ShowOnly(GetOutcomePanel(forInterim: false));
            AudioManager.PlayBgmStatic(BgmType.Result);
        }

        public void ShowHelp()
        {
            ShowOnly(panelHelp);
            // ヘルプ中のBGMは好み。TitleのままにするならこれでOK
            AudioManager.PlayBgmStatic(BgmType.Title);
        }


        private GameObject GetOutcomePanel(bool forInterim)
        {
            if (unifyInterimAndResult)
            {
                // 統合モード：Result をOutcomeとして使用（無ければ Interim）
                return panelResult ? panelResult : panelInterim;
            }
            // 分離モード：通常どおり
            return forInterim ? panelInterim : panelResult;
        }

        private void ShowOnly(GameObject target)
        {
            if (!target) return;
            foreach (var p in _allPanels) if (p) p.SetActive(p == target);
        }

        // ===== IPanelController =====
        public void SetPromptText(string text)
        {
            if (promptBodyText)
            {
                promptBodyText.text = text ?? string.Empty;

                // ←追加：本文はテキストをセットしたら表示ONに戻す
                //promptBodyText.gameObject.SetActive(true);
            }
            //if (promptTitleText)
            //{
                //if (string.IsNullOrEmpty(promptTitleText.text))
                    //promptTitleText.text = "お題";
                //promptTitleText.gameObject.SetActive(true);
            //}
            Debug.Log($"promptTitle active={promptTitleText?.gameObject.activeInHierarchy}, body active={promptBodyText?.gameObject.activeInHierarchy}");
        }

        /// <summary>単体アイコン表示。複数用プールはしまう。</summary>
        public void SetPromptIcon(Sprite sprite)
        {
                // ★追加：アイコンを出す時はテキストを消す
            ShowPromptTitle(false);
            ShowPromptBody(false);
            ReturnAllIconsToPool();
            if (iconRoot) iconRoot.gameObject.SetActive(false); // 複数側を閉じる（任意）

            if (!promptIconImage) return;

            // ←追加：枠そのものを表示ON
            promptIconImage.gameObject.SetActive(true);
            promptIconImage.color = Color.white;
            promptIconImage.preserveAspect = true;

            promptIconImage.sprite  = sprite;
            promptIconImage.enabled = (sprite != null);
            promptIconImage.rectTransform.sizeDelta = singleIconSize;
            Debug.Log($"iconFrame active={promptIconImage?.gameObject.activeInHierarchy}, enabled={promptIconImage?.enabled}");
            var rt = promptIconImage.rectTransform;
            Debug.Log($"[PC] Icon colorA={promptIconImage.color.a} size={rt.rect.size} parentActive={promptIconImage.transform.parent.gameObject.activeInHierarchy}");

        }

        /// <summary>複数アイコン表示。単体枠は無効にする。</summary>
        public void SetPromptIcons(Sprite[] sprites)
        {
            if (iconRoot) iconRoot.gameObject.SetActive(true);
                // ★追加：アイコンを出す時はテキストを消す
            ShowPromptTitle(false);
            ShowPromptBody(false);
            if (promptIconImage)
            {
                promptIconImage.sprite = null;
                promptIconImage.enabled = false;
                promptIconImage.gameObject.SetActive(false); // ←追加：枠ごと閉じる
                Debug.Log($"promptIcon active={promptIconImage?.gameObject.activeInHierarchy}, sprite=null");
            }
            if (!iconRowTop || !iconRowBottom) 
            {
                 Debug.LogError("[PanelController] iconRowTop / iconRowBottom が未設定です");
                return;
            }
            if (sprites == null || sprites.Length == 0)
            {
                ReturnAllIconsToPool();
                return;
            }

            if (iconRowTop) iconRowTop.gameObject.SetActive(true);
            if (iconRowBottom) iconRowBottom.gameObject.SetActive(true);

            ReturnAllIconsToPool();
            EnsurePoolSize(sprites.Length);

            for (int i = 0; i < _iconPool.Count; i++)
                if (_iconPool[i]) _iconPool[i].gameObject.SetActive(false);

            for (int i = 0; i < sprites.Length; i++)
            {
                var img = _iconPool[i];
                if (!img) continue;

               Transform parent = (i < 3) ? iconRowTop : iconRowBottom;
                
              

                img.transform.SetParent(parent, false);
                img.sprite = sprites[i];
                img.color = Color.white;
                img.enabled = (sprites[i] != null);
                img.rectTransform.sizeDelta = multiIconSize;
                img.preserveAspect = true;
                img.gameObject.SetActive(true);

            }
            if (iconRowTop) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)iconRowTop);
            if (iconRowBottom) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)iconRowBottom);
            Debug.Log($"iconRoot active={iconRoot?.gameObject.activeInHierarchy}, icons={_iconPool.Count}");
            // ★デバッグ：最初の1個だけ状態を出す
            if (_iconPool.Count > 0 && _iconPool[0])
            {
                var img = _iconPool[0];
                var rt = img.rectTransform;
                Debug.Log($"[PC] multi[0] active={img.gameObject.activeInHierarchy} enabled={img.enabled} " +
                    $"alpha={img.color.a:F2} size=({rt.rect.width:F0},{rt.rect.height:F0}) " +
                    $"pos={rt.anchoredPosition} parentActive={img.transform.parent.gameObject.activeInHierarchy}");
            }
            if (iconRoot)
            {
                var r = iconRoot.GetComponent<RectTransform>();
                Debug.Log($"[PC] iconRoot rect=({r.rect.width:F0},{r.rect.height:F0}) active={iconRoot.gameObject.activeInHierarchy}");
            }
        }

        // 互換維持（RoundControllerが呼ぶが、見た目は即Resultへ寄せる方針のためノーオペ）
        public void ShowFoulOverlay() { }
        public void HideFoulOverlay() { }

        public void OnRoundStartUI()
        {
            ResetRoundUIVisibility();
            // 結果演出をリセット
            ResetPlayerAreasAlpha();

            // Outcomeテキスト初期化
            if (outcomeTitleText)  outcomeTitleText.text = string.Empty;
            if (outcomeDetailText) outcomeDetailText.text = string.Empty;

            // 表示中アイコンのリセット
            if (promptIconImage)
            {
                promptIconImage.sprite = null;
                promptIconImage.enabled = false;
            }
            ReturnAllIconsToPool();

            // ラウンド開始でゲーム画面を前面に（任意）
            if (panelGame && !panelGame.activeSelf) ShowOnly(panelGame);

            BeginPromptVisibilityLock();
            if (gameEffect)
                gameEffect.PlayRoundIntro(); // 看板を上げる→上がり切ったらロック解除＆ReadySE
        }


        public void OnReveal()
        {
            RevealShown?.Invoke();
        }

        public void OnFireWindowOpen() { /* 必要なら装飾ON */ }
        public void OnFireWindowClose() { /* 必要なら装飾OFF */ }

        /// <summary>
        /// 旧ShowInterim
        /// 途中結果表示。
        /// - 反則：常にResult優先、文言明示、敗者のみフェード
        /// - 引き分け：両者フェード
        /// - 通常勝敗：敗者のみフェード
        /// </summary>
        //public void ShowInterim(RoundResult result)
        //{
            //string title;
            //string detail;

            //if (result.IsFoul)
            //{
                //if (result.Winner.HasValue)//反則が発生した場合
                //{
                    //var winner = result.Winner.Value == PlayerId.P1 ? "P1" : "P2";
                    //var loser  = result.Winner.Value == PlayerId.P1 ? "P2" : "P1";
                    //title  = $"{winner} 勝利（{loser} の反則）";
                    //detail = $"{loser} の反則により {winner} が勝利しました\n" + BuildCountLines(result);
                //}
                //else//反則が発生していない場合 ここは実装しない
                //{
                    //title  = "反則発生";
                    //detail = "いずれかのプレイヤーが反則しました";
                //}
                //if (outcomeTitleText)  outcomeTitleText.text = title;
                //if (outcomeDetailText) outcomeDetailText.text = detail;
                //ShowOnly(panelResult ? panelResult : panelInterim);
                //return;
            //}

            //if (result.IsTie)
            //{
                //title  = "引き分け";
                //detail = "次のラウンドへ\n" + BuildCountLines(result);

                //if (outcomeTitleText)  outcomeTitleText.text = title;
                //if (outcomeDetailText) outcomeDetailText.text = detail;

                //// 両者フェード
                //PlayTieFade();

                //ShowOnly(GetOutcomePanel(forInterim: true));
                //return;
            //}

            // 通常勝敗
            //if (result.Winner.HasValue)
            //{
                //title  = (result.Winner.Value == PlayerId.P1) ? "P1 勝利" : "P2 勝利";
                //detail = "次のラウンドへ\n" + BuildCountLines(result);

                //if (outcomeTitleText)  outcomeTitleText.text = title;
                //if (outcomeDetailText) outcomeDetailText.text = detail;

                //var loser = (result.Winner.Value == PlayerId.P1) ? PlayerId.P2 : PlayerId.P1;
                //PlayLoseFade(loser);
            //}
            //else
            //{
                // 念のためのフォールバック
                //title  = "ラウンド結果";
                //detail = "次のラウンドへ";
                //if (outcomeTitleText)  outcomeTitleText.text = title;
                //if (outcomeDetailText) outcomeDetailText.text = detail;
            //}

            //ShowOnly(GetOutcomePanel(forInterim: true));
        //}

        // 追加：お題見出しの表示/非表示
        public void ShowPromptTitle(bool visible)
        {
             if (_promptVisibilityLocked)
            {
                _pendingTitleVisible = visible;
                return;
            }
            if (promptTitleText) promptTitleText.gameObject.SetActive(visible);
        }

        // 追加：本文の表示/非表示
        public void ShowPromptBody(bool visible)
        {
            if (_promptVisibilityLocked)
            {
                _pendingBodyVisible = visible;
                return;
            }

            if (promptBodyText) promptBodyText.gameObject.SetActive(visible);

            // 本文が表示された瞬間を通知（Step3の起点）
            if (visible)
                PromptBodyShown?.Invoke();
        }

        // 追加：単体アイコン枠の表示/非表示（spriteの有無とは別に）
        public void ShowSingleIconFrame(bool visible)
        {
            if (!promptIconImage) return;
            promptIconImage.gameObject.SetActive(visible);
            if (!visible)
            {
                promptIconImage.sprite = null;
                promptIconImage.enabled = false;
            }
        }

        // 追加：複数アイコンの表示/非表示（プールをまとめて閉じる）
        public void ShowMultipleIcons(bool visible)
        {
            if (!visible) ReturnAllIconsToPool();
            if (iconRowTop) iconRowTop.gameObject.SetActive(visible);
            if (iconRowBottom) iconRowBottom.gameObject.SetActive(visible);
        }

        // 追加：全部まとめて初期化
        public void ResetRoundUIVisibility()
        {
            ShowPromptTitle(false);
            ShowPromptBody(false);
            ShowSingleIconFrame(false);
            ShowMultipleIcons(false);
        }


        // ===== Helpers =====

        private string BuildCountLines(RoundResult r)
        {
            return $"正しい数：{r.CorrectCount}\nP1：{r.ValidHitCounts.p1} P2：{r.ValidHitCounts.p2}";
        }


        private void EnsurePoolSize(int required)
        {
            if (!iconRowTop || !iconItemPrefab) return;
            while (_iconPool.Count < required)
            {
                var inst = Instantiate(iconItemPrefab, iconRowTop);
                inst.gameObject.name = $"IconItem_{_iconPool.Count:00}";
                inst.gameObject.SetActive(false);
                 // ★ここに入れる
                inst.color = Color.white;      // 透明対策（α=1）
                inst.enabled = true;           // Image有効化
                inst.preserveAspect = true;    // 縦横比維持

                var rt = inst.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                _iconPool.Add(inst);
            }
        }

        private void ReturnAllIconsToPool()
        {
            for (int i = 0; i < _iconPool.Count; i++)
            {
                var img = _iconPool[i];
                if (!img) continue;
                img.sprite = null;
                img.gameObject.SetActive(false);
                if (iconRowTop) img.transform.SetParent(iconRowTop, false);
            }
        }

        private void ResetPlayerAreasAlpha()
        {
            if (_fadeCoP1 != null) { StopCoroutine(_fadeCoP1); _fadeCoP1 = null; }
            if (_fadeCoP2 != null) { StopCoroutine(_fadeCoP2); _fadeCoP2 = null; }

            if (p1Area) p1Area.alpha = 1f;
            if (p2Area) p2Area.alpha = 1f;
        }

        private void PlayLoseFade(PlayerId loser)
        {
            // SFX
            if (sfxSource && sfxLose) sfxSource.PlayOneShot(sfxLose);

            // 対象選択 & フェード
            if (loser == PlayerId.P1 && p1Area)
            {
                if (_fadeCoP1 != null) StopCoroutine(_fadeCoP1);
                _fadeCoP1 = StartCoroutine(CoFade(p1Area, 1f, 0f, fadeDuration));
            }
            else if (loser == PlayerId.P2 && p2Area)
            {
                if (_fadeCoP2 != null) StopCoroutine(_fadeCoP2);
                _fadeCoP2 = StartCoroutine(CoFade(p2Area, 1f, 0f, fadeDuration));
            }
        }

        private void PlayTieFade()
        {
            if (sfxSource && sfxTie) sfxSource.PlayOneShot(sfxTie);

            if (p1Area)
            {
                if (_fadeCoP1 != null) StopCoroutine(_fadeCoP1);
                _fadeCoP1 = StartCoroutine(CoFade(p1Area, 1f, 0f, fadeDuration));
            }
            if (p2Area)
            {
                if (_fadeCoP2 != null) StopCoroutine(_fadeCoP2);
                _fadeCoP2 = StartCoroutine(CoFade(p2Area, 1f, 0f, fadeDuration));
            }
        }

        private System.Collections.IEnumerator CoFade(CanvasGroup cg, float from, float to, float dur)
        {
            if (!cg) yield break;
            float t = 0f;
            cg.alpha = from;
            cg.gameObject.SetActive(true); // 念のため
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                cg.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / dur));
                yield return null;
            }
            cg.alpha = to;
        }
        private System.Collections.IEnumerator CoPlayStartIntroOnce()
        {
            s_playedStartIntro = true;

            // 演出中ロック
            SetStartButtonsInteractable(false);

            // Intro 再生
            startTitleAnimator.gameObject.SetActive(true);
            startTitleAnimator.Play(introStateName, 0, 0f);

            // Introが短い前提なので固定待ちでOK（必要なら後で長さ調整）
            float end = Time.unscaledTime + introWaitSeconds;
            while (Time.unscaledTime < end) yield return null;

            // Idleへ
            startTitleAnimator.Play(idleStateName, 0, 0f);

            // ロック解除
            SetStartButtonsInteractable(true);
            _startIntroCo = null;
        }
        public void OnGameIntroArrived()
        {
            _gameIntroDone = true;

            // ロック解除（保留していた表示要求を反映）
            EndPromptVisibilityLock();
        }

        // EffectControllerManager_Game から呼ぶ：看板が上がり切った瞬間に実行
        public void EndPromptVisibilityLock()
        {
            _promptVisibilityLocked = false;

            // 保留していた表示要求を反映
            if (promptTitleText) promptTitleText.gameObject.SetActive(_pendingTitleVisible);
            if (promptBodyText)  promptBodyText.gameObject.SetActive(_pendingBodyVisible);

            // ロック解除後は保留をクリア（任意）
            _pendingTitleVisible = false;
            _pendingBodyVisible = false;
        }
        

    }
}
