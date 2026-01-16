// File: IconData.cs
// Namespace: Hayauchi
//
// 目的：1アイコンに対して Sprite と複数タグを保持し、タグ照合しやすい形で提供。
// 互換：Judge / PanelController / RoundController / PromptRepository が Sprite/ Sprite[] を前提としても
//       既存コード変更なしで使えるよう、IconData → Sprite 橋渡しユーティリティを併設。

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Hayauchi
{
    /// <summary>
    /// 1アイコンに対して Sprite と複数タグを保持する ScriptableObject。
    /// - タグは小文字化・トリム・重複除去して正規化
    /// - 実行時は HashSet で高速照合
    /// - IconId(GUID) を保持してログやデバッグで一意に追跡可能
    /// </summary>
    [CreateAssetMenu(menuName = "Hayauchi/Icon Data", fileName = "IconData_")]
    public sealed class IconData : ScriptableObject
    {
        [Header("Visual")]
        [Tooltip("表示用のアイコン画像")]
        [SerializeField] private Sprite sprite;

        [Header("Tags (lowercase に正規化)")]
        [Tooltip("このアイコンが属するタグ（例: \"fruit\", \"animal\" など）")]
        [SerializeField] private string[] tags = Array.Empty<string>();

        // Unity は Guid 型を直列化しないため string で保持
        [SerializeField, HideInInspector] private string iconId = "";

        // 実行時キャッシュ
        [NonSerialized] private HashSet<string> _tagSet;

        /// <summary>このアイコンの Sprite（PanelController/RC がそのまま使える）。</summary>
        public Sprite Sprite => sprite;

        /// <summary>GUID（ログ/デバッグ用の安定ID）。</summary>
        public string IconId => iconId;

        /// <summary>タグ列挙（読み取り専用扱い）。</summary>
        public IEnumerable<string> Tags => tags ?? Array.Empty<string>();

        /// <summary>
        /// 指定タグを保持するか？（完全一致・小文字正規化）
        /// </summary>
        public bool HasTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return false;
            EnsureCache();
            return _tagSet.Contains(tag.Trim().ToLowerInvariant());
        }

        private void OnEnable()
        {
            EnsureIconId();
            RebuildCacheFromSerialized();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // GUID 採番（空欄なら付与）
            EnsureIconId();

            if (tags == null)
                tags = Array.Empty<string>();

            // ★ここを修正：
            // - 空の要素は削除しない（Inspectorで + を押した行を残す）
            // - 入力済みの文字だけ trim + lower
            // - 重複しているタグは後の方を空文字にして「空き枠」にする
            bool changed = false;
            var seen = new HashSet<string>();

            for (int i = 0; i < tags.Length; i++)
            {
                var t = tags[i];

                // 空/空白だけの要素はそのまま残す（ユーザーがこれから入力する場所）
                if (string.IsNullOrWhiteSpace(t))
                    continue;

                var norm = t.Trim().ToLowerInvariant();

                // すでに同じタグが出ているなら重複なので空文字にする
                if (!seen.Add(norm))
                {
                    tags[i] = string.Empty;
                    changed = true;
                    continue;
                }

                // 大文字/スペースが混じっていたら正規化
                if (norm != t)
                {
                    tags[i] = norm;
                    changed = true;
                }
            }

            if (changed)
            {
                EditorUtility.SetDirty(this);
            }

            RebuildCacheFromSerialized();
        }

        [ContextMenu("Regenerate IconId (GUID)")]
        private void RegenerateIconId()
        {
            iconId = System.Guid.NewGuid().ToString("N");
            EditorUtility.SetDirty(this);
        }
#endif

        private void EnsureIconId()
        {
            if (string.IsNullOrEmpty(iconId))
            {
                iconId = System.Guid.NewGuid().ToString("N");
            }
        }

        private void EnsureCache()
        {
            if (_tagSet == null) RebuildCacheFromSerialized();
        }

        private void RebuildCacheFromSerialized()
        {
            // 実行時用キャッシュ：空文字は除外しておく
            _tagSet = new HashSet<string>();

            if (tags == null) return;

            for (int i = 0; i < tags.Length; i++)
            {
                var t = tags[i];
                if (string.IsNullOrWhiteSpace(t)) continue;
                _tagSet.Add(t.Trim().ToLowerInvariant());
            }
        }
    }

    // ===== 橋渡しユーティリティ（既存 Sprite 前提コードと IconData の共存用） =====

    public static class IconDataUtil
    {
        /// <summary>
        /// IconData 配列から Sprite 配列を作成（null/欠損を除去）。PanelController.SetPromptIcons に直結。
        /// </summary>
        public static Sprite[] ToSprites(IReadOnlyList<IconData> icons)
        {
            if (icons == null || icons.Count == 0) return Array.Empty<Sprite>();
            // null を除外しつつ sprite がある要素のみ抽出
            var list = new List<Sprite>(icons.Count);
            for (int i = 0; i < icons.Count; i++)
            {
                var ic = icons[i];
                if (ic != null && ic.Sprite != null) list.Add(ic.Sprite);
            }
            return list.ToArray();
        }

        /// <summary>
        /// 複数候補から先頭の Sprite を返す（単体表示フォールバックに使用）。
        /// 候補なし/全て null の場合は null を返す。
        /// </summary>
        public static Sprite FirstSpriteOrNull(IReadOnlyList<IconData> icons)
        {
            if (icons == null) return null;
            for (int i = 0; i < icons.Count; i++)
            {
                var ic = icons[i];
                if (ic != null && ic.Sprite != null) return ic.Sprite;
            }
            return null;
        }

        /// <summary>
        /// 指定タグ（小文字正規化）に一致する IconData のみ抽出。
        /// </summary>
        public static List<IconData> FilterByTag(IEnumerable<IconData> source, string tag)
        {
            var result = new List<IconData>();
            if (source == null || string.IsNullOrWhiteSpace(tag)) return result;

            string norm = tag.Trim().ToLowerInvariant();
            foreach (var ic in source)
            {
                if (ic != null && ic.HasTag(norm)) result.Add(ic);
            }
            return result;
        }

        /// <summary>
        /// いずれかのタグと一致すれば OK の OR フィルタ（タグ配列は小文字化して比較）。
        /// </summary>
        public static List<IconData> FilterByAnyTag(IEnumerable<IconData> source, IEnumerable<string> tags)
        {
            var result = new List<IconData>();
            if (source == null || tags == null) return result;

            var set = new HashSet<string>(
                tags.Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Trim().ToLowerInvariant())
            );

            if (set.Count == 0) return result;

            foreach (var ic in source)
            {
                if (ic == null) continue;
                // IconData 側も HasTag で小文字一致
                foreach (var t in set)
                {
                    if (ic.HasTag(t)) { result.Add(ic); break; }
                }
            }
            return result;
        }
    }
}
