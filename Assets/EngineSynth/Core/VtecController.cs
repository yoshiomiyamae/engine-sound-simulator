namespace EngineSim.Core
{
    /// <summary>
    /// VTEC（可変バルブ）のカム切替を表す状態機械。
    /// 回転数が engageRpm 以上で「凶暴カム」に切り替わり、disengageRpm 以下で戻る（ヒステリシス）。
    /// Aggression は 0（おとなしい）〜1（凶暴）を一次遅れで滑らかに行き来し、音色のクロスフェードに使う。
    /// </summary>
    public sealed class VtecController
    {
        private bool _engaged;
        private double _aggression;

        /// <summary>凶暴カムに切り替わっているか。</summary>
        public bool Engaged => _engaged;

        /// <summary>カムの凶暴度 [0,1]。</summary>
        public double Aggression => _aggression;

        public void Reset()
        {
            _engaged = false;
            _aggression = 0.0;
        }

        /// <param name="rpm">現在の回転数。</param>
        /// <param name="engageRpm">切替（ON）しきい値。</param>
        /// <param name="disengageRpm">復帰（OFF）しきい値（engageRpmより低くしてヒステリシス）。</param>
        /// <param name="smoothCoef">aggression の追従係数（1で即時）。</param>
        public void Update(double rpm, double engageRpm, double disengageRpm, double smoothCoef)
        {
            if (!_engaged)
            {
                if (rpm >= engageRpm) _engaged = true;
            }
            else
            {
                if (rpm <= disengageRpm) _engaged = false;
            }

            double target = _engaged ? 1.0 : 0.0;
            _aggression += (target - _aggression) * smoothCoef;
        }
    }
}
