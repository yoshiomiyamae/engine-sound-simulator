using System;
using NUnit.Framework;
using EngineSim.Core.Dsp;

namespace EngineSim.Tests
{
    /// <summary>
    /// 排気管の定在波共鳴（フィードバック・コム＝チューンドパイプ）の検証。
    /// 基音 fs/D とその倍音に共鳴ピークが立ち、間の周波数は通さない。
    /// </summary>
    public class ExhaustWaveguideTests
    {
        private const int SampleRate = 48000;

        [Test]
        public void Resonates_AtFundamentalAndHarmonics()
        {
            var wg = new ExhaustWaveguide(SampleRate, 200.0, 0.9, 4000.0);
            var outp = ProcessNoise(wg, SampleRate, seed: 42);

            double fund = Goertzel(outp, 200.0);   // 基音
            double harm = Goertzel(outp, 400.0);    // 2倍音
            double between = Goertzel(outp, 300.0); // 共鳴の谷

            Assert.That(fund, Is.GreaterThan(between * 1.5));
            Assert.That(harm, Is.GreaterThan(between * 1.5));
        }

        [Test]
        public void HigherFeedback_ResonatesStronger()
        {
            var weak = ProcessNoise(new ExhaustWaveguide(SampleRate, 200.0, 0.6, 4000.0), SampleRate, 7);
            var strong = ProcessNoise(new ExhaustWaveguide(SampleRate, 200.0, 0.95, 4000.0), SampleRate, 7);

            Assert.That(Goertzel(strong, 200.0), Is.GreaterThan(Goertzel(weak, 200.0)));
        }

        [Test]
        public void StaysFinite_AtHighFeedback()
        {
            var wg = new ExhaustWaveguide(SampleRate, 120.0, 0.97, 3000.0);
            var rng = new Rng(1);
            for (int n = 0; n < SampleRate * 2; n++)
            {
                float y = wg.Process((float)(rng.NextDouble() * 2.0 - 1.0));
                Assert.That(float.IsFinite(y), Is.True);
            }
        }

        private static float[] ProcessNoise(ExhaustWaveguide wg, int count, int seed)
        {
            var rng = new Rng(seed);
            var outp = new float[count];
            for (int n = 0; n < count; n++)
                outp[n] = wg.Process((float)(rng.NextDouble() * 2.0 - 1.0));
            return outp;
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
