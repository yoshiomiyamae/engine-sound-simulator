using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// 点火（基本）周波数の理論式を固めるテスト。
    ///   4ストローク: f = (rpm / 60) * (気筒数 / 2)
    ///   2ストローク: f = (rpm / 60) * 気筒数
    /// これがシミュレーション全体のピッチの土台になる。
    /// </summary>
    public class FiringFrequencyTests
    {
        [Test]
        public void InlineFour_FourStroke_At3000Rpm_Is100Hz()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            Assert.That(model.FiringFrequencyHz(3000.0), Is.EqualTo(100.0).Within(1e-9));
        }

        [Test]
        public void V8_FourStroke_At6000Rpm_Is400Hz()
        {
            var model = new EngineModel { Cylinders = 8, Stroke = StrokeType.FourStroke };
            Assert.That(model.FiringFrequencyHz(6000.0), Is.EqualTo(400.0).Within(1e-9));
        }

        [Test]
        public void SingleCylinder_TwoStroke_At6000Rpm_Is100Hz()
        {
            // 2ストロークは毎回転燃焼するので、同回転なら4ストロークの倍の点火周波数になる
            var model = new EngineModel { Cylinders = 1, Stroke = StrokeType.TwoStroke };
            Assert.That(model.FiringFrequencyHz(6000.0), Is.EqualTo(100.0).Within(1e-9));
        }

        [Test]
        public void Idle_InlineFour_At800Rpm_IsAbout26_67Hz()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            Assert.That(model.FiringFrequencyHz(800.0), Is.EqualTo(800.0 / 60.0 * 2.0).Within(1e-9));
        }

        [Test]
        public void ZeroRpm_IsZeroHz()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            Assert.That(model.FiringFrequencyHz(0.0), Is.EqualTo(0.0).Within(1e-12));
        }
    }
}
