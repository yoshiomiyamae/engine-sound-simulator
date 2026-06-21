using System;

namespace EngineSim.Core.Dsp
{
    /// <summary>
    /// 再現可能な軽量乱数（xorshift32）。
    /// プラットフォーム間でも同一シードなら同一列になるよう自前実装（System.Random は実装差がある）。
    /// 燃焼ごとのゆらぎ（タイミング/振幅）に使う。
    /// </summary>
    public sealed class Rng
    {
        private uint _state;

        public Rng(int seed)
        {
            // 0 は xorshift で詰むので回避
            _state = seed == 0 ? 0x9E3779B9u : unchecked((uint)seed);
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>[0,1) の一様乱数。</summary>
        public double NextDouble()
        {
            // 上位24bitを使う
            return (NextUInt() >> 8) / 16777216.0;
        }

        /// <summary>[-1,1) の両極性ノイズ。</summary>
        public double NextBipolar() => NextDouble() * 2.0 - 1.0;

        /// <summary>平均0・標準偏差1の正規乱数（Box-Muller）。</summary>
        public double NextGaussian()
        {
            double u1 = NextDouble();
            if (u1 < 1e-12) u1 = 1e-12;
            double u2 = NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
