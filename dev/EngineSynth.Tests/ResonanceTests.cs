using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// 共鳴バンク＆ブライトネス（負荷→明るさ）の統合テスト。
    /// Goertzel で特定周波数のエネルギーを測り、効果が出ていることを確認する。
    /// </summary>
    public class ResonanceTests
    {
        private const int SampleRate = 48000;
        private const double Rpm = 4000.0; // 直4: 点火 133.33Hz → 2000/4000Hz はその倍音

        [Test]
        public void ResonanceBand_BoostsEnergyAtCenterFrequency()
        {
            var withRes = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke, DryMix = 0.2 };
            withRes.Resonances.Add(new ResonanceBand(2000.0, 5.0, 1.0));

            var flat = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke, DryMix = 0.2 };

            double resEnergy = GoertzelMagnitude(Render(withRes, Rpm, 1.0), 2000.0);
            double flatEnergy = GoertzelMagnitude(Render(flat, Rpm, 1.0), 2000.0);

            // 共鳴で中心周波数のエネルギーがはっきり増える
            Assert.That(resEnergy, Is.GreaterThan(flatEnergy * 1.5));
        }

        [Test]
        public void Brightness_HigherLoad_ProducesMoreHighFrequencyEnergy()
        {
            var model = new EngineModel
            {
                Cylinders = 4,
                Stroke = StrokeType.FourStroke,
                PulseAttackSeconds = 0.0, // 高域の振る舞いを測るのでパルス整形の影響を排除
                BrightnessEnabled = true,
                BrightnessMinCutoffHz = 1200.0,
                BrightnessMaxCutoffHz = 9000.0
            };

            double lowLoad = GoertzelMagnitude(Render(model, Rpm, 0.2), 4000.0);
            double highLoad = GoertzelMagnitude(Render(model, Rpm, 0.9), 4000.0);

            // 負荷が高いほどカットオフが上がり、4kHz の高域が通る＝明るくなる
            Assert.That(highLoad, Is.GreaterThan(lowLoad * 1.5));
        }

        [Test]
        public void Output_WithResonanceAndBrightness_StaysWithinRange()
        {
            var model = new EngineModel
            {
                Cylinders = 8,
                Stroke = StrokeType.FourStroke,
                DryMix = 0.15,
                BrightnessEnabled = true
            };
            model.Resonances.Add(new ResonanceBand(120.0, 3.0, 1.2));
            model.Resonances.Add(new ResonanceBand(1800.0, 6.0, 0.8));

            var buffer = Render(model, 3000.0, 1.0);
            foreach (var s in buffer)
            {
                Assert.That(s, Is.InRange(-1.0f, 1.0f));
            }
        }

        // --- helpers ---

        private static float[] Render(EngineModel model, double rpm, double load)
        {
            var synth = new EngineSynth(model, SampleRate);
            var buffer = new float[SampleRate / 2]; // 0.5s
            synth.FillBuffer(rpm, load, buffer);
            return buffer;
        }

        /// <summary>Goertzel 法で buffer 中の指定周波数成分の振幅を測る。</summary>
        private static double GoertzelMagnitude(float[] buffer, double freq)
        {
            double w = 2.0 * Math.PI * freq / SampleRate;
            double coeff = 2.0 * Math.Cos(w);
            double s1 = 0.0, s2 = 0.0;
            for (int i = 0; i < buffer.Length; i++)
            {
                double s0 = buffer[i] + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            double power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
            return Math.Sqrt(Math.Max(0.0, power)) / buffer.Length;
        }
    }
}
