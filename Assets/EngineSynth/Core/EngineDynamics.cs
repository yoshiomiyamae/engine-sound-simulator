using System;

namespace EngineSim.Core
{
    /// <summary>
    /// 簡易車両ダイナミクス＋オートマ変速。
    /// アクセル開度(0..1)だけを入力に、エンジントルク・駆動系・空気抵抗・車両慣性から
    /// 車速を積分し、ギア比から回転数を導出する。回転数は「結果の状態量」。
    /// シミュレーターGUIで「アクセルだけ動かして運転感覚で試聴」するために使う（音響モデルとは別レイヤ）。
    /// 純粋C#・乱数なし＝決定論的。
    /// </summary>
    public sealed class EngineDynamics
    {
        // --- 設定（一般的な乗用車のそれっぽい既定値。必要なら調整）---
        public double IdleRpm = 900.0;
        public double RedlineRpm = 6500.0;
        public double MaxTorque = 200.0;            // [Nm]
        public double PeakTorqueRpm = 4000.0;
        public double EngineBrakingTorque = 110.0;  // [Nm] アクセルオフ時のエンジンブレーキ(レッドラインで最大)
        public double[] GearRatios = { 3.5, 2.1, 1.4, 1.0, 0.8 };
        public double FinalDrive = 3.9;
        public double DriveEfficiency = 0.9;
        public double ShiftUpRpm = 6000.0;
        public double ShiftDownRpm = 2200.0;        // 踏んでいる時のダウンシフト（ラグを避け緩め）
        public double CoastDownshiftRpm = 3700.0;   // アクセルオフ時のダウンシフト（高め＝エンジンブレーキでこまめに落とす）
        public double CoastThrottle = 0.15;         // これ未満を「アクセルオフ（惰行）」とみなす
        public double ShiftCooldownSeconds = 0.6;
        public double Mass = 1200.0;                // [kg]
        public double DragCoefficient = 0.55;       // [N/(m/s)^2] 高速の頭打ち＆惰行減速を機敏に
        public double RollingResistance = 250.0;    // [N]
        public double WheelRadius = 0.3;            // [m]
        public double MaxBrakeForce = 9000.0;       // [N] フットブレーキ全踏みの制動力(約0.76g相当)
        public double FlywheelInertia = 0.15;       // [kg·m^2] エンジン+フライホイールの回転慣性。重いほど吹け上がりが鈍い

        // VTEC（高回転で凶暴カム＝トルクが盛り上がる第二の山）
        public bool VtecEnabled = false;
        public double VtecEngageRpm = 5800.0;
        public double VtecTorqueBoost = 1.18;        // しきい値以上でのトルク倍率

        // レブリミッター（燃料カットで回転を頭打ちにする。音モデルの RevLimitRpm と揃える）
        public bool RevLimitEnabled = false;
        public double RevLimitRpm = 7000.0;

        // --- 状態 ---
        public double Rpm { get; private set; }
        public int Gear { get; private set; } = 1;
        public double SpeedMps { get; private set; }
        public double SpeedKmh => SpeedMps * 3.6;

        private double _shiftCooldown;

        public EngineDynamics()
        {
            Rpm = IdleRpm;
        }

        public void Reset()
        {
            Rpm = IdleRpm;
            Gear = 1;
            SpeedMps = 0.0;
            _shiftCooldown = 0.0;
        }

        private double TotalRatio(int gear) => GearRatios[gear - 1] * FinalDrive;

        private double RpmFromSpeed(double v, int gear)
            => v / WheelRadius * TotalRatio(gear) * 60.0 / (2.0 * Math.PI);

        private double SpeedFromRpm(double rpm, int gear)
            => rpm * (2.0 * Math.PI / 60.0) * WheelRadius / TotalRatio(gear);

        /// <summary>回転数に対する正規化トルク係数（PeakTorqueRpmで最大の山なり）。</summary>
        private double TorqueShape(double rpm)
        {
            double span = Math.Max(1.0, RedlineRpm - IdleRpm);
            double x = (rpm - PeakTorqueRpm) / span;
            return EngineMath.Clamp(1.0 - 1.2 * x * x, 0.3, 1.0);
        }

        /// <param name="throttle">アクセル開度 [0,1]。</param>
        /// <param name="brake">ブレーキ踏力 [0,1]。</param>
        /// <param name="dt">時間刻み[秒]。</param>
        public void Step(double throttle, double brake, double dt)
        {
            if (dt <= 0.0) return;
            throttle = EngineMath.Clamp01(throttle);
            brake = EngineMath.Clamp01(brake);

            // ギア段数が実行中に変更されても安全なように範囲内へ
            if (Gear > GearRatios.Length) Gear = GearRatios.Length;
            if (Gear < 1) Gear = 1;

            double ratio = TotalRatio(Gear);

            // エンジン正味トルク：駆動 − エンジンブレーキ
            double drive = MaxTorque * TorqueShape(Rpm) * throttle;
            if (VtecEnabled && Rpm >= VtecEngageRpm) drive *= VtecTorqueBoost; // VTECゾーンの上乗せ
            if (RevLimitEnabled && Rpm >= RevLimitRpm) drive = 0.0; // 燃料カット：これ以上回さない（頭打ち）
            double braking = EngineBrakingTorque * (Rpm / RedlineRpm) * (1.0 - throttle);
            double netTorque = drive - braking;

            // 駆動力 −（走行抵抗 ＋ フットブレーキ）
            double force = netTorque * ratio * DriveEfficiency / WheelRadius;
            double resist = DragCoefficient * SpeedMps * SpeedMps + RollingResistance + brake * MaxBrakeForce;

            // エンジン回転慣性（フライホイール）はギア比の二乗で車輪側に反映され、有効質量に上乗せされる
            double reflectedInertia = FlywheelInertia * ratio * ratio / (WheelRadius * WheelRadius);
            double effectiveMass = Mass + reflectedInertia;
            double accel = (force - resist) / effectiveMass;

            SpeedMps += accel * dt;
            if (SpeedMps < 0.0) SpeedMps = 0.0;

            // 速度＆ギアから回転数を導出（アイドル下限・レッドライン上限）
            double rpm = RpmFromSpeed(SpeedMps, Gear);
            if (rpm < IdleRpm) rpm = IdleRpm;
            if (rpm > RedlineRpm)
            {
                rpm = RedlineRpm;
                SpeedMps = SpeedFromRpm(RedlineRpm, Gear); // レブリミッターで頭打ち
            }
            Rpm = rpm;

            // オートマ変速（ヒステリシス＋クールダウンでハンチング防止）
            if (_shiftCooldown > 0.0) _shiftCooldown -= dt;
            if (_shiftCooldown <= 0.0)
            {
                // アクセルオフ（惰行）ならダウンシフト閾値を上げ、エンジンブレーキでこまめに落とす
                double downRpm = throttle < CoastThrottle ? CoastDownshiftRpm : ShiftDownRpm;
                if (Rpm > ShiftUpRpm && Gear < GearRatios.Length)
                {
                    Gear++;
                    _shiftCooldown = ShiftCooldownSeconds;
                    Rpm = ClampRpm(RpmFromSpeed(SpeedMps, Gear));
                }
                else if (Rpm < downRpm && Gear > 1)
                {
                    Gear--;
                    _shiftCooldown = ShiftCooldownSeconds;
                    Rpm = ClampRpm(RpmFromSpeed(SpeedMps, Gear));
                }
            }
        }

        private double ClampRpm(double rpm) => EngineMath.Clamp(rpm, IdleRpm, RedlineRpm);
    }
}
