using System;

namespace EngineSim.Core
{
    /// <summary>
    /// ターボのブースト/スプール・ダイナミクス（一次遅れ）。
    /// ブーストは rpm/load から決まる目標値に「遅れて」追従する独立した状態量＝ターボラグ。
    /// 上昇と下降で別々の時定数を持てる（スプールアップは遅く、抜けは速い、など）。
    /// </summary>
    public sealed class ForcedInduction
    {
        private double _boost;

        /// <summary>現在のブースト（正規化）。</summary>
        public double Boost => _boost;

        public void Reset() => _boost = 0.0;

        /// <summary>
        /// 1サンプルぶん、目標ブーストへ一次遅れで近づける。
        /// 係数は Coef(dt, 時定数) で事前計算したものを渡す（毎サンプルの exp を避ける）。
        /// </summary>
        public double Step(double target, double upCoef, double downCoef)
        {
            double c = target > _boost ? upCoef : downCoef;
            _boost += (target - _boost) * c;
            return _boost;
        }

        /// <summary>一次遅れの1サンプル係数 = 1 - exp(-dt/τ)。</summary>
        public static double Coef(double dt, double tauSeconds)
        {
            if (tauSeconds <= 0.0) return 1.0;
            return 1.0 - Math.Exp(-dt / tauSeconds);
        }

        /// <summary>
        /// 目標ブースト = 最大ブースト × 負荷 × 回転数による立ち上がり率。
        /// 閾値未満は0、閾値+立ち上がり幅で最大。
        /// </summary>
        public static double TargetBoost(EngineModel model, double rpm, double load)
        {
            double range = model.TurboSpoolRangeRpm <= 0.0 ? 1.0 : model.TurboSpoolRangeRpm;
            double ramp = EngineMath.Clamp01((rpm - model.TurboThresholdRpm) / range);
            double t = model.TurboMaxBoost * EngineMath.Clamp01(load) * ramp;
            return t < 0.0 ? 0.0 : t;
        }
    }
}
