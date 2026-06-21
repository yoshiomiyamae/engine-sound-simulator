using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// 車両ダイナミクス＋オートマ変速の検証。
    /// アクセル開度だけを与えると、トルク・慣性・空気抵抗から車速→回転数が決まり、
    /// 自動でシフトする。rpm は「状態量」であって入力ではない（PLAN §3）。
    /// </summary>
    public class EngineDynamicsTests
    {
        private const double Dt = 1.0 / 100.0; // 100Hz更新

        private static void Run(EngineDynamics d, double throttle, double seconds, double brake = 0.0)
        {
            int steps = (int)(seconds / Dt);
            for (int i = 0; i < steps; i++) d.Step(throttle, brake, Dt);
        }

        [Test]
        public void Idles_WhenStoppedAndNoThrottle()
        {
            var d = new EngineDynamics();
            Run(d, 0.0, 3.0);
            Assert.That(d.Rpm, Is.EqualTo(d.IdleRpm).Within(50.0));
            Assert.That(d.SpeedMps, Is.LessThan(0.5));
            Assert.That(d.Gear, Is.EqualTo(1));
        }

        [Test]
        public void Accelerates_WithThrottle()
        {
            var d = new EngineDynamics();
            Run(d, 1.0, 5.0);
            Assert.That(d.SpeedMps, Is.GreaterThan(10.0)); // 加速して速度が出る
            Assert.That(d.Gear, Is.GreaterThan(1));        // 何回かシフトアップしている
        }

        [Test]
        public void Upshift_DropsRpm()
        {
            var d = new EngineDynamics();
            int gearBefore = d.Gear;
            // 1速で回転が上がりシフトアップする瞬間を探す
            double prevRpm = d.Rpm;
            for (int i = 0; i < 2000; i++)
            {
                d.Step(1.0, 0.0, Dt);
                if (d.Gear > gearBefore)
                {
                    Assert.That(d.Rpm, Is.LessThan(prevRpm));      // シフトで回転が落ちる
                    Assert.That(d.Rpm, Is.LessThan(d.ShiftUpRpm)); // 変速点より下
                    return;
                }
                prevRpm = d.Rpm;
            }
            Assert.Fail("シフトアップが発生しなかった");
        }

        [Test]
        public void Downshifts_PromptlyWhileCoastingFromHighGear()
        {
            var d = new EngineDynamics();
            Run(d, 1.0, 18.0); // 全開で高いギアまで上げる（フライホイール慣性で時間がかかる）
            int topGear = d.Gear;
            Assert.That(topGear, Is.GreaterThanOrEqualTo(4)); // 高ギアに到達している

            // アクセルオフで惰行 → ちゃんとシフトダウンする
            Run(d, 0.0, 12.0);
            Assert.That(d.Gear, Is.LessThan(topGear));
        }

        [Test]
        public void Decelerates_AndDownshifts_WhenThrottleReleased()
        {
            var d = new EngineDynamics();
            Run(d, 1.0, 4.0);   // まず加速
            int topGear = d.Gear;
            double topSpeed = d.SpeedMps;

            Run(d, 0.0, 30.0);  // アクセルオフで十分に減速

            Assert.That(d.SpeedMps, Is.LessThan(topSpeed));   // 減速した
            Assert.That(d.Gear, Is.EqualTo(1));               // 1速までシフトダウン
            Assert.That(d.Rpm, Is.EqualTo(d.IdleRpm).Within(250.0)); // ほぼアイドルへ
        }

        [Test]
        public void Rpm_StaysWithinIdleAndRedline()
        {
            var d = new EngineDynamics();
            // 全開で長く回しても、惰行に切り替えても範囲内
            for (int i = 0; i < 3000; i++)
            {
                d.Step(1.0, 0.0, Dt);
                Assert.That(d.Rpm, Is.InRange(d.IdleRpm - 1.0, d.RedlineRpm + 1.0));
            }
            for (int i = 0; i < 3000; i++)
            {
                d.Step(0.0, 0.0, Dt);
                Assert.That(d.Rpm, Is.InRange(d.IdleRpm - 1.0, d.RedlineRpm + 1.0));
            }
        }

        [Test]
        public void Accelerates_ThroughCustomSixSpeed()
        {
            var d = new EngineDynamics { GearRatios = new[] { 4.0, 2.6, 1.8, 1.3, 1.0, 0.8 } };
            Run(d, 1.0, 15.0);
            Assert.That(d.Gear, Is.GreaterThan(4));                         // 5・6速まで使える
            Assert.That(d.Gear, Is.LessThanOrEqualTo(6));
            Assert.That(d.Rpm, Is.InRange(d.IdleRpm - 1.0, d.RedlineRpm + 1.0));
        }

        [Test]
        public void HandlesGearCountReducedAtRuntime()
        {
            var d = new EngineDynamics();
            Run(d, 1.0, 8.0);                          // 高ギアまで上げる
            d.GearRatios = new[] { 3.5, 2.0 };         // 2速化（現在ギアが範囲外になり得る）
            Assert.DoesNotThrow(() => Run(d, 1.0, 1.0));
            Assert.That(d.Gear, Is.LessThanOrEqualTo(2));
            Assert.That(d.Gear, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void Braking_DeceleratesFasterThanCoasting()
        {
            var coast = new EngineDynamics();
            var brake = new EngineDynamics();
            Run(coast, 1.0, 5.0); Run(brake, 1.0, 5.0); // 同じだけ加速
            double speedBefore = brake.SpeedMps;

            Run(coast, 0.0, 2.0, brake: 0.0);   // 惰行
            Run(brake, 0.0, 2.0, brake: 1.0);   // フルブレーキ

            Assert.That(brake.SpeedMps, Is.LessThan(coast.SpeedMps)); // ブレーキの方が減速する
            Assert.That(brake.SpeedMps, Is.LessThan(speedBefore));
        }

        [Test]
        public void HardBraking_BringsToStopAndFirstGear()
        {
            var d = new EngineDynamics();
            Run(d, 1.0, 5.0);              // 加速
            Run(d, 0.0, 8.0, brake: 1.0);  // フルブレーキ

            Assert.That(d.SpeedMps, Is.LessThan(1.0));   // ほぼ停止
            Assert.That(d.Gear, Is.EqualTo(1));          // 1速まで落ちる
            Assert.That(d.Rpm, Is.EqualTo(d.IdleRpm).Within(50.0));
        }

        [Test]
        public void Vtec_PullsHarderAboveEngageRpm()
        {
            // 同じギアで高回転まで回した時、VTEC有りの方がトルク上乗せで速く加速する。
            // レッドライン・シフトアップを高めにして VTEC ゾーンを使い切れるようにする。
            EngineDynamics Make(bool vtec) => new EngineDynamics
            {
                RedlineRpm = 8200, ShiftUpRpm = 8000, // 引っ張る
                VtecEnabled = vtec, VtecEngageRpm = 5800, VtecTorqueBoost = 1.25
            };
            var off = Make(false);
            var on = Make(true);
            Run(off, 1.0, 6.0);
            Run(on, 1.0, 6.0);
            Assert.That(on.SpeedMps, Is.GreaterThan(off.SpeedMps)); // VTECで速い
        }

        [Test]
        public void RevLimiter_HoldsRpmAtLimit_NotRedline()
        {
            // レッドラインがレブリミットより十分高くても、燃料カットでレブリミットで頭打ちになる
            EngineDynamics Make(bool limit) => new EngineDynamics
            {
                GearRatios = new[] { 1.5 }, FinalDrive = 5.0, MaxTorque = 500, // 1速のみ・ショート＝確実にリミットへ到達
                RedlineRpm = 9000, ShiftUpRpm = 9000,
                RevLimitEnabled = limit, RevLimitRpm = 6000
            };
            var limited = Make(true);
            var free = Make(false);
            Run(limited, 1.0, 20.0);
            Run(free, 1.0, 20.0);

            Assert.That(limited.Rpm, Is.GreaterThan(5700));        // リミット付近まで上がる
            Assert.That(limited.Rpm, Is.LessThan(6300));           // リミットを超えない
            Assert.That(free.Rpm, Is.GreaterThan(limited.Rpm + 1000)); // 制限なしならもっと上まで回る
        }

        [Test]
        public void HeavierFlywheel_RevsSlower()
        {
            // 同じギア・同じ時間でも、重いフライホイールは吹け上がりが鈍い（回転が上がりにくい）
            EngineDynamics Make(double inertia) => new EngineDynamics
            {
                GearRatios = new[] { 2.0 }, FinalDrive = 4.0, // 単一ギア（変速の影響を排除）
                FlywheelInertia = inertia
            };
            var light = Make(0.05);
            var heavy = Make(0.6);
            Run(light, 1.0, 2.0);
            Run(heavy, 1.0, 2.0);
            Assert.That(light.Rpm, Is.GreaterThan(heavy.Rpm)); // 軽い方が同じ時間で高回転に達する
        }

        [Test]
        public void IsDeterministic()
        {
            var a = new EngineDynamics();
            var b = new EngineDynamics();
            for (int i = 0; i < 500; i++)
            {
                double thr = (i / 50) % 2 == 0 ? 1.0 : 0.0;
                a.Step(thr, 0.0, Dt);
                b.Step(thr, 0.0, Dt);
            }
            Assert.That(a.Rpm, Is.EqualTo(b.Rpm));
            Assert.That(a.SpeedMps, Is.EqualTo(b.SpeedMps));
            Assert.That(a.Gear, Is.EqualTo(b.Gear));
        }
    }
}
