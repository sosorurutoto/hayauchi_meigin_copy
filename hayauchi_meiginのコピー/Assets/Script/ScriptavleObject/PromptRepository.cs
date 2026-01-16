// File: PromptRepository.cs
// Namespace: Hayauchi
//
// 目的：各お題が IconData（Sprite+Tags+GUID）を直接参照する形に対応。
//      RoundController がそのまま使える PromptSet（PromptText / PromptIcon / PromptIcons）を供給。
// 想定運用：
//   IconData … Assets > Create > Hayauchi > Icon Data で作成（sprite/tags, GUID自動）
//   PromptRepository.asset … prompts[i].correctIcons に [apple, banana, orange]、
//                            distractorIcons に [fish, bird] のように IconData をドラッグ＆ドロップ
//
// 表示方針：
//   - PromptSet には「正解候補（correctIcons）」を表示素材として優先採用
//   - 正解が空のときは、フォールバックで「おとり（distractor）」を表示素材にする
//
// 将来拡張：
//   - correct/distractor のタグや IconId をログ/Judge で使える API を用意
//   - requiredCount は現行 Judge の SerializeField を使用（ここでは保持のみ）

using System;
using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Hayauchi
{
    [CreateAssetMenu(fileName = "PromptRepository", menuName = "Hayauchi/Prompt Repository", order = 0)]
    public sealed class PromptRepository : ScriptableObject
    {
        // ===== お題1件の定義 =====
        [Serializable]
        public sealed class PromptEntry
        {
            [Header("表示テキスト")]
            [Tooltip("本文（例：『果物を3個撃て』）。Panel.SetPromptText に渡される")]
            [TextArea(1, 3)]
            public string body;

            [Header("ルール（将来用）")]
            [Min(1)]
            [Tooltip("将来のJudge拡張用。現行JudgeはSerializeField(requiredCount)を使用")]
            public int requiredCount = 1;

            [Header("表示アイコン（IconData直参照）")]
            [Tooltip("正解として表示・判定対象にしたいアイコン群（優先表示）")]
            public IconData[] correctIcons;

            [Tooltip("おとり（ダミー）として扱うアイコン群（正解が空のとき表示フォールバック）")]
            public IconData[] distractorIcons;

            [Header("メモ（任意）")]
            public string category;
        }

        [Header("お題（IconData直参照で定義）")]
        public List<PromptEntry> prompts = new List<PromptEntry>();

        // 本文 → エントリ 逆引き（補助）
        private readonly Dictionary<string, PromptEntry> _byBody = new(StringComparer.Ordinal);

        // ===== 公開 API =====

        /// <summary>
        /// ランダムにお題を1件返し、RoundController がそのまま使える PromptSet に変換。
        /// Sprite 生成は IconData → Sprite の橋渡し（IconDataUtil）で行う。
        /// </summary>
        public PromptSet GetRandom(Difficulty _diff, System.Random rng = null)
        {
            if (prompts == null || prompts.Count == 0)
            {
                Debug.LogWarning("[PromptRepository] リストが空です。");
                return null;
            }

            s_tmp.Clear();
            for (int i = 0; i < prompts.Count; i++)
            {
                var e = prompts[i];
                if (e == null) continue;
                if (string.IsNullOrWhiteSpace(e.body)) continue; // 本文が必須
                s_tmp.Add(e);
            }

            if (s_tmp.Count == 0)
            {
                Debug.LogWarning("[PromptRepository] 本文のある有効なお題がありません。");
                return null;
            }

            int idx = (rng != null) ? rng.Next(s_tmp.Count) : UnityEngine.Random.Range(0, s_tmp.Count);
            var pick = s_tmp[idx];
            _byBody[pick.body] = pick;

            // 表示素材は「正解アイコン」を優先、空なら「おとり」にフォールバック
            var correctSprites    = IconDataUtil.ToSprites(pick.correctIcons);
            var distractorSprites = IconDataUtil.ToSprites(pick.distractorIcons);
            // 単体表示用：正解優先、なければダミー
            Sprite displayOne =
                (correctSprites.Length > 0) ? correctSprites[0] :
                (distractorSprites.Length > 0 ? distractorSprites[0] : null);

            // 複数表示用：とりあえず正解だけ（混ぜるのは RoundController 側）
            Sprite[] displayMany = correctSprites;

            return new PromptSet
            {
                PromptText  = pick.body,
                PromptIcon  = displayOne,
                PromptIcons = displayMany,

                CorrectSprites    = correctSprites,
                DistractorSprites = distractorSprites,

                RequiredCount = Mathf.Max(1, pick.requiredCount)
            };
        }

        // ---- ログ/デバッグ/将来判定向けの補助 API ----

        public IEnumerable<string> GetCorrectIconIdsByBody(string body)
        {
            var e = FindByBody(body);
            if (e?.correctIcons == null) yield break;
            foreach (var ic in e.correctIcons)
                if (ic != null && !string.IsNullOrEmpty(ic.IconId)) yield return ic.IconId;
        }

        public IEnumerable<string> GetDistractorIconIdsByBody(string body)
        {
            var e = FindByBody(body);
            if (e?.distractorIcons == null) yield break;
            foreach (var ic in e.distractorIcons)
                if (ic != null && !string.IsNullOrEmpty(ic.IconId)) yield return ic.IconId;
        }

        public IEnumerable<string> GetCorrectTagsByBody(string body)
        {
            var e = FindByBody(body);
            if (e?.correctIcons == null) yield break;
            foreach (var ic in e.correctIcons)
                if (ic != null)
                    foreach (var t in ic.Tags)
                        if (!string.IsNullOrWhiteSpace(t)) yield return t;
        }

        public IEnumerable<string> GetDistractorTagsByBody(string body)
        {
            var e = FindByBody(body);
            if (e?.distractorIcons == null) yield break;
            foreach (var ic in e.distractorIcons)
                if (ic != null)
                    foreach (var t in ic.Tags)
                        if (!string.IsNullOrWhiteSpace(t)) yield return t;
        }

        public (Sprite single, Sprite[] many) GetDisplaySpritesByBody(string body)
        {
            var e = FindByBody(body);
            if (e == null) return (null, Array.Empty<Sprite>());

            var correct = IconDataUtil.ToSprites(e.correctIcons);
            var distract = IconDataUtil.ToSprites(e.distractorIcons);

            var many = (correct.Length > 0) ? correct : distract;
            var one  = (many.Length > 0) ? many[0] : null;
            return (one, many);
        }

        // ===== 内部ユーティリティ =====

        private static readonly List<PromptEntry> s_tmp = new(64);

        private PromptEntry FindByBody(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            if (_byBody.TryGetValue(body, out var e) && e != null) return e;

            if (prompts == null) return null;
            for (int i = 0; i < prompts.Count; i++)
            {
                var x = prompts[i];
                if (x != null && string.Equals(x.body, body, StringComparison.Ordinal))
                    return x;
            }
            return null;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            int ok = ValidateList(prompts);
            CheckDuplicateBodies(prompts);
            Debug.Log($"[PromptRepository] Stats -> Total(valid bodies): {ok}");
        }

        private int ValidateList(List<PromptEntry> list)
        {
            if (list == null)
            {
                Debug.LogWarning("[PromptRepository] リストが null です。");
                return 0;
            }
            int ok = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e == null) { Debug.LogWarning($"[PromptRepository] [{i}] が null"); continue; }

                if (e.requiredCount < 1) { e.requiredCount = 1; EditorUtility.SetDirty(this); }
                if (e.correctIcons == null) { e.correctIcons = Array.Empty<IconData>(); EditorUtility.SetDirty(this); }
                if (e.distractorIcons == null) { e.distractorIcons = Array.Empty<IconData>(); EditorUtility.SetDirty(this); }

                if (string.IsNullOrWhiteSpace(e.body))
                    Debug.LogWarning($"[PromptRepository] [{i}] body が空です。");

                ok++;
            }
            return ok;
        }

        private void CheckDuplicateBodies(List<PromptEntry> list)
        {
            if (list == null) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e == null || string.IsNullOrEmpty(e.body)) continue;
                if (!seen.Add(e.body))
                    Debug.LogWarning($"[PromptRepository] 本文が重複：\"{e.body}\"（逆引きキー衝突の恐れ）");
            }
        }
#endif
    }
}
