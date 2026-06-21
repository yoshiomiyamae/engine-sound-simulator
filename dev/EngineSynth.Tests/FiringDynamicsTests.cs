using System;
using System.Collections.Generic;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// マイルストーン3：不等間隔点火と燃焼ごとのゆらぎ（タイミング/振幅）。
    /// 共鳴を切った素のパルス列で点火の発火位置・振幅を観測し、検証する。
    /// </summary>
    public class FiringDynamicsTests
    {
        private const int SampleRate = 48000;

        private static EngineModel BareModel(int cylinders = 4)
        {
            // 共鳴・ブライトネスを切り、素のパルス列を観測できるようにする
            return new EngineModel
            {
                Cylinders = cylinders,
                Stroke = StrokeType.FourStroke,
                DryMix = 1.0,
                BrightnessEnabled = false
            };
        }

        private static float[] Render(EngineModel model, double rpm, double load, double seconds, int seed = 12345)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, seed);
            var buffer = new float[(int)(seconds * SampleRate)];
            synth.FillBuffer(rpm, load, buffer);
            return buffer;
        }

        /// <summary>パルスのピーク位置を検出する（立ち上がり→ピーク→減衰なので山が1パルス1個）。</summary>
        private static List<int> OnsetIndices(float[] buffer)
        {
            var onsets = new List<int>();
            for (int i = 1; i < buffer.Length - 1; i++)
            {
                if (buffer[i] > 0.3f && buffer[i] >= buffer[i - 1] && buffer[i] > buffer[i + 1])
                    onsets.Add(i);
            }
            return onsets;
        }

        private static List<int> Gaps(List<int> onsets)
        {
            var gaps = new List<int>();
            for (int i = 1; i < onsets.Count; i++) gaps.Add(onsets[i] - onsets[i - 1]);
            return gaps;
        }

        [Test]
        public void EvenFiring_ProducesUniformGaps()
        {
            var model = BareModel(4); // 直4＝等間隔
            var onsets = OnsetIndices(Render(model, 3000.0, 1.0, 1.0));
            var gaps = Gaps(onsets);

            Assert.That(gaps.Count, Is.GreaterThan(10));
            int min = int.MaxValue, max = 0;
            foreach (var g in gaps) { if (g < min) min = g; if (g > max) max = g; }
            // 等間隔なので最大/最小はほぼ同じ
            Assert.That((double)max / min, Is.LessThan(1.1));
        }

        [Test]
        public void UnevenFiringPattern_ProducesAlternatingGaps()
        {
            var model = BareModel(2);
            // Vツイン的な不等間隔：サイクル内の発火位置を 0 と 0.3 に
            model.FiringPattern.Add(0.0);
            model.FiringPattern.Add(0.3);

            var onsets = OnsetIndices(Render(model, 3000.0, 1.0, 1.0));
            var gaps = Gaps(onsets);

            Assert.That(gaps.Count, Is.GreaterThan(10));
            int min = int.MaxValue, max = 0;
            foreach (var g in gaps) { if (g < min) min = g; if (g > max) max = g; }
            // 0.3 と 0.7 の間隔 → 比はおよそ 2.3。明確に不均等になる
            Assert.That((double)max / min, Is.GreaterThan(1.8));
        }

        [Test]
        public void TimingJitter_IncreasesGapVariation()
        {
            var noJitter = BareModel(4);
            var withJitter = BareModel(4);
            withJitter.TimingJitter = 0.15;

            double cvNo = CoefficientOfVariation(Gaps(OnsetIndices(Render(noJitter, 3000.0, 1.0, 1.0))));
            double cvJit = CoefficientOfVariation(Gaps(OnsetIndices(Render(withJitter, 3000.0, 1.0, 1.0))));

            Assert.That(cvNo, Is.LessThan(0.01));      // ゆらぎ無し＝ほぼ一定
            Assert.That(cvJit, Is.GreaterThan(cvNo));  // ゆらぎ有り＝ばらつく
            Assert.That(cvJit, Is.GreaterThan(0.02));
        }

        [Test]
        public void AmplitudeJitter_VariesPulsePeaks()
        {
            var model = BareModel(4);
            model.AmplitudeJitter = 0.25;

            var buffer = Render(model, 3000.0, 1.0, 1.0);
            var onsets = OnsetIndices(buffer);

            var peaks = new List<double>();
            foreach (var i in onsets) peaks.Add(buffer[i]);

            Assert.That(peaks.Count, Is.GreaterThan(10));
            Assert.That(StdDev(peaks), Is.GreaterThan(0.02)); // 振幅がばらつく
        }

        [Test]
        public void SameSeed_ProducesIdenticalOutput()
        {
            var model = BareModel(4);
            model.TimingJitter = 0.1;
            model.AmplitudeJitter = 0.2;

            var a = Render(model, 3000.0, 1.0, 0.5, seed: 777);
            var b = Render(model, 3000.0, 1.0, 0.5, seed: 777);

            Assert.That(a, Is.EqualTo(b)); // 同一シード＝完全再現
        }

        [Test]
        public void DifferentSeed_ProducesDifferentOutput()
        {
            var model = BareModel(4);
            model.TimingJitter = 0.1;
            model.AmplitudeJitter = 0.2;

            var a = Render(model, 3000.0, 1.0, 0.5, seed: 1);
            var b = Render(model, 3000.0, 1.0, 0.5, seed: 2);

            Assert.That(a, Is.Not.EqualTo(b));
        }

        // --- stats helpers ---

        private static double CoefficientOfVariation(List<int> values)
        {
            if (values.Count == 0) return 0.0;
            double mean = 0.0;
            foreach (var v in values) mean += v;
            mean /= values.Count;
            if (mean == 0.0) return 0.0;
            double var = 0.0;
            foreach (var v in values) var += (v - mean) * (v - mean);
            var /= values.Count;
            return Math.Sqrt(var) / mean;
        }

        private static double StdDev(List<double> values)
        {
            if (values.Count == 0) return 0.0;
            double mean = 0.0;
            foreach (var v in values) mean += v;
            mean /= values.Count;
            double var = 0.0;
            foreach (var v in values) var += (v - mean) * (v - mean);
            return Math.Sqrt(var / values.Count);
        }
    }
}
