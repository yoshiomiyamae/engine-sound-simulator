#nullable enable
using System;
using EngineSim.Core.Dsp;

namespace EngineSim.Core
{
    /// <summary>
    /// エンジン音合成の心臓部。
    /// サイクル位相を回し、1サイクル内の点火パターン（不等間隔可）に従って燃焼パルスを発火する。
    /// 各点火にはタイミング・振幅のゆらぎを乗せられる（生々しさ）。発火した励起信号を
    /// 共鳴バンク（フォルマント）と負荷連動のブライトネス・ローパスで整形して出力する。
    /// 出力はモノラル。エディタ試聴もランタイム再生も、この FillBuffer を共有して呼ぶ。
    /// </summary>
    public sealed class EngineSynth
    {
        private readonly EngineModel _model;
        private readonly int _sampleRate;
        private readonly Rng _rng;

        // 1サイクル内の点火イベント（公称位置）
        private readonly double[] _nominalPos;
        private readonly int _eventCount;

        // サイクル位相 [0,1)。1.0 で1サイクル完了。バッファ呼び出しをまたいで連続させる。
        private double _cyclePhase;
        private int _nextEvent;

        // このサイクルのゆらぎ適用後の発火位置・振幅
        private readonly double[] _jitteredPos;
        private readonly double[] _eventAmp;

        // 燃焼パルスのエンベロープ（点火で立ち上がり→指数減衰）。
        private double _env;
        private readonly double _envDecayPerSample;
        private readonly int _attackSamples;
        private int _attackLeft;
        private double _attackInc;
        private double _targetAmp;

        // 共鳴バンク（モデルの Resonances に対応するバンドパス）と重み。
        private readonly Biquad[] _resonators;
        private readonly double[] _resonatorGains;

        // 負荷連動のブライトネス・ローパス（有効時のみ。無効なら null）。
        private readonly Biquad? _brightness;
        private double _lastCutoff = -1.0;

        // 排気管の定在波共鳴（チューンドパイプ）とマフラー（有効時のみ）。
        private readonly ExhaustWaveguide? _exhaust;
        private readonly double _exhaustMix;
        private readonly Biquad? _mufflerLp;
        private readonly Biquad? _mufflerNotch;

        // ターボ（有効時のみ。無効なら null）。ブースト＝独立した遅れ状態。
        private readonly ForcedInduction? _turbo;
        private readonly double _turboUpCoef;
        private readonly double _turboDownCoef;
        private double _whistlePhase;
        private double _wastegatePhase;

        // ノイズバースト系のボイス（フィルタ＋エンベロープ＋減衰を共通化）。
        private NoiseBurstVoice _blowOffVoice;     // ブローオフ「コー」
        private NoiseBurstVoice _limiterBangVoice; // レブリミッター燃料カットの排気バン
        private NoiseBurstVoice _popVoice;         // オーバーランのパン音「ドンッ」
        private readonly bool _blowOffEnabled;
        private double _lastLoad = -1.0;

        // VTEC（高回転で凶暴カムに切替＝音色が豹変）。
        private readonly VtecController? _vtec;
        private readonly Biquad? _vtecRasp;

        // レブリミッター（燃料カット）の失火パターンの位相。
        private double _limiterPhase;

        // DCブロッカー（単極パルス由来の直流を除去）。直流があると大音量でクランプして音が消える。
        private readonly double _dcR;
        private double _dcX1;
        private double _dcY1;

        // 直前の FillBuffer の rpm（減速判定用）。負＝初回未設定。
        private double _lastRpm = -1.0;

        /// <summary>
        /// ノイズバースト・ボイス：トリガでエンベロープを立て、毎サンプル減衰しながら（任意で帯域フィルタを通した）
        /// ノイズを出す。ブローオフ・オーバーランのパン音・レブリミッターの排気バンに共通の形。
        /// </summary>
        private struct NoiseBurstVoice
        {
            private readonly Biquad? _filter;
            private readonly double _decayPerSample;
            private double _env;

            public NoiseBurstVoice(Biquad? filter, double decayPerSample)
            {
                _filter = filter;
                _decayPerSample = decayPerSample;
                _env = 0.0;
            }

            /// <summary>1発発火（amplitude でエンベロープを立てる）。</summary>
            public void Trigger(double amplitude) => _env = amplitude;

            /// <summary>このサンプルの寄与を返し、エンベロープを1サンプル減衰させる。鳴っていなければ0。</summary>
            public double Process(Rng rng, double level)
            {
                if (_env <= 1e-4) return 0.0;
                double n = _filter != null ? _filter.Process((float)rng.NextBipolar()) : rng.NextBipolar();
                double outSample = n * _env * level;
                _env *= _decayPerSample;
                return outSample;
            }
        }

        public EngineSynth(EngineModel model, int sampleRate, double pulseDecaySeconds = 0.005, int seed = 12345)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            _sampleRate = sampleRate;
            _rng = new Rng(seed);

            _envDecayPerSample = EngineMath.DecayPerSample(pulseDecaySeconds, sampleRate);
            _attackSamples = (int)Math.Round(Math.Max(0.0, model.PulseAttackSeconds) * sampleRate);

            // 点火パターン：指定が無ければ気筒数ぶんの等間隔
            if (model.FiringPattern.Count > 0)
            {
                _eventCount = model.FiringPattern.Count;
                _nominalPos = new double[_eventCount];
                for (int i = 0; i < _eventCount; i++) _nominalPos[i] = model.FiringPattern[i];
                Array.Sort(_nominalPos);
            }
            else
            {
                _eventCount = Math.Max(1, model.Cylinders);
                _nominalPos = new double[_eventCount];
                for (int i = 0; i < _eventCount; i++) _nominalPos[i] = (double)i / _eventCount;
            }
            _jitteredPos = new double[_eventCount];
            _eventAmp = new double[_eventCount];

            // 共鳴バンク
            int n = model.Resonances.Count;
            _resonators = new Biquad[n];
            _resonatorGains = new double[n];
            for (int i = 0; i < n; i++)
            {
                var band = model.Resonances[i];
                _resonators[i] = Biquad.Bandpass(band.FrequencyHz, band.Q, sampleRate);
                _resonatorGains[i] = band.Gain;
            }

            _brightness = model.BrightnessEnabled ? new Biquad(sampleRate) : null;

            // 排気管の定在波共鳴（チューンドパイプ）
            _exhaust = model.ExhaustResonanceEnabled
                ? new ExhaustWaveguide(sampleRate, model.ExhaustPipeFundamentalHz,
                                       model.ExhaustResonanceFeedback, model.ExhaustResonanceDampingHz)
                : null;
            _exhaustMix = model.ExhaustResonanceMix;

            // マフラー：拡張室ローパス＋ヘルムホルツ・ノッチ
            if (model.MufflerEnabled)
            {
                _mufflerLp = Biquad.Lowpass(model.MufflerLowpassHz, 0.707, sampleRate);
                if (model.MufflerNotchHz > 0.0)
                    _mufflerNotch = Biquad.Notch(model.MufflerNotchHz, model.MufflerNotchQ, sampleRate);
            }

            // ターボ：スプール係数はサンプルレートと時定数から事前計算
            double dt = 1.0 / sampleRate;
            _turbo = model.TurboEnabled ? new ForcedInduction() : null;
            _turboUpCoef = ForcedInduction.Coef(dt, model.TurboSpoolUpSeconds);
            _turboDownCoef = ForcedInduction.Coef(dt, model.TurboSpoolDownSeconds);

            // パン音：共鳴フィルタで胴を持たせる＋指定の減衰時間
            // パン音：共鳴フィルタで胴を持たせるノイズバースト
            _popVoice = new NoiseBurstVoice(
                model.OverrunPopLevel > 0.0 ? Biquad.Bandpass(model.OverrunPopToneHz, model.OverrunPopQ, sampleRate) : null,
                EngineMath.DecayPerSample(model.OverrunPopDecaySeconds, sampleRate));

            // ブローオフ：ターボがあって音量>0のときだけ帯域ノイズで「コー」を作る
            _blowOffEnabled = model.TurboEnabled && model.BlowOffLevel > 0.0;
            _blowOffVoice = new NoiseBurstVoice(
                _blowOffEnabled ? Biquad.Bandpass(model.BlowOffToneHz, model.BlowOffQ, sampleRate) : null,
                EngineMath.DecayPerSample(model.BlowOffDecaySeconds, sampleRate));

            // レブリミッターの排気バンは短いバースト（時定数 ~12ms、フィルタ無しの広帯域）
            _limiterBangVoice = new NoiseBurstVoice(null, EngineMath.DecayPerSample(0.012, sampleRate));

            // VTEC：カム切替の状態機械＋鳴き（ラスプ）用バンドパス
            _vtec = model.VtecEnabled ? new VtecController() : null;
            _vtecRasp = (model.VtecEnabled && model.VtecRaspLevel > 0.0)
                ? Biquad.Bandpass(model.VtecRaspToneHz, model.VtecRaspQ, sampleRate) : null;

            // DCブロッカー：カットオフ ~8Hz（DCと超低域だけ除去、エンジン基音は残す）
            _dcR = EngineMath.Clamp(1.0 - 2.0 * Math.PI * 8.0 / sampleRate, 0.0, 0.9999);

            _cyclePhase = 0.0;
            _nextEvent = 0;
            _env = 0.0;
            RegenerateCycle(); // 最初のサイクルぶんのゆらぎを用意
        }

        /// <summary>1サイクル分の発火位置・振幅をゆらぎ込みで作り直す。</summary>
        private void RegenerateCycle()
        {
            double avgInterval = 1.0 / _eventCount;
            const double minGap = 1e-6;
            double prev = 0.0;
            for (int k = 0; k < _eventCount; k++)
            {
                double offset = _model.TimingJitter * avgInterval * ClampedGaussian();
                double pos = _nominalPos[k] + offset;

                double lo = k == 0 ? 0.0 : prev + minGap;
                if (pos < lo) pos = lo;
                if (pos > 1.0 - minGap) pos = 1.0 - minGap;
                _jitteredPos[k] = pos;
                prev = pos;

                double amp = 1.0 + _model.AmplitudeJitter * ClampedGaussian();
                _eventAmp[k] = amp < 0.0 ? 0.0 : amp;
            }
        }

        /// <summary>正規乱数を ±2.5σ にクランプして飛び出し（クリックの原因）を抑える。</summary>
        private double ClampedGaussian()
        {
            double g = _rng.NextGaussian();
            if (g > 2.5) return 2.5;
            if (g < -2.5) return -2.5;
            return g;
        }

        /// <param name="rpm">エンジン回転数。</param>
        /// <param name="load">負荷/スロットル開度 [0,1]。ブライトネスのカットオフを動かす。</param>
        /// <param name="buffer">出力先（モノラル）。</param>
        public void FillBuffer(double rpm, double load, float[] buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));

            double phaseInc = _model.CycleFrequencyHz(rpm) / _sampleRate;
            double dry = _model.DryMix;
            double outGain = _model.OutputGain;

            // 燃焼パルスの減衰：点火周期に対する割合で決める（高回転でパルスが溶けて音量が落ちるのを防ぐ）
            double envDecay = _envDecayPerSample;
            if (_model.PulseDecayFraction > 0.0)
            {
                double firingFreq = _model.FiringFrequencyHz(rpm);
                if (firingFreq > 0.0)
                {
                    double tauSec = Math.Max(0.0003, _model.PulseDecayFraction / firingFreq); // 高回転での下限（クリック化を防ぐ）
                    envDecay = EngineMath.DecayPerSample(tauSec, _sampleRate);
                }
            }

            // ターボの目標ブースト（rpm/load から。ブースト自体は遅れて追従する）
            double targetBoost = _turbo != null ? ForcedInduction.TargetBoost(_model, rpm, load) : 0.0;

            // ブローオフ発動：アクセルを急に閉じ、かつブーストが残っているとき（吸気の加圧が逃げる）
            if (_blowOffEnabled && _lastLoad >= 0.0
                && (_lastLoad - load) > _model.BlowOffLiftThreshold
                && _turbo != null && _turbo.Boost > _model.BlowOffMinBoost)
            {
                _blowOffVoice.Trigger(1.0);
            }
            _lastLoad = load;

            // 減速率[rpm/秒]を直前バッファとの差から推定（初回は0）
            double dtBuffer = buffer.Length / (double)_sampleRate;
            double decelRate = (_lastRpm < 0.0 || dtBuffer <= 0.0) ? 0.0 : (_lastRpm - rpm) / dtBuffer;
            _lastRpm = rpm;

            // VTEC：カム凶暴度を更新（ヒステリシス＋クロスフェード）
            double cam = 0.0;
            if (_vtec != null)
            {
                _vtec.Update(rpm, _model.VtecEngageRpm, _model.VtecDisengageRpm,
                             ForcedInduction.Coef(dtBuffer, _model.VtecCrossfadeSeconds));
                cam = _vtec.Aggression;
            }
            // rpm-音量カーブ：高回転ほど持ち上げる
            double rpmVolNorm = _model.RpmVolumeRefRpm > 0.0 ? EngineMath.Clamp01(rpm / _model.RpmVolumeRefRpm) : 0.0;
            double rpmVolGain = EngineMath.Lerp(_model.RpmVolumeLowGain, _model.RpmVolumeHighGain, rpmVolNorm);

            double vtecRaspGain = cam * _model.VtecRaspLevel;
            double gainMul = outGain * (1.0 + cam * _model.VtecGainBoost) * rpmVolGain;
            double loadClamped = EngineMath.Clamp01(load);

            // レブリミッター：この回転数で燃料カットが働く（バッファ内で一定の値はローカルへ）
            bool limiterActive = _model.RevLimitEnabled && rpm >= _model.RevLimitRpm;
            double limiterInc = _model.RevLimitCutRateHz / _sampleRate;
            double limiterCutDuty = _model.RevLimitCutDuty;
            double limiterFireScale = 1.0 - _model.RevLimitRpmDrop; // カット中の点火周波数倍率
            double limiterCutAmp = _model.RevLimitCutAmp;
            double limiterBangLevel = _model.RevLimitBangLevel;

            // サチュレーション（倍音生成）。VTECドライブ上乗せもバッファ内で一定なので畳んでおく。
            bool sat = _model.SaturationEnabled;
            double satDrive = _model.SaturationDrive + cam * _model.VtecDriveBoost;
            double satWet = _model.SaturationMix;
            double satDry = 1.0 - satWet;

            // ターボのホイッスル音程は回転数のみで決まる＝バッファ内で一定
            double whistleInc = EngineMath.Lerp(_model.TurboWhistleMinHz, _model.TurboWhistleMaxHz,
                                                EngineMath.Clamp01(rpm / _model.TurboWhistleRefRpm)) / _sampleRate;
            double whistleLevel = _model.TurboWhistleLevel;
            double inductionLevel = _model.TurboInductionLevel;
            double wgLevel = _model.WastegateFlutterLevel;
            double wgThresholdBoost = _model.TurboMaxBoost * _model.WastegateThreshold;
            double wgInc = _model.WastegateFlutterRateHz / _sampleRate;
            double blowOffLevel = _model.BlowOffLevel;

            // オーバーラン：アクセルオフ かつ 高回転、（実車モードなら）かつ減速中 のときだけパン音を発火
            bool decelOk = !_model.OverrunRequiresDeceleration
                           || decelRate >= _model.OverrunDecelThresholdRpmPerSec;
            bool overrunActive = _model.OverrunPopLevel > 0.0
                                 && load < _model.OverrunLoadThreshold
                                 && rpm > _model.OverrunMinRpm
                                 && decelOk;
            double popProb = _model.OverrunPopsPerSecond / _sampleRate;
            double popLevel = _model.OverrunPopLevel;

            if (_brightness != null)
            {
                double maxCut = _model.BrightnessMaxCutoffHz + cam * _model.VtecBrightnessBoostHz; // VTECで上限を持ち上げ
                double cutoff = EngineMath.Lerp(_model.BrightnessMinCutoffHz, maxCut, loadClamped);
                if (cutoff != _lastCutoff)
                {
                    _brightness.SetLowpass(cutoff, 0.707);
                    _lastCutoff = cutoff;
                }
            }

            for (int i = 0; i < buffer.Length; i++)
            {
                // レブリミッター：カット/復帰を周期的に繰り返し、カット中は燃焼を間引く
                bool fuelCut = false;
                if (limiterActive)
                {
                    _limiterPhase += limiterInc;
                    if (_limiterPhase >= 1.0)
                    {
                        _limiterPhase -= 1.0;
                        _limiterBangVoice.Trigger(1.0); // カット開始の瞬間に排気バン
                    }
                    fuelCut = _limiterPhase < limiterCutDuty;
                }
                else
                {
                    _limiterPhase = 0.0;
                }

                if (phaseInc > 0.0)
                {
                    // 燃料カット中は回転（点火周波数）が落ちる＝ピッチが下がる
                    double effInc = fuelCut ? phaseInc * limiterFireScale : phaseInc;
                    _cyclePhase += effInc;
                    if (_cyclePhase >= 1.0)
                    {
                        _cyclePhase -= 1.0;
                        _nextEvent = 0;
                        RegenerateCycle();
                    }

                    // 発火イベントを処理。カット中は燃焼を弱める（無音にはしない＝失火しつつ回る）
                    while (_nextEvent < _eventCount && _cyclePhase >= _jitteredPos[_nextEvent])
                    {
                        double amp = _eventAmp[_nextEvent];
                        if (fuelCut) amp *= limiterCutAmp;
                        if (_attackSamples <= 0)
                        {
                            _env = amp;
                            _attackLeft = 0;
                        }
                        else
                        {
                            _targetAmp = amp;
                            _attackInc = (amp - _env) / _attackSamples;
                            _attackLeft = _attackSamples;
                        }
                        _nextEvent++;
                    }
                }

                double exc = _env;
                if (_attackLeft > 0)
                {
                    _env += _attackInc;
                    if (--_attackLeft == 0) _env = _targetAmp; // 端数誤差を避けて振幅に合わせる
                }
                else
                {
                    _env *= envDecay;
                }

                double y = dry * exc;
                for (int r = 0; r < _resonators.Length; r++)
                {
                    y += _resonatorGains[r] * _resonators[r].Process((float)exc);
                }

                // 排気管の定在波共鳴（ウェットを混ぜる）
                if (_exhaust != null)
                {
                    double wet = _exhaust.Process((float)y);
                    y = y * (1.0 - _exhaustMix) + wet * _exhaustMix;
                }

                // マフラー：拡張室ローパス → ヘルムホルツ・ノッチ
                if (_mufflerLp != null) y = _mufflerLp.Process((float)y);
                if (_mufflerNotch != null) y = _mufflerNotch.Process((float)y);

                if (_brightness != null)
                {
                    y = _brightness.Process((float)y);
                }

                // サチュレーション：非線形(tanh)で潰して倍音を生成し、原音とミックス。
                // VTEC域ではドライブを増し、ノイズでなく倍音で「鳴き」の攻撃性を出す。
                if (sat)
                {
                    double driven = Math.Tanh(y * satDrive); // satDrive はVTECドライブ上乗せ込み
                    y = y * satDry + driven * satWet;
                }

                y *= gainMul;

                // VTEC：凶暴カムのラスプ（鳴き）＝高域帯域ノイズ。負荷とカム凶暴度でスケール
                if (_vtecRasp != null && vtecRaspGain > 1e-5)
                {
                    double rasp = _vtecRasp.Process((float)_rng.NextBipolar());
                    y += rasp * vtecRaspGain * loadClamped;
                }

                // ターボ：音程はタービン軸速(≒回転数)、音量はブーストで駆動
                if (_turbo != null)
                {
                    // 燃料カット中は燃焼＝排気エネルギーが減るのでタービンの駆動(目標ブースト)も下がる。
                    // スプール時定数で滑らかに揺れ、ホイッスルが波打つ（リミッターでのブースト・フラつき）。
                    double boostTarget = fuelCut ? targetBoost * limiterCutAmp : targetBoost;
                    double boost = _turbo.Step(boostTarget, _turboUpCoef, _turboDownCoef);
                    if (boost > 1e-4)
                    {
                        // 音程(whistleInc)は回転数のみで決まりバッファ内一定。位相だけ毎サンプル進める。
                        _whistlePhase += whistleInc;
                        if (_whistlePhase >= 1.0) _whistlePhase -= Math.Floor(_whistlePhase);

                        // 純サインでなく2倍音＋微ノイズで生っぽく
                        double ph = 2.0 * Math.PI * _whistlePhase;
                        double whistle = (Math.Sin(ph) + 0.35 * Math.Sin(2.0 * ph)) / 1.35;
                        whistle += 0.15 * _rng.NextBipolar(); // タービンのざらつき
                        y += whistle * boost * whistleLevel;

                        y += _rng.NextBipolar() * boost * inductionLevel;

                        // ウェイストゲート：ブーストが上限付近で規制 → フラッター（ブラブラ）
                        if (wgLevel > 0.0 && boost >= wgThresholdBoost)
                        {
                            _wastegatePhase += wgInc;
                            if (_wastegatePhase >= 1.0) _wastegatePhase -= Math.Floor(_wastegatePhase);
                            double gate = Math.Sin(2.0 * Math.PI * _wastegatePhase) > 0.0 ? 1.0 : 0.0;
                            y += _rng.NextBipolar() * gate * boost * wgLevel;
                        }
                    }
                }

                // ブローオフ「コー」とレブリミッターの排気バン（共通のノイズバースト・ボイス）
                y += _blowOffVoice.Process(_rng, blowOffLevel);
                y += _limiterBangVoice.Process(_rng, limiterBangLevel);

                // オーバーラン：確率的にパン音を発火（1発ごとに強さをランダムにして単調さを消す）
                if (overrunActive && _rng.NextDouble() < popProb)
                {
                    _popVoice.Trigger(0.5 + 0.5 * _rng.NextDouble());
                }
                y += _popVoice.Process(_rng, popLevel);

                // DCブロッカー（直流除去）：y[n] = x[n] - x[n-1] + R*y[n-1]
                double dcY = y - _dcX1 + _dcR * _dcY1;
                if (!double.IsFinite(dcY)) { dcY = 0.0; _dcX1 = 0.0; _dcY1 = 0.0; } // 万一の破綻でも復帰
                else { _dcX1 = y; _dcY1 = dcY; }
                y = dcY;

                buffer[i] = (float)EngineMath.Clamp(y, -1.0, 1.0);
            }
        }
    }
}
