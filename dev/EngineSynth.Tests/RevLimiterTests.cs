using System.Collections.Generic;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// レブリミッター（燃料カット）。しきい値以上で燃焼を周期的に間引き（失火）、回転が頭打ちで
    /// 「ステップステップ」した音になる。バンはここでは切って失火そのものを検証する。
    /// </summary>
    public class RevLimiterTests
    {
        private const int SampleRate = 48000;

        private static EngineModel BareLimiter(bool enabled) => new EngineModel
        {
            Cylinders = 4,
            DryMix = 1.0,
            BrightnessEnabled = false,
            RevLimitEnabled = enabled,
            RevLimitRpm = 7000.0,
            RevLimitCutRateHz = 18.0,
            RevLimitCutDuty = 0.5,
            RevLimitRpmDrop = 0.2,   // カット中に2割回転が落ちる
            RevLimitCutAmp = 0.55,
            RevLimitBangLevel = 0.0  // エンジン挙動を見るのでバンは切る
        };

        private static float[] Render(EngineModel model, double rpm)
        {
            // 高回転でもパルスが分離できるよう短い減衰で合成
            var synth = new EngineSynth(model, SampleRate, 0.002, 12345);
            var buffer = new float[SampleRate]; // 1秒
            synth.FillBuffer(rpm, 1.0, buffer);
            return buffer;
        }

        private static int CountPulses(float[] buffer)
        {
            int count = 0;
            for (int i = 1; i < buffer.Length - 1; i++)
                if (buffer[i] > 0.2f && buffer[i] >= buffer[i - 1] && buffer[i] > buffer[i + 1]) count++;
            return count;
        }

        private static double Rms(float[] buffer)
        {
            double sum = 0.0;
            foreach (var s in buffer) sum += (double)s * s;
            return System.Math.Sqrt(sum / buffer.Length);
        }

        [Test]
        public void RevLimiter_SagsEffectivePitch_AtLimit()
        {
            // カット中に回転が落ちるので、平均点火周波数（≒パルス数）が下がる＝ピッチが上下に暴れる
            int on = CountPulses(Render(BareLimiter(true), 8000.0));
            int off = CountPulses(Render(BareLimiter(false), 8000.0));
            Assert.That(on, Is.LessThan(off * 0.95)); // 回転が落ちる分、実効点火は減る
            Assert.That(on, Is.GreaterThan(off * 0.6)); // でも消えはしない（無音化は別テストで保証）
        }

        [Test]
        public void RevLimiter_StaysAudible_AtLimit()
        {
            // 完全消音ではない：リミッター作動中もしっかり鳴っている
            double on = Rms(Render(BareLimiter(true), 8000.0));
            double off = Rms(Render(BareLimiter(false), 8000.0));
            Assert.That(on, Is.GreaterThan(off * 0.5)); // 半分以上のエネルギーは残る＝無音にならない
        }

        [Test]
        public void RevLimiter_NoEffect_BelowLimit()
        {
            // しきい値未満（5000rpm）では介入しない
            int on = CountPulses(Render(BareLimiter(true), 5000.0));
            int off = CountPulses(Render(BareLimiter(false), 5000.0));
            Assert.That(on, Is.EqualTo(off));
        }
    }
}
