using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// サチュレーション（非線形歪み）が倍音を生成することを確認する。
    /// </summary>
    public class SaturationTests
    {
        private const int SampleRate = 48000;

        // 共鳴で滑らかな振動になった信号に歪みをかけると倍音が生成される（実プリセットの状況）
        private static EngineModel Model(bool sat)
        {
            var m = new EngineModel
            {
                Cylinders = 4,
                DryMix = 0.2,
                PulseAttackSeconds = 0.0,
                BrightnessEnabled = false,
                SaturationEnabled = sat,
                SaturationDrive = 3.0,
                SaturationMix = 1.0,
                OutputGain = 0.5
            };
            m.Resonances.Add(new ResonanceBand(800.0, 3.0, 1.0));
            return m;
        }

        private static float[] Render(EngineModel model, double rpm)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, 12345);
            var buffer = new float[SampleRate / 2];
            synth.FillBuffer(rpm, 1.0, buffer);
            return buffer;
        }

        [Test]
        public void Saturation_GeneratesHarmonicsOfResonance()
        {
            // 800Hz共鳴の3倍音(2400Hz)に、歪みで新たなエネルギーが生まれる
            double on = Goertzel(Render(Model(true), 3000.0), 2400.0);
            double off = Goertzel(Render(Model(false), 3000.0), 2400.0);
            Assert.That(on, Is.GreaterThan(off * 1.3));
        }

        [Test]
        public void Saturation_MixZero_IsBypass()
        {
            // ミックス0なら歪みは効かない（原音のまま）
            var dry = Model(false);
            var wetButZero = Model(true); wetButZero.SaturationMix = 0.0;
            Assert.That(Render(wetButZero, 3000.0), Is.EqualTo(Render(dry, 3000.0)));
        }

        private static double Goertzel(float[] buffer, double freq)
        {
            double w = 2.0 * Math.PI * freq / SampleRate;
            double coeff = 2.0 * Math.Cos(w);
            double s1 = 0.0, s2 = 0.0;
            for (int i = 0; i < buffer.Length; i++)
            {
                double s0 = buffer[i] + coeff * s1 - s2;
                s2 = s1; s1 = s0;
            }
            return Math.Sqrt(Math.Max(0.0, s1 * s1 + s2 * s2 - coeff * s1 * s2)) / buffer.Length;
        }
    }
}
