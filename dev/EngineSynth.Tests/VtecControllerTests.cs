using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// VTEC（カム切替）の状態機械。しきい値で「凶暴カム」に切り替わり、ヒステリシスで
    /// 境界でのバタつきを防ぐ。aggression は 0→1 を滑らかに行き来する（音色クロスフェード用）。
    /// </summary>
    public class VtecControllerTests
    {
        // engage 5800 / disengage 5500 / smoothCoef=1 で即時反映
        private const double Engage = 5800.0;
        private const double Disengage = 5500.0;

        [Test]
        public void Engages_AtOrAboveEngageRpm()
        {
            var v = new VtecController();
            v.Update(5800.0, Engage, Disengage, 1.0);
            Assert.That(v.Engaged, Is.True);
            Assert.That(v.Aggression, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void StaysDisengaged_BelowEngageRpm()
        {
            var v = new VtecController();
            v.Update(5600.0, Engage, Disengage, 1.0); // 5800未満
            Assert.That(v.Engaged, Is.False);
            Assert.That(v.Aggression, Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void Hysteresis_StaysEngagedBetweenThresholds()
        {
            var v = new VtecController();
            v.Update(6000.0, Engage, Disengage, 1.0); // 入る
            v.Update(5600.0, Engage, Disengage, 1.0); // disengage(5500)とengage(5800)の間 → 維持
            Assert.That(v.Engaged, Is.True);
        }

        [Test]
        public void Disengages_AtOrBelowDisengageRpm()
        {
            var v = new VtecController();
            v.Update(6000.0, Engage, Disengage, 1.0);
            v.Update(5500.0, Engage, Disengage, 1.0); // 5500以下 → 抜ける
            Assert.That(v.Engaged, Is.False);
        }

        [Test]
        public void Aggression_RampsSmoothlyTowardOne()
        {
            var v = new VtecController();
            v.Update(6000.0, Engage, Disengage, 0.1); // smoothCoef 0.1
            double a1 = v.Aggression;
            Assert.That(a1, Is.GreaterThan(0.0).And.LessThan(1.0)); // 一気に1にならない
            for (int i = 0; i < 200; i++) v.Update(6000.0, Engage, Disengage, 0.1);
            Assert.That(v.Aggression, Is.EqualTo(1.0).Within(0.01)); // やがて1へ
        }
    }
}
