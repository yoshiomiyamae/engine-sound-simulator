using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// ターボのブースト/スプール・ダイナミクス（一次遅れ）の検証。
    /// ブーストは rpm/load から「遅れて」立ち上がる独立した状態量（ターボラグ）。
    /// </summary>
    public class ForcedInductionTests
    {
        private const int SampleRate = 48000;

        [Test]
        public void Boost_RisesTowardTarget_WithFirstOrderLag()
        {
            var fi = new ForcedInduction();
            double dt = 1.0 / SampleRate;
            double up = ForcedInduction.Coef(dt, 0.5);   // 時定数0.5秒
            double down = ForcedInduction.Coef(dt, 0.3);

            double b = 0.0;
            for (int n = 0; n < SampleRate / 2; n++) // 0.5秒＝1時定数ぶん
                b = fi.Step(1.0, up, down);

            // 一次遅れなので1時定数で約63%
            Assert.That(b, Is.EqualTo(1.0 - 1.0 / Math.E).Within(0.01));
        }

        [Test]
        public void Boost_NeverOvershootsTarget()
        {
            var fi = new ForcedInduction();
            double dt = 1.0 / SampleRate;
            double up = ForcedInduction.Coef(dt, 0.2);
            double down = ForcedInduction.Coef(dt, 0.2);

            for (int n = 0; n < SampleRate; n++)
            {
                double b = fi.Step(1.0, up, down);
                Assert.That(b, Is.LessThanOrEqualTo(1.0).And.GreaterThanOrEqualTo(0.0));
            }
            Assert.That(fi.Boost, Is.GreaterThan(0.95)); // 1秒も回せばほぼ最大
        }

        [Test]
        public void ShorterTimeConstant_SpoolsFaster()
        {
            var fast = new ForcedInduction();
            var slow = new ForcedInduction();
            double dt = 1.0 / SampleRate;
            double fastUp = ForcedInduction.Coef(dt, 0.2);
            double slowUp = ForcedInduction.Coef(dt, 1.0);
            double down = ForcedInduction.Coef(dt, 0.3);

            for (int n = 0; n < SampleRate / 5; n++) // 0.2秒後
            {
                fast.Step(1.0, fastUp, down);
                slow.Step(1.0, slowUp, down);
            }
            Assert.That(fast.Boost, Is.GreaterThan(slow.Boost));
        }

        [Test]
        public void TargetBoost_IsZeroBelowThreshold()
        {
            var model = new EngineModel { TurboThresholdRpm = 2500.0, TurboSpoolRangeRpm = 2000.0, TurboMaxBoost = 1.0 };
            Assert.That(ForcedInduction.TargetBoost(model, 1000.0, 1.0), Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void TargetBoost_ReachesMaxAtHighRpmFullLoad()
        {
            var model = new EngineModel { TurboThresholdRpm = 2500.0, TurboSpoolRangeRpm = 2000.0, TurboMaxBoost = 0.9 };
            Assert.That(ForcedInduction.TargetBoost(model, 6000.0, 1.0), Is.EqualTo(0.9).Within(1e-9));
        }

        [Test]
        public void TargetBoost_ScalesWithLoad()
        {
            var model = new EngineModel { TurboThresholdRpm = 2500.0, TurboSpoolRangeRpm = 2000.0, TurboMaxBoost = 1.0 };
            double half = ForcedInduction.TargetBoost(model, 6000.0, 0.5);
            double full = ForcedInduction.TargetBoost(model, 6000.0, 1.0);
            Assert.That(half, Is.LessThan(full));
            Assert.That(half, Is.EqualTo(0.5).Within(1e-9));
        }
    }
}
