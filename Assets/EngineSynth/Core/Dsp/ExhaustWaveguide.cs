using System;

namespace EngineSim.Core.Dsp
{
    /// <summary>
    /// 排気管の定在波共鳴を模すフィードバック・コム共振器（チューンドパイプ）。
    /// ディレイライン長 D = サンプルレート / 基音周波数 で、基音 fs/D とその倍音に共鳴ピークが立つ。
    /// ループ内の一次ローパスで高域を自然減衰させる（管壁の損失）。
    /// 管の長さは回転数に依存しない固定共鳴なので、回転が上がって倍音が乗ると「鳴く」効果が出る。
    /// </summary>
    public sealed class ExhaustWaveguide
    {
        private readonly float[] _line;
        private readonly int _delay;
        private int _idx;

        private readonly double _feedback;
        private readonly double _dampA; // 一次ローパス係数（loop damping）
        private double _lpState;

        /// <param name="fundamentalHz">管の基音周波数[Hz]。短い管＝高い。</param>
        /// <param name="feedback">共鳴の強さ（0..&lt;1）。大きいほど鋭く鳴る。</param>
        /// <param name="dampingHz">ループ内ローパスのカットオフ[Hz]。低いほど高域が早く減衰。</param>
        public ExhaustWaveguide(int sampleRate, double fundamentalHz, double feedback, double dampingHz)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (fundamentalHz <= 0) throw new ArgumentOutOfRangeException(nameof(fundamentalHz));

            _delay = Math.Max(2, (int)Math.Round(sampleRate / fundamentalHz));
            _line = new float[_delay];
            _feedback = EngineMath.Clamp(feedback, 0.0, 0.999);

            // 一次ローパス: y = (1-a)*x + a*y、a = exp(-2π fc/fs)
            double a = Math.Exp(-2.0 * Math.PI * Math.Max(1.0, dampingHz) / sampleRate);
            _dampA = EngineMath.Clamp(a, 0.0, 0.9999);
        }

        public void Reset()
        {
            Array.Clear(_line, 0, _line.Length);
            _lpState = 0.0;
            _idx = 0;
        }

        /// <summary>1サンプル処理。共鳴を含んだ信号を返す。</summary>
        public float Process(float input)
        {
            float delayed = _line[_idx];
            // ループ内ローパス（管壁損失）
            _lpState = (1.0 - _dampA) * delayed + _dampA * _lpState;
            double y = input + _feedback * _lpState;

            _line[_idx] = (float)y;
            _idx++;
            if (_idx >= _delay) _idx = 0;
            return (float)y;
        }
    }
}
