using System;
using NUnit.Framework;
using EngineSim.Core;

namespace EngineSim.Tests
{
    /// <summary>
    /// VTEC の音響統合：しきい値を超えると凶暴カムに切り替わり、高域の「鳴き」（ラスプ）が増える。
    /// </summary>
    public class VtecSynthTests
    {
        private const int SampleRate = 48000;
        private const double RaspHz = 3500.0;

        private static EngineModel VtecModel() => new EngineModel
        {
            Cylinders = 4,
            DryMix = 1.0,
            BrightnessEnabled = false, // ラスプ単独を見る
            VtecEnabled = true,
            VtecEngageRpm = 5800.0,
            VtecDisengageRpm = 5500.0,
            VtecRaspToneHz = RaspHz,
            VtecRaspQ = 1.5,
            VtecRaspLevel = 0.4
        };

        private static float[] Render(EngineModel model, double rpm, double load)
        {
            var synth = new EngineSynth(model, SampleRate, 0.005, 12345);
            var buffer = new float[SampleRate / 2];
            synth.FillBuffer(rpm, load, buffer);
            return buffer;
        }

        private static EngineModel PlainModel() => new EngineModel
        {
            Cylinders = 4, DryMix = 1.0, BrightnessEnabled = false, VtecEnabled = false
        };

        [Test]
        public void Vtec_AddsRasp_AboveEngageRpm()
        {
            // 同じ高回転(6500)で、VTEC有り は無し より高域の鳴きが多い
            double on = Goertzel(Render(VtecModel(), 6500.0, 1.0), RaspHz);
            double off = Goertzel(Render(PlainModel(), 6500.0, 1.0), RaspHz);
            Assert.That(on, Is.GreaterThan(off * 1.5));
        }

        [Test]
        public void VtecDriveBoost_AddsHarmonics_AboveEngageRpm()
        {
            // VTEC域でドライブが増し、共鳴の倍音(2400Hz)が増える（ノイズでなく倍音で鳴く）
            EngineModel Make(double driveBoost)
            {
                var m = new EngineModel
                {
                    Cylinders = 4, DryMix = 0.2, BrightnessEnabled = false,
                    SaturationEnabled = true, SaturationDrive = 1.5, SaturationMix = 1.0,
                    VtecEnabled = true, VtecEngageRpm = 5800.0, VtecDisengageRpm = 5500.0,
                    VtecRaspLevel = 0.0, // ノイズは切る
                    VtecDriveBoost = driveBoost,
                    OutputGain = 0.4
                };
                m.Resonances.Add(new ResonanceBand(800.0, 3.0, 1.0));
                return m;
            }
            double on = Goertzel(Render(Make(4.0), 6500.0, 1.0), 2400.0);
            double off = Goertzel(Render(Make(0.0), 6500.0, 1.0), 2400.0);
            Assert.That(on, Is.GreaterThan(off * 1.2));
        }

        [Test]
        public void Vtec_Inactive_BelowEngageRpm()
        {
            // しきい値未満(4000)ではカムが切り替わらない → VTEC有無で差は出ない
            double on = Goertzel(Render(VtecModel(), 4000.0, 1.0), RaspHz);
            double off = Goertzel(Render(PlainModel(), 4000.0, 1.0), RaspHz);
            Assert.That(on, Is.EqualTo(off).Within(off * 0.02 + 1e-9));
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
