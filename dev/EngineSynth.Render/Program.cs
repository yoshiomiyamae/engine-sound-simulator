using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EngineSim.Core;

namespace EngineSim.Render
{
    /// <summary>
    /// Core の EngineSynth 出力を WAV に書き出す耳チェック用ツール。
    /// 回転数をスイープして、点火パルス列のピッチが rpm に追従するのを聴いて確認する。
    /// 使い方: dotnet run --project dev/EngineSynth.Render -- [出力パス] [気筒数]
    /// </summary>
    internal static class Program
    {
        private const int SampleRate = 48000;
        private const int Block = 1024;

        private static int Main(string[] args)
        {
            if (args.Length >= 1 && args[0] == "ek9")
            {
                var m = BuildEk9Model();
                var dyn = BuildEk9Dynamics();
                var syn = new EngineSynth(m, SampleRate, 0.005, 12345);
                var samp = new List<float>();
                RenderAuto(syn, dyn, samp, 11.0, 1.0);            // 発進・各ギアでVTEC→咆哮
                RenderAuto(syn, dyn, samp, 2.0, 0.0);            // リフト
                RenderAuto(syn, dyn, samp, 4.0, 1.0);            // 再加速
                RenderAuto(syn, dyn, samp, 4.0, 0.0, brake: 0.7); // ブレーキ
                var d = samp.ToArray();
                ApplyGain(d, 1.0f);
                string pp = Path.Combine(FindRepoRoot(), "out", "ek9.wav");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pp))!);
                WriteWav16(pp, d, SampleRate);
                Console.WriteLine($"wrote {d.Length / (double)SampleRate:0.0}s -> {pp}");
                return 0;
            }

            if (args.Length >= 1 && args[0] == "aventador")
            {
                var m = BuildAventadorModel();
                var dyn = BuildAventadorDynamics();
                var synth0 = new EngineSynth(m, SampleRate, 0.005, 12345);
                var samples0 = new List<float>();
                RenderAuto(synth0, dyn, samples0, 10.0, 1.0);            // 発進・各ギア咆哮
                RenderAuto(synth0, dyn, samples0, 2.0, 0.0);            // リフト（クラックル）
                RenderAuto(synth0, dyn, samples0, 4.0, 1.0);            // 再加速
                RenderAuto(synth0, dyn, samples0, 4.0, 0.0, brake: 0.7); // ブレーキ急減速
                var data0 = samples0.ToArray();
                ApplyGain(data0, 1.0f);
                string p = Path.Combine(FindRepoRoot(), "out", "aventador.wav");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(p))!);
                WriteWav16(p, data0, SampleRate);
                Console.WriteLine($"wrote {data0.Length / (double)SampleRate:0.0}s -> {p}");
                return 0;
            }

            string outPath = args.Length >= 1
                ? args[0]
                : Path.Combine(FindRepoRoot(), "out", "engine_rev.wav");
            int cylinders = args.Length >= 2 && int.TryParse(args[1], out var c) ? c : 4;

            var model = new EngineModel { Cylinders = cylinders, Stroke = StrokeType.FourStroke };
            // M2: 共鳴バンク（排気/車体のフォルマント）＋負荷連動のブライトネス
            model.DryMix = 0.15;
            model.Resonances.Add(new ResonanceBand(90.0, 2.5, 1.0));   // 低域の太さ
            model.Resonances.Add(new ResonanceBand(600.0, 4.0, 0.8));  // 中域のキャラ
            model.Resonances.Add(new ResonanceBand(2200.0, 6.0, 0.5)); // 抜けの高域
            model.BrightnessEnabled = true;
            model.BrightnessMinCutoffHz = 1200.0;
            model.BrightnessMaxCutoffHz = 8000.0;
            model.OutputGain = 0.5; // 排気管共鳴でレベルが膨らむので控えめに

            // サチュレーション：倍音を生成して実車の厚み・ザラつきを出す
            model.SaturationEnabled = true;
            model.SaturationDrive = 2.5;
            model.SaturationMix = 0.6;

            // 排気管の定在波共鳴（チューンドパイプ＝鳴き）＋マフラー（角を取る）
            model.ExhaustResonanceEnabled = true;
            model.ExhaustPipeFundamentalHz = 110.0;
            model.ExhaustResonanceFeedback = 0.8;
            model.ExhaustResonanceDampingHz = 3500.0;
            model.ExhaustResonanceMix = 0.35;
            model.MufflerEnabled = true;
            model.MufflerLowpassHz = 4500.0;
            model.MufflerNotchHz = 250.0; // 耳障りなドローンを軽く抜く

            // M3: 燃焼ごとのゆらぎ（生々しさ）
            model.TimingJitter = 0.04;
            model.AmplitudeJitter = 0.08;

            // M4: ターボ（ブースト連動ホイッスル＋吸気roar）とオーバーラン（アクセルオフのパンパン）
            model.TurboEnabled = true;
            model.TurboThresholdRpm = 2500.0;
            model.TurboSpoolRangeRpm = 2500.0;
            model.TurboSpoolUpSeconds = 0.5;   // 立ち上がりは遅い＝ターボラグ
            model.TurboSpoolDownSeconds = 0.25;
            model.TurboWhistleMinHz = 1800.0;
            model.TurboWhistleMaxHz = 5500.0;
            model.TurboWhistleRefRpm = 6500.0; // 音程は回転数に追従
            model.TurboWhistleLevel = 0.12;
            model.TurboInductionLevel = 0.05;
            // ブローオフ：アクセルオフで「コー」と抜ける（ウェイストゲートのチャタリングはオフ）
            model.BlowOffLevel = 0.4;
            model.BlowOffToneHz = 1000.0;
            model.BlowOffQ = 0.9;
            model.BlowOffDecaySeconds = 0.3;
            model.OverrunPopLevel = 0.35;
            model.OverrunMinRpm = 2500.0;
            model.OverrunPopsPerSecond = 14.0;

            // VTEC: 高回転で凶暴カムに切替＝音色が豹変（鳴き＋明るさ＋ゲイン増）
            model.VtecEnabled = true;
            model.VtecEngageRpm = 5800.0;
            model.VtecDisengageRpm = 5500.0;
            model.VtecRaspToneHz = 3600.0;
            model.VtecRaspLevel = 0.3;
            model.VtecBrightnessBoostHz = 3500.0;
            model.VtecGainBoost = 0.25;

            // レブリミッター（燃料カット：失火＋バン）
            model.RevLimitEnabled = true;
            model.RevLimitRpm = 7600.0;
            model.RevLimitCutRateHz = 18.0;
            model.RevLimitBangLevel = 0.45;
            // 2気筒なら 90°Vツイン風の不等間隔点火（ドコ・ドコ…）
            if (cylinders == 2)
            {
                model.FiringPattern.Add(0.0);
                model.FiringPattern.Add(0.375); // 270°/450° 点火
                model.TimingJitter = 0.06;
                model.AmplitudeJitter = 0.12;
            }

            var synth = new EngineSynth(model, SampleRate);
            var samples = new List<float>();

            bool auto = args.Length >= 3 && args[2] == "auto";
            if (auto)
            {
                // VTEC車らしく上まで回す設定（高レッドライン・高シフトアップ）
                var dyn = new EngineDynamics
                {
                    RedlineRpm = 8200, ShiftUpRpm = 8000,
                    VtecEnabled = true, VtecEngageRpm = 5800, VtecTorqueBoost = 1.22
                };
                // アクセルだけで試走：全開で各ギア VTEC ゾーンまで引っ張る → 惰行 → 再加速 → ブレーキ
                RenderAuto(synth, dyn, samples, 9.0, 1.0);            // 発進・加速（各ギアで5800超えて「鳴く」）
                RenderAuto(synth, dyn, samples, 4.0, 0.0);            // アクセルオフ
                RenderAuto(synth, dyn, samples, 3.0, 1.0);            // 再加速
                RenderAuto(synth, dyn, samples, 5.0, 0.0, brake: 0.8); // ブレーキ急減速
            }
            else
            {
                // (秒, 開始rpm, 終了rpm, 開始load, 終了load) ：アイドル → 吹け上がり → リミッターに当てて保持 → 回転落ち
                RenderSegment(synth, samples, 1.0, 900, 900, 0.15, 0.15);
                RenderSegment(synth, samples, 2.0, 900, 8000, 0.6, 0.98);  // 吹け上がり（VTEC通過）
                RenderSegment(synth, samples, 3.0, 8000, 8000, 1.0, 1.0);  // レブリミッターに当てて保持（バウンッ）
                RenderSegment(synth, samples, 1.5, 8000, 900, 0.05, 0.05); // 回転落ち
            }

            var data = samples.ToArray();
            ApplyGain(data, 0.7f);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            WriteWav16(outPath, data, SampleRate);

            Console.WriteLine($"wrote {data.Length} samples ({data.Length / (double)SampleRate:0.0}s) -> {outPath}");
            Console.WriteLine($"engine: {cylinders}cyl 4-stroke, idle 900rpm ({model.FiringFrequencyHz(900):0.0}Hz) " +
                              $"-> 6500rpm ({model.FiringFrequencyHz(6500):0.0}Hz)");
            return 0;
        }

        // ホンダ・シビック Type R EK9（B16B：1.6L DOHC VTEC 直4・NA・高回転型）
        private static EngineModel BuildEk9Model()
        {
            var m = new EngineModel { Cylinders = 4, Stroke = StrokeType.FourStroke };
            m.DryMix = 0.25;
            m.Resonances.Add(new ResonanceBand(110, 2.5, 1.0));
            m.Resonances.Add(new ResonanceBand(550, 3.5, 0.85));
            m.Resonances.Add(new ResonanceBand(2800, 4.0, 0.7));
            m.BrightnessEnabled = true; m.BrightnessMinCutoffHz = 2000; m.BrightnessMaxCutoffHz = 8500;
            m.OutputGain = 0.5;
            m.RpmVolumeLowGain = 1.0; m.RpmVolumeHighGain = 1.7; m.RpmVolumeRefRpm = 8500;
            m.SaturationEnabled = true; m.SaturationDrive = 2.5; m.SaturationMix = 0.6;
            m.ExhaustResonanceEnabled = true;
            m.ExhaustPipeFundamentalHz = 180; m.ExhaustResonanceFeedback = 0.5;
            m.ExhaustResonanceDampingHz = 5000; m.ExhaustResonanceMix = 0.4;
            m.MufflerEnabled = true; m.MufflerLowpassHz = 6500; m.MufflerNotchHz = 0;
            m.TimingJitter = 0.015; m.AmplitudeJitter = 0.03;
            m.PulseAttackSeconds = 0.0002; m.PulseDecayFraction = 0.35;
            m.OverrunPopLevel = 0.25; m.OverrunMinRpm = 3500; m.OverrunPopsPerSecond = 14;
            // VTEC：5800rpmで凶暴カムに切替＝音色が豹変（咆哮）
            m.VtecEnabled = true; m.VtecEngageRpm = 5800; m.VtecDisengageRpm = 5500;
            m.VtecRaspLevel = 0.05;      // ノイズはごく薄い空気感だけ
            m.VtecDriveBoost = 2.0;      // 倍音で「鳴き」を出す（砂嵐にならない）
            m.VtecBrightnessBoostHz = 3500; m.VtecGainBoost = 0.3;
            // レブリミッター（B16Bは8500近辺で頭打ち）
            m.RevLimitEnabled = true; m.RevLimitRpm = 8500; m.RevLimitCutRateHz = 26;
            m.RevLimitRpmDrop = 0.12; m.RevLimitCutAmp = 0.5; m.RevLimitBangLevel = 0.35;
            return m;
        }

        private static EngineDynamics BuildEk9Dynamics()
        {
            return new EngineDynamics
            {
                GearRatios = new[] { 3.230, 2.105, 1.458, 1.107, 0.848 }, // EK9 クロスレシオ5速
                FinalDrive = 4.40, DriveEfficiency = 0.9,
                ShiftUpRpm = 8400, ShiftDownRpm = 3000, CoastDownshiftRpm = 4500,
                CoastThrottle = 0.15, ShiftCooldownSeconds = 0.5, // マニュアル
                IdleRpm = 900, RedlineRpm = 8600, MaxTorque = 160, PeakTorqueRpm = 7500,
                EngineBrakingTorque = 70,
                Mass = 1040, DragCoefficient = 0.40, RollingResistance = 180, // 軽量
                WheelRadius = 0.29, MaxBrakeForce = 10000,
                FlywheelInertia = 0.10,                  // 小排気量＋軽量フライホイール＝鋭い吹け
                VtecEnabled = true, VtecEngageRpm = 5800, VtecTorqueBoost = 1.3, // 上のカムで一気にパワー
                RevLimitEnabled = true, RevLimitRpm = 8500
            };
        }

        // ランボルギーニ・アヴェンタドール風：6.5L 自然吸気 V12（NA・ターボ無し・VTEC無し）
        private static EngineModel BuildAventadorModel()
        {
            var m = new EngineModel { Cylinders = 12, Stroke = StrokeType.FourStroke };
            m.DryMix = 0.25;
            m.Resonances.Add(new ResonanceBand(100, 2.5, 1.0));   // 低域の重み
            m.Resonances.Add(new ResonanceBand(700, 3.5, 0.9));   // 中域のV12グロウル
            m.Resonances.Add(new ResonanceBand(3000, 4.0, 0.7));  // 高域の鳴き（咆哮）
            m.BrightnessEnabled = true;
            m.BrightnessMinCutoffHz = 2500;
            m.BrightnessMaxCutoffHz = 9500;     // NAは高域まで伸びる
            m.OutputGain = 0.45;
            m.RpmVolumeLowGain = 1.0;
            m.RpmVolumeHighGain = 1.8;          // 高回転でぐっと盛り上がる
            m.RpmVolumeRefRpm = 8500;
            m.SaturationEnabled = true; m.SaturationDrive = 2.5; m.SaturationMix = 0.6; // 倍音の厚み
            m.ExhaustResonanceEnabled = true;
            m.ExhaustPipeFundamentalHz = 160; m.ExhaustResonanceFeedback = 0.5;
            m.ExhaustResonanceDampingHz = 5000; m.ExhaustResonanceMix = 0.4;
            m.MufflerEnabled = true; m.MufflerLowpassHz = 7000; m.MufflerNotchHz = 0; // スポーツ排気
            m.TimingJitter = 0.01; m.AmplitudeJitter = 0.02;   // V12は滑らか
            m.PulseAttackSeconds = 0.0002; m.PulseDecayFraction = 0.35;
            m.OverrunPopLevel = 0.35; m.OverrunMinRpm = 3500; m.OverrunPopsPerSecond = 16; // 減速時クラックル
            m.RevLimitEnabled = true; m.RevLimitRpm = 8400; m.RevLimitCutRateHz = 28;
            m.RevLimitRpmDrop = 0.12; m.RevLimitCutAmp = 0.5; m.RevLimitBangLevel = 0.4;
            return m;
        }

        private static EngineDynamics BuildAventadorDynamics()
        {
            return new EngineDynamics
            {
                GearRatios = new[] { 2.94, 2.06, 1.52, 1.18, 0.94, 0.76, 0.63 }, // 7速ISR
                FinalDrive = 3.42, DriveEfficiency = 0.9,
                ShiftUpRpm = 8200, ShiftDownRpm = 2500, CoastDownshiftRpm = 4500,
                CoastThrottle = 0.15, ShiftCooldownSeconds = 0.25, // ISRは超高速変速
                IdleRpm = 950, RedlineRpm = 8500, MaxTorque = 690, PeakTorqueRpm = 5500,
                EngineBrakingTorque = 90,
                Mass = 1575, DragCoefficient = 0.38, RollingResistance = 250,
                WheelRadius = 0.34, MaxBrakeForce = 16000, // カーボンセラミック
                FlywheelInertia = 0.16,                    // V12の回転慣性
                RevLimitEnabled = true, RevLimitRpm = 8400  // 音モデルと揃える
            };
        }

        private static void RenderAuto(EngineSynth synth, EngineDynamics dyn, List<float> sink,
                                       double seconds, double throttle, double brake = 0.0)
        {
            int total = (int)(seconds * SampleRate);
            int done = 0;
            while (done < total)
            {
                int n = Math.Min(Block, total - done);
                dyn.Step(throttle, brake, n / (double)SampleRate);
                var buf = new float[n];
                synth.FillBuffer(dyn.Rpm, throttle, buf); // 負荷 ≒ アクセル開度
                sink.AddRange(buf);
                done += n;
            }
        }

        private static void RenderSegment(EngineSynth synth, List<float> sink, double seconds,
                                          double rpm0, double rpm1, double load0, double load1)
        {
            int total = (int)(seconds * SampleRate);
            int done = 0;
            while (done < total)
            {
                int n = Math.Min(Block, total - done);
                // ブロック中央時刻での rpm / load を線形補間で決める
                double t = total <= 1 ? 0.0 : (done + n * 0.5) / total;
                double rpm = rpm0 + (rpm1 - rpm0) * t;
                double load = load0 + (load1 - load0) * t;

                var buf = new float[n];
                synth.FillBuffer(rpm, load, buf);
                sink.AddRange(buf);
                done += n;
            }
        }

        private static void ApplyGain(float[] data, float gain)
        {
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Math.Clamp(data[i] * gain, -1f, 1f);
            }
        }

        private static void WriteWav16(string path, float[] data, int sampleRate)
        {
            const int channels = 1;
            const int bits = 16;
            int blockAlign = channels * bits / 8;
            int byteRate = sampleRate * blockAlign;
            int dataSize = data.Length * blockAlign;

            using var fs = File.Create(path);
            using var bw = new BinaryWriter(fs);
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);              // fmt チャンクサイズ
            bw.Write((short)1);        // PCM
            bw.Write((short)channels);
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((short)blockAlign);
            bw.Write((short)bits);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);
            foreach (var f in data)
            {
                bw.Write((short)Math.Round(Math.Clamp(f, -1f, 1f) * 32767f));
            }
        }

        private static string FindRepoRoot()
        {
            // dev/EngineSynth.Render から見て 2 つ上がリポジトリルート
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir != null; i++)
            {
                if (File.Exists(Path.Combine(dir.FullName, "PLAN.md"))) return dir.FullName;
                dir = dir.Parent;
            }
            return Directory.GetCurrentDirectory();
        }
    }
}
