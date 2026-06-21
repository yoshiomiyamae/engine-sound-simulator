using System;

namespace EngineSim.Core.Dsp
{
    /// <summary>
    /// 2次（バイカッド）IIRフィルタ。RBJ Audio EQ Cookbook の係数を使う。
    /// エンジン音では共鳴（フォルマント）の付与に使う：バンドパス＝共鳴ピーク、
    /// ピーキング＝倍音の強調、ローパス＝高域の減衰（ブライトネス）など。
    /// 実装は転置直接形II（数値的に素直）。
    /// Set系は状態を保持したまま係数だけ差し替えるので、時変フィルタにも使える。
    /// </summary>
    public sealed class Biquad
    {
        private readonly int _sampleRate;

        // 正規化済み係数（a0 = 1）
        private double _b0, _b1, _b2, _a1, _a2;

        // 状態（転置直接形II）
        private double _z1, _z2;

        public Biquad(int sampleRate)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            _sampleRate = sampleRate;
        }

        // --- ファクトリ（生成と同時に係数設定） ---

        public static Biquad Bandpass(double freqHz, double q, int sampleRate)
        {
            var bq = new Biquad(sampleRate);
            bq.SetBandpass(freqHz, q);
            return bq;
        }

        public static Biquad Peaking(double freqHz, double q, double gainDb, int sampleRate)
        {
            var bq = new Biquad(sampleRate);
            bq.SetPeaking(freqHz, q, gainDb);
            return bq;
        }

        public static Biquad Lowpass(double freqHz, double q, int sampleRate)
        {
            var bq = new Biquad(sampleRate);
            bq.SetLowpass(freqHz, q);
            return bq;
        }

        public static Biquad Notch(double freqHz, double q, int sampleRate)
        {
            var bq = new Biquad(sampleRate);
            bq.SetNotch(freqHz, q);
            return bq;
        }

        // --- 係数差し替え（状態は保持＝時変フィルタ可） ---

        /// <summary>共鳴ピーク（中心で 0dB＝ゲイン1、両側で減衰）。</summary>
        public void SetBandpass(double freqHz, double q)
        {
            (double cos, double alpha) = Common(freqHz, q);
            Assign(alpha, 0.0, -alpha, 1.0 + alpha, -2.0 * cos, 1.0 - alpha);
        }

        /// <summary>ピーキングEQ（中心を gainDb だけ持ち上げ/下げ、遠方は素通り）。</summary>
        public void SetPeaking(double freqHz, double q, double gainDb)
        {
            (double cos, double alpha) = Common(freqHz, q);
            double a = Math.Pow(10.0, gainDb / 40.0);
            Assign(1.0 + alpha * a, -2.0 * cos, 1.0 - alpha * a,
                   1.0 + alpha / a, -2.0 * cos, 1.0 - alpha / a);
        }

        /// <summary>2次ローパス。</summary>
        public void SetLowpass(double freqHz, double q)
        {
            (double cos, double alpha) = Common(freqHz, q);
            double b1 = 1.0 - cos;
            double b0 = b1 / 2.0;
            Assign(b0, b1, b0, 1.0 + alpha, -2.0 * cos, 1.0 - alpha);
        }

        /// <summary>ノッチ（帯域除去）。中心周波数をピンポイントで消す。ヘルムホルツ共鳴器に使う。</summary>
        public void SetNotch(double freqHz, double q)
        {
            (double cos, double alpha) = Common(freqHz, q);
            Assign(1.0, -2.0 * cos, 1.0, 1.0 + alpha, -2.0 * cos, 1.0 - alpha);
        }

        private (double cos, double alpha) Common(double freqHz, double q)
        {
            if (q <= 0.0) throw new ArgumentOutOfRangeException(nameof(q));
            double w0 = 2.0 * Math.PI * freqHz / _sampleRate;
            double alpha = Math.Sin(w0) / (2.0 * q);
            return (Math.Cos(w0), alpha);
        }

        private void Assign(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            _b0 = b0 / a0;
            _b1 = b1 / a0;
            _b2 = b2 / a0;
            _a1 = a1 / a0;
            _a2 = a2 / a0;
        }

        /// <summary>内部状態をクリアする。</summary>
        public void Reset()
        {
            _z1 = 0.0;
            _z2 = 0.0;
        }

        /// <summary>1サンプル処理（転置直接形II）。</summary>
        public float Process(float x)
        {
            double y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return (float)y;
        }

        /// <summary>指定周波数での振幅応答 |H(e^jw)|（線形ゲイン）。</summary>
        public double MagnitudeResponse(double freqHz)
        {
            double w = 2.0 * Math.PI * freqHz / _sampleRate;
            double cosw = Math.Cos(w), sinw = Math.Sin(w);
            double cos2w = Math.Cos(2.0 * w), sin2w = Math.Sin(2.0 * w);

            double nr = _b0 + _b1 * cosw + _b2 * cos2w;
            double ni = -(_b1 * sinw + _b2 * sin2w);
            double dr = 1.0 + _a1 * cosw + _a2 * cos2w;
            double di = -(_a1 * sinw + _a2 * sin2w);

            return Math.Sqrt(nr * nr + ni * ni) / Math.Sqrt(dr * dr + di * di);
        }
    }
}
