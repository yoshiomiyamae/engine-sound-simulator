using System;
using NUnit.Framework;
using EngineSim.Core.Dsp;

namespace EngineSim.Tests
{
    /// <summary>
    /// バイカッド共振フィルタ（RBJ クックブック）の検証。
    /// 解析的な周波数応答 MagnitudeResponse と、実際にサイン波を通した時のゲインの両方を確認する。
    /// </summary>
    public class BiquadTests
    {
        private const int SampleRate = 48000;

        // --- 解析的な周波数応答 ---

        [Test]
        public void Bandpass_HasUnityGainAtCenter()
        {
            var bp = Biquad.Bandpass(1000.0, 4.0, SampleRate);
            Assert.That(bp.MagnitudeResponse(1000.0), Is.EqualTo(1.0).Within(0.02));
        }

        [Test]
        public void Bandpass_AttenuatesAwayFromCenter()
        {
            var bp = Biquad.Bandpass(1000.0, 4.0, SampleRate);
            Assert.That(bp.MagnitudeResponse(100.0), Is.LessThan(0.25));
            Assert.That(bp.MagnitudeResponse(8000.0), Is.LessThan(0.25));
        }

        [Test]
        public void Peaking_BoostsCenterByGainDb()
        {
            var pk = Biquad.Peaking(500.0, 2.0, 12.0, SampleRate);
            double expected = Math.Pow(10.0, 12.0 / 20.0); // ≒3.981 (線形)
            Assert.That(pk.MagnitudeResponse(500.0), Is.EqualTo(expected).Within(0.05));
        }

        [Test]
        public void Peaking_LeavesDistantFrequenciesUnaffected()
        {
            var pk = Biquad.Peaking(500.0, 2.0, 12.0, SampleRate);
            Assert.That(pk.MagnitudeResponse(50.0), Is.EqualTo(1.0).Within(0.05));
            Assert.That(pk.MagnitudeResponse(12000.0), Is.EqualTo(1.0).Within(0.1));
        }

        [Test]
        public void Notch_RemovesCenter_PassesElsewhere()
        {
            var notch = Biquad.Notch(1000.0, 4.0, SampleRate);
            Assert.That(notch.MagnitudeResponse(1000.0), Is.LessThan(0.05)); // 中心はほぼ消える
            Assert.That(notch.MagnitudeResponse(200.0), Is.GreaterThan(0.9)); // 遠方は素通り
            Assert.That(notch.MagnitudeResponse(5000.0), Is.GreaterThan(0.9));
        }

        // --- 実際にサイン波を通した時のゲイン（Process の状態機械も検証）---

        [Test]
        public void Bandpass_ProcessSine_GainMatchesMagnitudeResponse()
        {
            var bp = Biquad.Bandpass(1000.0, 4.0, SampleRate);

            double atCenter = ProcessSineGain(Biquad.Bandpass(1000.0, 4.0, SampleRate), 1000.0);
            double offCenter = ProcessSineGain(Biquad.Bandpass(1000.0, 4.0, SampleRate), 200.0);

            Assert.That(atCenter, Is.EqualTo(bp.MagnitudeResponse(1000.0)).Within(0.05));
            Assert.That(offCenter, Is.EqualTo(bp.MagnitudeResponse(200.0)).Within(0.05));
            Assert.That(offCenter, Is.LessThan(atCenter)); // 中心の方が通る
        }

        [Test]
        public void Process_StaysFinite()
        {
            var bp = Biquad.Bandpass(1000.0, 8.0, SampleRate);
            for (int n = 0; n < SampleRate; n++)
            {
                double x = Math.Sin(2.0 * Math.PI * 1000.0 * n / SampleRate);
                float y = bp.Process((float)x);
                Assert.That(float.IsFinite(y), Is.True);
            }
        }

        /// <summary>サイン波(振幅1)を通し、ウォームアップ後の RMS ゲインを返す。</summary>
        private static double ProcessSineGain(Biquad filter, double freq)
        {
            const int warmup = 8000;
            const int measure = 16000;
            double sumSq = 0.0;
            for (int n = 0; n < warmup + measure; n++)
            {
                double x = Math.Sin(2.0 * Math.PI * freq * n / SampleRate);
                float y = filter.Process((float)x);
                if (n >= warmup) sumSq += (double)y * y;
            }
            double outRms = Math.Sqrt(sumSq / measure);
            double inRms = 1.0 / Math.Sqrt(2.0); // 振幅1サイン波のRMS
            return outRms / inRms;
        }
    }
}
