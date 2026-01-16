// File: CpuAgent.cs
// Namespace: Hayauchi

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hayauchi
{
    public enum CpuLevel { Amateur, Pro, Legend }//CPUのレベル

    public interface IRandomProvider
    {
        float Value01();                 // [0,1)
        float Range(float min, float max);
        float NextGaussian(float mean, float std);
        int   RangeInt(int minInclusive, int maxInclusive); // 整数一様
    }

    public sealed class DefaultRandomProvider : IRandomProvider
    {
        private bool hasSpare;
        private float spare;

        public float Value01() => UnityEngine.Random.value;
        public float Range(float min, float max) => UnityEngine.Random.Range(min, max);
        public int   RangeInt(int minInclusive, int maxInclusive) => UnityEngine.Random.Range(minInclusive, maxInclusive + 1);

        public float NextGaussian(float mean, float std)
        {
            if (hasSpare) { hasSpare = false; return mean + std * spare; }
            float u, v, s;
            do { u = 2f * Value01() - 1f; v = 2f * Value01() - 1f; s = u*u + v*v; } while (s >= 1f || s == 0f);
            float mul = Mathf.Sqrt(-2f * Mathf.Log(s) / s);
            spare = v * mul; hasSpare = true;
            return mean + std * (u * mul);
        }
    }

    /// <summary>
    /// CPU本体：3レベル（アマチュア/プロ/レジェンド）、時間バケット選択、レジェンドのみフライング。
    /// RoundController.OnPlayerPress をコールバックで叩く。
    /// </summary>
    public sealed class CpuAgent : MonoBehaviour, ICpuAgent
    {
        [Header("Level")]
        [SerializeField] private CpuLevel level = CpuLevel.Amateur;

        [Header("Shot Planning")]
        [Tooltip("連射テンポ（Hz：1秒あたり押下回数）。0.1以上")]
        [Min(0.1f)] [SerializeField] private float pressCadenceHz = 8f;

        [Tooltip("各ショット間隔ゆらぎの標準偏差（秒）。0で無効")]
        [Min(0f)] [SerializeField] private float cadenceJitterStd = 0f;

        [Header("『正解値』＝狙い弾数の決め方（仕様：1..3の範囲で下限/上限をランダム決定→その中から整数ランダム）")]
        [Tooltip("狙い弾数の下限・上限サンプルに使う最小値（含む）")]
        [Range(1, 3)] [SerializeField] private int desiredMinLow  = 1;
        [Tooltip("狙い弾数の下限・上限サンプルに使う最大値（含む）")]
        [Range(1, 3)] [SerializeField] private int desiredMaxHigh = 3;

        [Header("Time Buckets（例: (1..2),(2..3),(3..4) 秒）")]
        [Tooltip("Bucket1（素早い）")]
        [SerializeField] private Vector2 bucket1Sec = new Vector2(1f, 2f);
        [Tooltip("Bucket2（中間）")]
        [SerializeField] private Vector2 bucket2Sec = new Vector2(2f, 3f);
        [Tooltip("Bucket3（遅い）")]
        [SerializeField] private Vector2 bucket3Sec = new Vector2(3f, 4f);

        [Header("Bucket Pick Probabilities（各レベルの選択確率）")]
        [Tooltip("アマチュア：B1,B2,B3 の順（合計1）")]
        [SerializeField] private Vector3 amateurProb = new Vector3(0.10f, 0.10f, 0.80f);
        [Tooltip("プロ：B1,B2,B3 の順（合計1）")]
        [SerializeField] private Vector3 proProb     = new Vector3(0.10f, 0.80f, 0.10f);
        [Tooltip("レジェンド：B1,B2,B3 の順（合計1）")]
        [SerializeField] private Vector3 legendProb  = new Vector3(0.80f, 0.10f, 0.10f);

        [Header("Legend Only: Flying Foul")]
        [Tooltip("レジェンド時にフライング（開示前押下）が発生する確率")]
        [Range(0f, 1f)] [SerializeField] private float foulProbabilityLegend = 0.08f;
        [Tooltip("フライング発生時、Revealよりもどれだけ早く押すか（秒）の範囲")]
        [SerializeField] private Vector2 foulLeadRangeSec = new Vector2(0.02f, 0.15f);

        [Header("Refs / Testability")]
        public IRandomProvider RandomProvider { get; set; } = new DefaultRandomProvider();

        // 実行時状態
        private readonly Queue<float> schedule = new Queue<float>(); // Time.time 基準の絶対時刻
        private Action<PlayerId, float> onPress;
        private bool active;
        private float scheduledWindowStart, scheduledWindowEnd;
        private float plannedRevealTime;

        // ===== ★ ScreenRouter から難易度を変更できる API（追加） =====
        /// <summary>CPUレベル（アマ/プロ/レジェンド）を外部から変更する。</summary>
        public void SetLevel(CpuLevel lv)
        {
            level = lv;
        }

        // ============ ICpuAgent ============
        public void PlanRound(float revealTime, float windowStart, float duration, Action<PlayerId, float> onPressCallback)
        {
            schedule.Clear();
            active = false;

            onPress = onPressCallback;
            plannedRevealTime   = revealTime;
            scheduledWindowStart = windowStart;
            scheduledWindowEnd   = windowStart + Mathf.Max(0f, duration);

            if (pressCadenceHz <= 0f || duration <= 0f) return;

            // ==== 1) レベルに応じて時間バケットを抽選 → バケット内一様で反応時刻（初弾までの待ち時間） ====
            float firstDelay = SampleFirstDelayByLevel();

            // ==== 2) レジェンドのみ、一定確率でフライング ====
            if (level == CpuLevel.Legend && RandomProvider.Value01() < foulProbabilityLegend)
            {
                float lead = Mathf.Clamp(RandomProvider.Range(foulLeadRangeSec.x, foulLeadRangeSec.y), 0.005f, 1.0f);
                float tFly = plannedRevealTime - lead;
                schedule.Enqueue(tFly);        // 先行1発だけ入れる（RC側が反則即終局する）
                active = true;
                return; // フライング狙いでは以降の計画は不要（どうせ反則で即終了）
            }

            // ==== 3) 狙い弾数（＝『正解の値』）を仕様どおりに選ぶ ====
            int low  = RandomProvider.RangeInt(desiredMinLow, desiredMaxHigh);
            int high = RandomProvider.RangeInt(desiredMinLow, desiredMaxHigh);
            if (low > high) (low, high) = (high, low);
            int desiredShots = RandomProvider.RangeInt(low, high);

            // ==== 4) FireWindow 内で押せる上限を計算し、クランプ ====
            float baseInterval = 1f / pressCadenceHz;
            float tFirst = scheduledWindowStart + firstDelay; // 初弾は Window 開始からの遅延
            int maxPossible = 0;
            {
                float t = tFirst;
                while (t <= scheduledWindowEnd - 1e-6f)
                {
                    maxPossible++;
                    t += baseInterval;
                }
            }
            int pressCount = Mathf.Min(desiredShots, Mathf.Max(0, maxPossible));

            // ==== 5) 実スケジュール作成（可視的な“人間味”のために微小ゆらぎを付与可） ====
            for (int i = 0; i < pressCount; i++)
            {
                float t = tFirst + i * baseInterval;
                if (cadenceJitterStd > 0f)
                {
                    // 過度な逆転を避けるため安全マージンを設ける
                    float j = RandomProvider.NextGaussian(0f, cadenceJitterStd);
                    j = Mathf.Clamp(j, -0.25f * baseInterval, 0.25f * baseInterval);
                    t += j;
                }
                if (t >= scheduledWindowStart && t <= scheduledWindowEnd - 1e-6f)
                    schedule.Enqueue(t);
            }

            active = schedule.Count > 0;
        }

        public void BeginRoundWindow(float startTime, float duration, Action<PlayerId, float> onPressCallback)
        {
            // 後方互換：リビール時刻＝ウィンドウ開始、と仮定して単純計画
            PlanRound(revealTime: startTime, windowStart: startTime, duration: duration, onPressCallback);
        }

        public void Cancel()
        {
            schedule.Clear();
            active = false;
            onPress = null;
        }

        private void Update()
        {
            if (!active) return;
            float now = Time.time;

            // 予定を過ぎた分をまとめて発火（低FPSでも取りこぼし無し）
            while (schedule.Count > 0 && now >= schedule.Peek())
            {
                float t = schedule.Dequeue();
                onPress?.Invoke(PlayerId.P2, now);
            }

            if (schedule.Count == 0 || now >= scheduledWindowEnd)
            {
                schedule.Clear();
                active = false;
            }
        }

        // ===== Helpers =====
        private float SampleFirstDelayByLevel()
        {
            Vector2 b1 = bucket1Sec; if (b1.y < b1.x) (b1.x, b1.y) = (b1.y, b1.x);
            Vector2 b2 = bucket2Sec; if (b2.y < b2.x) (b2.x, b2.y) = (b2.y, b2.x);
            Vector2 b3 = bucket3Sec; if (b3.y < b3.x) (b3.x, b3.y) = (b3.y, b3.x);

            Vector3 p = level switch
            {
                CpuLevel.Amateur => NormalizeProb(amateurProb),
                CpuLevel.Pro     => NormalizeProb(proProb),
                CpuLevel.Legend  => NormalizeProb(legendProb),
                _ => new Vector3(0.33f, 0.34f, 0.33f)
            };

            float r = RandomProvider.Value01();
            Vector2 chosen = (r < p.x) ? b1 : (r < p.x + p.y ? b2 : b3);
            chosen.x = Mathf.Max(0f, chosen.x);
            chosen.y = Mathf.Max(chosen.x + 0.001f, chosen.y); // 幅確保

            return RandomProvider.Range(chosen.x, chosen.y);
        }

        private static Vector3 NormalizeProb(Vector3 v)
        {
            float s = Mathf.Max(1e-6f, v.x + v.y + v.z);
            return new Vector3(v.x / s, v.y / s, v.z / s);
        }
    }
}
