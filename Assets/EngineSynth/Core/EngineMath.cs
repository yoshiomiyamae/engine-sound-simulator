using System;

namespace EngineSim.Core
{
    /// <summary>
    /// 合成・物理コード全体で使う小さな数値ユーティリティ。
    /// クランプ・線形補間・一次遅れ係数を一箇所に集約し、各所のインライン重複を無くす。
    /// </summary>
    internal static class EngineMath
    {
        /// <summary>[0,1] にクランプ。</summary>
        public static double Clamp01(double x) => x < 0.0 ? 0.0 : (x > 1.0 ? 1.0 : x);

        /// <summary>[lo,hi] にクランプ。</summary>
        public static double Clamp(double x, double lo, double hi) => x < lo ? lo : (x > hi ? hi : x);

        /// <summary>線形補間 a→b（t は呼び出し側でクランプ済み想定）。</summary>
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>
        /// 1サンプルあたりの指数減衰係数 exp(-1/(τ·fs))。τ秒で 1/e に減衰。
        /// τ·fs は 1 未満にならないよう下限を設ける（高速減衰でのクリック/NaN回避）。
        /// </summary>
        public static double DecayPerSample(double tauSeconds, double sampleRate)
            => Math.Exp(-1.0 / Math.Max(1.0, tauSeconds * sampleRate));
    }
}
