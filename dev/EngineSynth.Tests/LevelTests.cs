using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// 回転数による音量の一貫性。点火周期ベースの減衰でパルスが溶けず、rpm-音量カーブで
    /// 高回転の痩せを補償する。「rpm上げると音が小さくなる」のを防ぐ。
    /// </summary>
    public class LevelTests
    {
        private const int SampleRate = 48000;

        private static double Rms(EngineModel model, double rpm)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, 1);
            var buffer = new float[SampleRate / 2];
            synth.FillBuffer(rpm, 1.0, buffer);
            double sum = 0.0;
            foreach (var s in buffer) sum += (double)s * s;
            return Math.Sqrt(sum / buffer.Length);
        }

        [Test]
        public void Excitation_LevelStaysConsistentAcrossRpm()
        {
            // 素の励起（フィルタ無し）：点火周期ベース減衰なら高回転でも振幅が保たれる
            var m = new EngineModel
            {
                Cylinders = 4,
                DryMix = 1.0,
                BrightnessEnabled = false,
                PulseDecayFraction = 0.35,
                RpmVolumeHighGain = 1.0, // rpm-音量カーブは切って減衰だけを見る
                OutputGain = 0.5
            };
            double lo = Rms(m, 2000.0);
            double hi = Rms(m, 7000.0);
            Assert.That(hi, Is.GreaterThan(lo * 0.6)); // 高回転で激減しない
            Assert.That(hi, Is.LessThan(lo * 1.6));
        }

        [Test]
        public void PeriodRelativeDecay_PreservesLevelBetterThanFixed()
        {
            EngineModel Make(double frac) => new EngineModel
            {
                Cylinders = 4, DryMix = 1.0, BrightnessEnabled = false,
                PulseDecayFraction = frac, RpmVolumeHighGain = 1.0, OutputGain = 0.5
            };
            double ratioPeriod = Rms(Make(0.35), 7000.0) / Rms(Make(0.35), 2000.0);
            double ratioFixed = Rms(Make(0.0), 7000.0) / Rms(Make(0.0), 2000.0);
            Assert.That(ratioPeriod, Is.GreaterThan(ratioFixed)); // 周期ベースの方が高回転で痩せにくい
        }

        [Test]
        public void RpmVolumeCurve_BoostsHighRpm()
        {
            EngineModel Make(double highGain) => new EngineModel
            {
                Cylinders = 4, DryMix = 1.0, BrightnessEnabled = false,
                RpmVolumeLowGain = 1.0, RpmVolumeHighGain = highGain, RpmVolumeRefRpm = 7000.0,
                OutputGain = 0.3
            };
            double flat = Rms(Make(1.0), 7000.0);
            double boosted = Rms(Make(2.0), 7000.0);
            Assert.That(boosted, Is.GreaterThan(flat * 1.5));
        }
    }
}
