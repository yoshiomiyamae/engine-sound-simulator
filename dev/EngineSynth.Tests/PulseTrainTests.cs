using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// 最小コア：位相アキュムレータ＋点火パルス列。
    /// 与えた rpm に対し、1秒間のバッファ中の点火回数が点火周波数に一致することを確認する。
    /// （各点火でエンベロープが 1.0 にリセットされ、その後減衰する＝立ち上がりエッジを数える）
    /// </summary>
    public class PulseTrainTests
    {
        private const int SampleRate = 48000;

        private static int CountPulses(float[] buffer)
        {
            // DCブロック後は信号がゼロ中心なので、点火＝局所ピーク（山）を数える。
            int count = 0;
            for (int i = 1; i < buffer.Length - 1; i++)
            {
                if (buffer[i] > 0.3f && buffer[i] >= buffer[i - 1] && buffer[i] > buffer[i + 1]) count++;
            }
            return count;
        }

        [Test]
        public void InlineFour_At3000Rpm_Produces100PulsesPerSecond()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            var synth = new EngineSynth(model, SampleRate);
            var buffer = new float[SampleRate]; // 1秒
            synth.FillBuffer(3000.0, 1.0, buffer);

            // 点火周波数 100Hz → 約100発
            Assert.That(CountPulses(buffer), Is.EqualTo(100).Within(1));
        }

        [Test]
        public void InlineFour_At1200Rpm_Produces40PulsesPerSecond()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            var synth = new EngineSynth(model, SampleRate);
            var buffer = new float[SampleRate];
            synth.FillBuffer(1200.0, 1.0, buffer); // (1200/60)*2 = 40Hz

            Assert.That(CountPulses(buffer), Is.EqualTo(40).Within(1));
        }

        [Test]
        public void ZeroRpm_ProducesSilence()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            var synth = new EngineSynth(model, SampleRate);
            var buffer = new float[SampleRate];
            synth.FillBuffer(0.0, 1.0, buffer);

            Assert.That(CountPulses(buffer), Is.EqualTo(0));
        }

        [Test]
        public void Output_StaysWithinNormalizedRange()
        {
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            var synth = new EngineSynth(model, SampleRate);
            var buffer = new float[SampleRate];
            synth.FillBuffer(3000.0, 1.0, buffer);

            foreach (var s in buffer)
            {
                Assert.That(s, Is.InRange(-1.0f, 1.0f));
            }
        }

        [Test]
        public void FillBuffer_IsContinuousAcrossCalls()
        {
            // 連続するバッファ呼び出しで位相が引き継がれること（境界で点火が飛んだり重複しない）。
            var model = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            var synth = new EngineSynth(model, SampleRate);

            var half1 = new float[SampleRate / 2];
            var half2 = new float[SampleRate / 2];
            synth.FillBuffer(3000.0, 1.0, half1);
            synth.FillBuffer(3000.0, 1.0, half2);

            int total = CountPulses(half1) + CountPulses(half2);
            Assert.That(total, Is.EqualTo(100).Within(1));
        }
    }
}
