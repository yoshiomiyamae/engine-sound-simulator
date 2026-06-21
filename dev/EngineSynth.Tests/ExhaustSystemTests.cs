using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// 排気管共鳴（チューンドパイプ）とマフラー（拡張室ローパス＋ノッチ）の統合テスト。
    /// </summary>
    public class ExhaustSystemTests
    {
        private const int SampleRate = 48000;

        private static float[] Render(EngineModel model, double rpm, double load)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, 12345);
            var buffer = new float[SampleRate / 2];
            synth.FillBuffer(rpm, load, buffer);
            return buffer;
        }

        [Test]
        public void ExhaustResonance_BoostsPipeFundamental()
        {
            // 点火周波数(直4/3600rpm=120Hz)を排気管基音240Hzに合わせ、共鳴の有無で240Hzを比較。
            // 共鳴ゲインで信号が膨らむため、最終クランプで歪まないよう出力ゲインを下げて測る。
            // 排気系の挙動を測るので、パルス整形(アタック)の影響を排除して励起を一定にする
            var plain = new EngineModel { Cylinders = 4, DryMix = 1.0, OutputGain = 0.2, PulseAttackSeconds = 0.0 };
            var resonant = new EngineModel { Cylinders = 4, DryMix = 1.0, OutputGain = 0.2, PulseAttackSeconds = 0.0,
                ExhaustResonanceEnabled = true, ExhaustPipeFundamentalHz = 240.0,
                ExhaustResonanceFeedback = 0.9, ExhaustResonanceMix = 0.6 };

            double on = Goertzel(Render(resonant, 3600.0, 1.0), 240.0);
            double off = Goertzel(Render(plain, 3600.0, 1.0), 240.0);
            Assert.That(on, Is.GreaterThan(off * 1.3));
        }

        [Test]
        public void Muffler_AttenuatesHighFrequencies()
        {
            var bright = new EngineModel { Cylinders = 4, DryMix = 1.0, PulseAttackSeconds = 0.0 };
            var muffled = new EngineModel { Cylinders = 4, DryMix = 1.0, PulseAttackSeconds = 0.0,
                MufflerEnabled = true, MufflerLowpassHz = 1500.0 };

            // 6kHz の高域はマフラー(1.5kHzローパス)で大きく減衰する
            double hi = Goertzel(Render(bright, 4000.0, 1.0), 6000.0);
            double hiMuffled = Goertzel(Render(muffled, 4000.0, 1.0), 6000.0);
            Assert.That(hiMuffled, Is.LessThan(hi * 0.5));
        }

        [Test]
        public void MufflerNotch_RemovesDroneFrequency()
        {
            var withNotch = new EngineModel { Cylinders = 4, DryMix = 1.0, PulseAttackSeconds = 0.0,
                MufflerEnabled = true, MufflerLowpassHz = 8000.0, MufflerNotchHz = 800.0, MufflerNotchQ = 4.0 };
            var noNotch = new EngineModel { Cylinders = 4, DryMix = 1.0, PulseAttackSeconds = 0.0,
                MufflerEnabled = true, MufflerLowpassHz = 8000.0, MufflerNotchHz = 0.0 };

            double notched = Goertzel(Render(withNotch, 4800.0, 1.0), 800.0); // 800Hz=点火基音(160Hz)の5倍音
            double full = Goertzel(Render(noNotch, 4800.0, 1.0), 800.0);
            Assert.That(notched, Is.LessThan(full * 0.5));
        }

        [Test]
        public void FullExhaust_StaysWithinRange()
        {
            var model = new EngineModel { Cylinders = 8, DryMix = 0.2,
                ExhaustResonanceEnabled = true, ExhaustPipeFundamentalHz = 90.0,
                ExhaustResonanceFeedback = 0.92, ExhaustResonanceMix = 0.5,
                MufflerEnabled = true, MufflerLowpassHz = 3500.0, MufflerNotchHz = 250.0,
                BrightnessEnabled = true };
            model.Resonances.Add(new ResonanceBand(110.0, 3.0, 1.0));

            foreach (var s in Render(model, 3000.0, 0.8))
                Assert.That(s, Is.InRange(-1.0f, 1.0f));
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
