using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hayauchi
{
    /// <summary>
    /// RoundController の最終版インターフェースに準拠した Judge 実装。
    /// - 反則（開示前押下）は RC 側で即終局するため、このクラスでは一切扱わない。
    /// - RegisterPress では「開示後かどうか（isRevealedPhase）」のみ受け取り、押下時刻を蓄積。
    /// - Resolve(revealAt, windowStart, windowEnd) 時にウィンドウ内だけを抽出して判定。
    /// - 所定弾数に到達した“到達時刻”の先着で勝敗。同着閾値内なら完全引き分け。
    /// </summary>
    public sealed class Judge : MonoBehaviour, IJudge
    {
        [Header("Judge Parameters")]
        [Tooltip("必要弾数（先にこの数に到達した側が勝ち）")]
        [SerializeField] private int requiredCount = 1;

        [Header("Judge Parameters (fallback)")]
        [Tooltip("PromptSetにRequiredCountが無い/不正な時のフォールバック")]
        [SerializeField] private int fallbackRequiredCount = 1;

        [Tooltip("同着判定の許容しきい値 [ms]")]
        [SerializeField] private float tieThresholdMs = 8f;

        private int _requiredCount = 1;

        // --- ラウンド内で蓄積する押下ログ（開示後のみ記録） ---
        private readonly List<float> p1AllAfterReveal = new();
        private readonly List<float> p2AllAfterReveal = new();

        // Resolve の再実行ガード
        private bool resolvedOnce = false;
        private RoundResult cached;

        // UI表示などで使いたい場合用（必要なら参照）
        public int RequiredCount => _requiredCount;

        public int CorrectCount { get; private set; }


        // ========== IJudge 実装 ==========

        public void BeginRound(PromptSet prompt)
        {
            // prompt には RequiredCount が含まれていない設計のため、
            // 必要弾数は SerializeField(requiredCount) を利用。
            Clear();
            int fromPrompt = (prompt != null) ? prompt.RequiredCount : 1;
            _requiredCount = Mathf.Max(1, fromPrompt > 0 ? fromPrompt : fallbackRequiredCount);
        }

        /// <summary>
        /// 押下登録。反則は RC 側で処理されるため、isRevealedPhase=false は無視する。
        /// </summary>
        public void RegisterPress(PlayerId pid, float pressedAt, bool isRevealedPhase)
        {
            if (!isRevealedPhase) return;          // 開示前は無視（反則はRC即時終局）
            if (resolvedOnce) return;              // 既に確定していたら無視

            if (pid == PlayerId.P1) p1AllAfterReveal.Add(pressedAt);
            else if (pid == PlayerId.P2) p2AllAfterReveal.Add(pressedAt);
        }

        /// <summary>
        /// 通常判定のみを行う（反則は扱わない）。
        /// - ウィンドウ内だけを抽出
        /// - 所定弾数の到達時刻を比較
        /// - 同着閾値（ms）以内なら完全引き分け
        /// - どちらも未達なら完全引き分け
        /// </summary>
        public RoundResult Resolve(float revealAt, float windowStart, float windowEnd)
        {
            if (resolvedOnce) return cached;

            // ウィンドウ内に限定（端点を含む）
            List<float> p1Valid = FilterInWindow(p1AllAfterReveal, windowStart, windowEnd);
            List<float> p2Valid = FilterInWindow(p2AllAfterReveal, windowStart, windowEnd);

            // 最低限の内部集計（RC側で上書きされる想定）
            var counts = (p1: p1Valid.Count, p2: p2Valid.Count);
            
            bool p1Reached = TryGetReachTime(p1Valid, _requiredCount, out float p1ReachTime);
            bool p2Reached = TryGetReachTime(p2Valid, _requiredCount, out float p2ReachTime);
            bool p1Exact = (counts.p1 == _requiredCount);
            bool p2Exact = (counts.p2 == _requiredCount);
            int p1Diff = Mathf.Abs(counts.p1 - _requiredCount);
            int p2Diff = Mathf.Abs(counts.p2 - _requiredCount);
            

            RoundResult result;

            float thrSec = Mathf.Max(0f, tieThresholdMs) / 1000f;
            if (p1Exact && p2Exact)
            {
                // 両者とも requiredCount 本ちょうど撃っている場合：
                // 到達時刻差がしきい値以内なら引き分け、そうでなければ先に到達した方の勝ち
                if (MathF.Abs(p1ReachTime - p2ReachTime) <= thrSec)
                {
                    result = RoundResult.Tie(counts.p1, counts.p2);
                }
                else
                {
                    var winner = (p1ReachTime < p2ReachTime) ? PlayerId.P1 : PlayerId.P2;
                    result = RoundResult.Win(winner, counts.p1, counts.p2);
                }
            }
            else if (p1Exact ^ p2Exact)
            {
                var winner = p1Exact ? PlayerId.P1 : PlayerId.P2;
                result = RoundResult.Win(winner, counts.p1, counts.p2);
            }
            else
            {
               
                if (p1Diff == p2Diff)
                {
                    // 仕様に明記がないので「完全引き分け」にしておく（安全）
                    result = RoundResult.Tie(counts.p1, counts.p2); //後々ここにも条件追加
                }
                else
                {
                    var winner = (p1Diff < p2Diff) ? PlayerId.P1 : PlayerId.P2;
                    result = RoundResult.Win(winner, counts.p1, counts.p2);
                }
            }
            // キャッシュ
            cached = result;
            resolvedOnce = true;
            return cached;
        }

        public void Clear()
        {
            p1AllAfterReveal.Clear();
            p2AllAfterReveal.Clear();
            resolvedOnce = false;
            cached = default;
        }

        // ========== ヘルパ ==========

        private static List<float> FilterInWindow(List<float> src, float start, float end)//ボタンを押していい時間にボタンを押した数のListを返す関数
        {
            // 端点を含む [start, end]
            var dst = new List<float>(src.Count);
            for (int i = 0; i < src.Count; i++)
            {
                float t = src[i];
                if (t >= start && t <= end) dst.Add(t);
            }
            // 念のため時系列順を保証（同フレーム比較用）
            dst.Sort();//dstを時系列順にソートする
            return dst;
        }

        private static bool TryGetReachTime(List<float> timesSorted, int need, out float reachTime)
        {
            if (need <= 0)
            {
                // 不正入力は 1 扱い
                need = 1;
            }

            if (timesSorted.Count >= need)
            {
                // need 本目の押下時刻（0-index なので need-1）
                reachTime = timesSorted[need - 1];
                return true;
            }
            reachTime = float.PositiveInfinity;
            return false;
        }
    }
}
