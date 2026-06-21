using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// ターボ（ブースト連動ホイッスル）とオーバーラン（アクセルオフのパン音）の統合テスト。
    /// </summary>
    public class TurboAndOverrunTests
    {
        private const int SampleRate = 48000;
        private const double WhistleHz = 5000.0;

        private static EngineModel TurboModel(bool enabled)
        {
            var m = new EngineModel
            {
                Cylinders = 4,
                Stroke = StrokeType.FourStroke,
                DryMix = 1.0,
                TurboEnabled = enabled,
                TurboMaxBoost = 1.0,
                TurboThresholdRpm = 2000.0,
                TurboSpoolRangeRpm = 2000.0,
                TurboSpoolUpSeconds = 0.05, // テスト用に速くスプール
                TurboSpoolDownSeconds = 0.05,
                TurboWhistleMinHz = 1500.0,
                TurboWhistleMaxHz = WhistleHz,
                TurboWhistleRefRpm = 5000.0, // rpm5000 で最高音程＝WhistleHz になるよう合わせる
                TurboWhistleLevel = 0.3
            };
            return m;
        }

        private static EngineModel WastegateModel(double flutterLevel) => new EngineModel
        {
            Cylinders = 4,
            DryMix = 1.0,
            TurboEnabled = true,
            TurboMaxBoost = 1.0,
            TurboThresholdRpm = 2000.0,
            TurboSpoolRangeRpm = 2000.0,
            TurboSpoolUpSeconds = 0.05,
            TurboSpoolDownSeconds = 0.05,
            TurboWhistleLevel = 0.0,    // ウェイストゲート単独を見るため他のターボ音は切る
            TurboInductionLevel = 0.0,
            WastegateFlutterLevel = flutterLevel,
            WastegateThreshold = 0.85
        };

        [Test]
        public void RevLimiter_ModulatesTurbineDrive()
        {
            // 燃料カットで燃焼が減るとタービン駆動が落ちる → カットが深い(CutAmp小)ほどホイッスルが小さくなる
            EngineModel Make(double cutAmp)
            {
                var m = TurboModel(true);
                m.TurboWhistleRefRpm = 6000.0; // rpm6000 で最高音程(=WhistleHz)
                m.RevLimitEnabled = true; m.RevLimitRpm = 5000.0; m.RevLimitCutRateHz = 25.0;
                m.RevLimitCutAmp = cutAmp; m.RevLimitBangLevel = 0.0;
                return m;
            }
            double weakCut = Goertzel(Render(Make(1.0), 6000.0, 1.0, 0.6), WhistleHz); // カットでも燃焼そのまま
            double hardCut = Goertzel(Render(Make(0.2), 6000.0, 1.0, 0.6), WhistleHz); // 燃焼が大きく減る
            Assert.That(hardCut, Is.LessThan(weakCut * 0.85));
        }

        [Test]
        public void Wastegate_FluttersAtHighBoost()
        {
            // 高回転・全開でブーストが上限に張り付く → ウェイストゲートが規制してフラッター
            double e = Rms(Difference(
                Render(WastegateModel(0.4), 6000.0, 1.0, 0.5),
                Render(WastegateModel(0.0), 6000.0, 1.0, 0.5)));
            Assert.That(e, Is.GreaterThan(0.02));
        }

        private static EngineModel BlowOffModel(double level) => new EngineModel
        {
            Cylinders = 4,
            DryMix = 1.0,
            TurboEnabled = true,
            TurboMaxBoost = 1.0,
            TurboThresholdRpm = 2000.0,
            TurboSpoolRangeRpm = 2000.0,
            TurboSpoolUpSeconds = 0.05,
            TurboSpoolDownSeconds = 0.5,   // 抜けても少しブーストが残る
            TurboWhistleLevel = 0.0,       // ブローオフ単独を見る
            TurboInductionLevel = 0.0,
            BlowOffLevel = level,
            BlowOffMinBoost = 0.2,
            BlowOffLiftThreshold = 0.2
        };

        /// <summary>ブースト後にアクセルを全閉する（ブローオフ発動）2区間を合成。</summary>
        private static float[] RenderLiftOff(EngineModel model, double rpm)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, 12345);
            var spool = new float[SampleRate / 4];
            var lift = new float[SampleRate / 2];
            synth.FillBuffer(rpm, 1.0, spool); // 全開でスプール
            synth.FillBuffer(rpm, 0.0, lift);  // 全閉 → ブローオフ
            var outp = new float[spool.Length + lift.Length];
            Array.Copy(spool, 0, outp, 0, spool.Length);
            Array.Copy(lift, 0, outp, spool.Length, lift.Length);
            return outp;
        }

        [Test]
        public void BlowOff_Whooshes_OnLiftOffWhileBoosted()
        {
            // ブースト中にアクセルオフ → 「コー」と抜ける
            double e = Rms(Difference(RenderLiftOff(BlowOffModel(0.5), 5000.0),
                                      RenderLiftOff(BlowOffModel(0.0), 5000.0)));
            Assert.That(e, Is.GreaterThan(0.01));
        }

        [Test]
        public void BlowOff_SilentWhenNotBoosted()
        {
            // ブーストが立っていない低回転ではアクセルオフしても抜けない
            double e = Rms(Difference(RenderLiftOff(BlowOffModel(0.5), 1000.0),
                                      RenderLiftOff(BlowOffModel(0.0), 1000.0)));
            Assert.That(e, Is.LessThan(1e-9));
        }

        [Test]
        public void Wastegate_SilentAtLowBoost()
        {
            // ブーストが立たない低回転ではウェイストゲートは鳴らない
            double e = Rms(Difference(
                Render(WastegateModel(0.4), 1000.0, 1.0, 0.5),
                Render(WastegateModel(0.0), 1000.0, 1.0, 0.5)));
            Assert.That(e, Is.LessThan(1e-9));
        }

        private static float[] Render(EngineModel model, double rpm, double load, double seconds, int seed = 12345)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, seed);
            var buffer = new float[(int)(seconds * SampleRate)];
            synth.FillBuffer(rpm, load, buffer);
            return buffer;
        }

        [Test]
        public void Turbo_AddsWhistleEnergy_WhenSpooled()
        {
            double on = Goertzel(Render(TurboModel(true), 5000.0, 1.0, 0.5), WhistleHz);
            double off = Goertzel(Render(TurboModel(false), 5000.0, 1.0, 0.5), WhistleHz);
            Assert.That(on, Is.GreaterThan(off * 3.0));
        }

        [Test]
        public void Turbo_IsSilent_BelowSpoolThreshold()
        {
            // 同じターボ有効モデルでも、閾値以下の低回転ではブーストが立たずホイッスルが出ない
            double spooled = Goertzel(Render(TurboModel(true), 5000.0, 1.0, 0.5), WhistleHz);
            double notSpooled = Goertzel(Render(TurboModel(true), 1000.0, 1.0, 0.5), WhistleHz);
            Assert.That(spooled, Is.GreaterThan(notSpooled * 3.0));
        }

        private static EngineModel OverrunModel(double popLevel) => new EngineModel
        {
            Cylinders = 4,
            DryMix = 1.0,
            OverrunPopLevel = popLevel,
            OverrunMinRpm = 2500.0,
            OverrunLoadThreshold = 0.2
        };

        [Test]
        public void Overrun_ProducesPops_WhenDeceleratingWithClosedThrottle()
        {
            // 減速中（rpm 6000→3000）＆アクセルオフ → パン音が乗る
            double popEnergy = Rms(Difference(
                RenderSweep(OverrunModel(0.5), 6000.0, 3000.0, 0.05, 0.5),
                RenderSweep(OverrunModel(0.0), 6000.0, 3000.0, 0.05, 0.5)));
            Assert.That(popEnergy, Is.GreaterThan(0.005));
        }

        [Test]
        public void Overrun_Pop_HasLowMidBody_NotFlatHiss()
        {
            // パン音は共鳴フィルタで胴を持つ → トーン帯域(250Hz)のエネルギーが高域(5000Hz)より大きい
            var pops = new EngineModel { Cylinders = 4, DryMix = 0.0, OverrunPopLevel = 0.6,
                OverrunMinRpm = 2500.0, OverrunLoadThreshold = 0.2, OverrunRequiresDeceleration = false,
                OverrunPopToneHz = 250.0, OverrunPopQ = 0.8, OverrunPopsPerSecond = 30.0 };
            // DryMix 0 でエンジン音を消し、パン音だけを観測
            var buf = RenderSweep(pops, 5000.0, 5000.0, 0.05, 0.5);
            double body = Goertzel(buf, 250.0);
            double hiss = Goertzel(buf, 5000.0);
            Assert.That(body, Is.GreaterThan(hiss * 2.0));
        }

        [Test]
        public void Overrun_IsGatedOff_WhenThrottleOpen()
        {
            // 減速していてもアクセル開ならパン音は出ない
            double popEnergy = Rms(Difference(
                RenderSweep(OverrunModel(0.5), 6000.0, 3000.0, 0.8, 0.5),
                RenderSweep(OverrunModel(0.0), 6000.0, 3000.0, 0.8, 0.5)));
            Assert.That(popEnergy, Is.LessThan(1e-6));
        }

        [Test]
        public void Overrun_IsGatedOff_WhenRpmHeldSteady()
        {
            // 岡部が見つけたケース：アクセル全閉でも回転一定（＝減速していない）なら鳴らない
            double popEnergy = Rms(Difference(
                RenderSweep(OverrunModel(0.5), 5000.0, 5000.0, 0.05, 0.5),
                RenderSweep(OverrunModel(0.0), 5000.0, 5000.0, 0.05, 0.5)));
            Assert.That(popEnergy, Is.LessThan(1e-6));
        }

        [Test]
        public void Overrun_CrackleMode_PopsAtSteadyRpm_WhenDecelNotRequired()
        {
            // 減速要件を外せば、全閉＆高回転で回転一定でもクラックルが鳴る（排気クラックル向け）
            var pops = OverrunModel(0.5); pops.OverrunRequiresDeceleration = false;
            var noPops = OverrunModel(0.0); noPops.OverrunRequiresDeceleration = false;

            double popEnergy = Rms(Difference(
                RenderSweep(pops, 5000.0, 5000.0, 0.05, 0.5),
                RenderSweep(noPops, 5000.0, 5000.0, 0.05, 0.5)));
            Assert.That(popEnergy, Is.GreaterThan(0.005));
        }

        // --- helpers ---

        /// <summary>rpm を変化させながらブロック単位で合成する（FillBuffer をまたいだ減速を再現）。</summary>
        private static float[] RenderSweep(EngineModel model, double rpm0, double rpm1, double load, double seconds, int seed = 12345)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, seed);
            int total = (int)(seconds * SampleRate);
            const int block = 1024;
            var outp = new float[total];
            int done = 0;
            while (done < total)
            {
                int n = Math.Min(block, total - done);
                double t = total <= 1 ? 0.0 : (done + n * 0.5) / (double)total;
                double rpm = rpm0 + (rpm1 - rpm0) * t;
                var buf = new float[n];
                synth.FillBuffer(rpm, load, buf);
                Array.Copy(buf, 0, outp, done, n);
                done += n;
            }
            return outp;
        }

        private static float[] Difference(float[] a, float[] b)
        {
            var d = new float[a.Length];
            for (int i = 0; i < a.Length; i++) d[i] = a[i] - b[i];
            return d;
        }

        private static double Rms(float[] buffer)
        {
            double sum = 0.0;
            foreach (var s in buffer) sum += (double)s * s;
            return Math.Sqrt(sum / buffer.Length);
        }

        private static double Goertzel(float[] buffer, double freq)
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
