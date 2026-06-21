using System.Collections.Generic;
using UnityEngine;
using EngineSim.Core;

namespace EngineSim.Runtime
{
    /// <summary>共鳴ピーク1本ぶん（Unityシリアライズ用）。</summary>
    [System.Serializable]
    public struct ResonanceBandData
    {
        public float frequencyHz;
        public float q;
        public float gain;
    }

    /// <summary>
    /// エンジン音モデルを Unity アセット（.asset）として保持する ScriptableObject。
    /// Core の純粋C# <see cref="EngineModel"/> を Unity 非依存に保つため、
    /// シリアライズ可能なフィールドはこちらに持ち、<see cref="ToModel"/> で Core 型へ変換する。
    /// </summary>
    [CreateAssetMenu(menuName = "EngineSim/Engine Model", fileName = "EngineModel")]
    public class EngineModelAsset : ScriptableObject
    {
        [Header("構成")]
        public int cylinders = 4;
        public bool fourStroke = true;

        [Header("エンジン物理（車両ダイナミクスへ同期。音合成では未使用）")]
        public float idleRpm = 900f;
        public float redlineRpm = 6500f;
        public float maxTorque = 200f;
        public float peakTorqueRpm = 4000f;
        public float engineBrakingTorque = 110f;

        [Header("音色（共鳴・ブライトネス）")]
        [Range(0f, 1f)] public float dryMix = 0.15f;
        public List<ResonanceBandData> resonances = new List<ResonanceBandData>
        {
            new ResonanceBandData { frequencyHz = 90f,   q = 2.5f, gain = 1.0f },
            new ResonanceBandData { frequencyHz = 600f,  q = 4.0f, gain = 0.8f },
            new ResonanceBandData { frequencyHz = 2200f, q = 6.0f, gain = 0.5f },
        };
        public bool brightnessEnabled = true;
        public float brightnessMinCutoffHz = 1200f;
        public float brightnessMaxCutoffHz = 8000f;
        public float outputGain = 0.9f;
        [Header("rpm-音量カーブ（高回転を持ち上げて痩せを補償）")]
        public float rpmVolumeLowGain = 1.0f;
        public float rpmVolumeHighGain = 1.6f;
        public float rpmVolumeRefRpm = 7000f;

        [Header("サチュレーション（歪み＝倍音の厚み・ザラつき）")]
        public bool saturationEnabled = false;
        [Tooltip("ドライブ量。大きいほど倍音が増える(1≒軽い、3〜5で濃い)。")]
        public float saturationDrive = 2f;
        [Range(0f, 1f)] public float saturationMix = 0.6f;

        [Header("排気管共鳴（チューンドパイプ＝鳴き）")]
        public bool exhaustResonanceEnabled = false;
        public float exhaustPipeFundamentalHz = 120f;
        [Range(0f, 0.98f)] public float exhaustResonanceFeedback = 0.85f;
        public float exhaustResonanceDampingHz = 4000f;
        [Range(0f, 1f)] public float exhaustResonanceMix = 0.3f;

        [Header("マフラー（拡張室ローパス＋ヘルムホルツ・ノッチ）")]
        public bool mufflerEnabled = false;
        public float mufflerLowpassHz = 4000f;
        [Tooltip("耳障りなドローンを消すノッチ周波数(0=無効)。")]
        public float mufflerNotchHz = 0f;
        public float mufflerNotchQ = 3f;

        [Header("点火パターン・ゆらぎ")]
        [Tooltip("1サイクル内の各点火位置(0..1)。空なら気筒数ぶんの等間隔。")]
        public List<float> firingPattern = new List<float>();
        [Range(0f, 0.3f)] public float timingJitter = 0.04f;
        [Range(0f, 0.5f)] public float amplitudeJitter = 0.08f;
        [Tooltip("燃焼パルスの立ち上がり[秒]。大きいほど角が取れてプチ音が減る(が籠もる)。0.2〜0.5ms程度。")]
        [Range(0f, 0.002f)] public float pulseAttackSeconds = 0.0003f;
        [Tooltip("パルス減衰を点火周期の割合で決める(高回転で音が痩せるのを防ぐ)。0で固定減衰。0.35推奨。")]
        [Range(0f, 1f)] public float pulseDecayFraction = 0.35f;

        [Header("ターボ")]
        public bool turboEnabled = false;
        [Range(0f, 1f)] public float turboMaxBoost = 1f;
        public float turboThresholdRpm = 2500f;
        public float turboSpoolRangeRpm = 2500f;
        public float turboSpoolUpSeconds = 0.5f;
        public float turboSpoolDownSeconds = 0.25f;
        public float turboWhistleMinHz = 1800f;
        public float turboWhistleMaxHz = 5500f;
        [Tooltip("ホイッスルが最高音程に達する回転数。音程は回転数に追従する。")]
        public float turboWhistleRefRpm = 8000f;
        [Range(0f, 1f)] public float turboWhistleLevel = 0f;
        [Range(0f, 1f)] public float turboInductionLevel = 0f;
        [Header("ウェイストゲート（ブースト上限の規制フラッター）")]
        [Range(0f, 1f)] public float wastegateFlutterLevel = 0f;
        public float wastegateFlutterRateHz = 25f;
        [Range(0f, 1f)] public float wastegateThreshold = 0.85f;

        [Header("ブローオフ／ダンプバルブ（アクセルオフの「コー」）")]
        [Range(0f, 1f)] public float blowOffLevel = 0f;
        public float blowOffDecaySeconds = 0.25f;
        [Tooltip("低め=こもった「コー」、高め=「プシャー」。")]
        public float blowOffToneHz = 1100f;
        public float blowOffQ = 1f;
        [Range(0f, 1f)] public float blowOffMinBoost = 0.25f;
        [Range(0f, 1f)] public float blowOffLiftThreshold = 0.2f;

        [Header("オーバーラン（アクセルオフのパン音）")]
        [Range(0f, 1f)] public float overrunPopLevel = 0f;
        [Range(0f, 1f)] public float overrunLoadThreshold = 0.2f;
        public float overrunMinRpm = 2500f;
        public float overrunPopsPerSecond = 14f;
        [Tooltip("パン音の帯域中心[Hz]。低め(200〜350)で胴のある「ドンッ」、高めで乾いた「パンッ」。")]
        public float overrunPopToneHz = 250f;
        public float overrunPopQ = 0.8f;
        public float overrunPopDecaySeconds = 0.03f;
        [Tooltip("ON=減速中のみパン音（実車的）。OFF=全閉＆高回転なら回転一定でも鳴る（クラックル排気）。")]
        public bool overrunRequiresDeceleration = true;
        public float overrunDecelThresholdRpmPerSec = 200f;

        [Header("VTEC（高回転で凶暴カムに切替＝音色が豹変）")]
        public bool vtecEnabled = false;
        public float vtecEngageRpm = 5800f;
        [Tooltip("戻りしきい値（Engageより低く＝ヒステリシス）。")]
        public float vtecDisengageRpm = 5500f;
        public float vtecCrossfadeSeconds = 0.04f;
        [Tooltip("凶暴カムの「鳴き」の帯域中心[Hz]。")]
        public float vtecRaspToneHz = 3500f;
        public float vtecRaspQ = 1.5f;
        [Tooltip("帯域ノイズの「サー」という空気感。出しすぎるとヒスっぽくなる。")]
        [Range(0f, 1f)] public float vtecRaspLevel = 0f;
        [Tooltip("VTEC域でサチュレーションを強めて倍音で鳴かせる(要 Saturation Enabled)。ノイズでない攻撃的ラスプ。")]
        public float vtecDriveBoost = 0f;
        public float vtecBrightnessBoostHz = 3000f;
        [Range(0f, 1f)] public float vtecGainBoost = 0.2f;
        [Tooltip("VTEC域のトルク倍率（車両物理）。VTECはエンジン側に置き、ランタイムで駆動系へ同期する。")]
        public float vtecTorqueBoost = 1.0f;

        [Header("レブリミッター（燃料カット：失火＋バン）")]
        public bool revLimitEnabled = false;
        public float revLimitRpm = 7000f;
        [Tooltip("カット/復帰の周期[Hz]＝「バウンッ」の速さ。")]
        public float revLimitCutRateHz = 18f;
        [Range(0f, 1f)] public float revLimitCutDuty = 0.5f;
        [Tooltip("カット中の回転落ち割合（ピッチが上下に暴れる）。")]
        [Range(0f, 0.5f)] public float revLimitRpmDrop = 0.1f;
        [Tooltip("カット中の燃焼の強さ（0=無音、1=変化なし）。")]
        [Range(0f, 1f)] public float revLimitCutAmp = 0.55f;
        [Range(0f, 1f)] public float revLimitBangLevel = 0f;

        /// <summary>Core の純粋C#モデルへ変換する。</summary>
        public EngineModel ToModel()
        {
            var m = new EngineModel
            {
                Cylinders = cylinders,
                Stroke = fourStroke ? StrokeType.FourStroke : StrokeType.TwoStroke,
                DryMix = dryMix,
                BrightnessEnabled = brightnessEnabled,
                BrightnessMinCutoffHz = brightnessMinCutoffHz,
                BrightnessMaxCutoffHz = brightnessMaxCutoffHz,
                OutputGain = outputGain,
                RpmVolumeLowGain = rpmVolumeLowGain,
                RpmVolumeHighGain = rpmVolumeHighGain,
                RpmVolumeRefRpm = rpmVolumeRefRpm,
                SaturationEnabled = saturationEnabled,
                SaturationDrive = saturationDrive,
                SaturationMix = saturationMix,
                ExhaustResonanceEnabled = exhaustResonanceEnabled,
                ExhaustPipeFundamentalHz = exhaustPipeFundamentalHz,
                ExhaustResonanceFeedback = exhaustResonanceFeedback,
                ExhaustResonanceDampingHz = exhaustResonanceDampingHz,
                ExhaustResonanceMix = exhaustResonanceMix,
                MufflerEnabled = mufflerEnabled,
                MufflerLowpassHz = mufflerLowpassHz,
                MufflerNotchHz = mufflerNotchHz,
                MufflerNotchQ = mufflerNotchQ,
                PulseAttackSeconds = pulseAttackSeconds,
                PulseDecayFraction = pulseDecayFraction,
                TimingJitter = timingJitter,
                AmplitudeJitter = amplitudeJitter,
                TurboEnabled = turboEnabled,
                TurboMaxBoost = turboMaxBoost,
                TurboThresholdRpm = turboThresholdRpm,
                TurboSpoolRangeRpm = turboSpoolRangeRpm,
                TurboSpoolUpSeconds = turboSpoolUpSeconds,
                TurboSpoolDownSeconds = turboSpoolDownSeconds,
                TurboWhistleMinHz = turboWhistleMinHz,
                TurboWhistleMaxHz = turboWhistleMaxHz,
                TurboWhistleRefRpm = turboWhistleRefRpm,
                TurboWhistleLevel = turboWhistleLevel,
                TurboInductionLevel = turboInductionLevel,
                WastegateFlutterLevel = wastegateFlutterLevel,
                WastegateFlutterRateHz = wastegateFlutterRateHz,
                WastegateThreshold = wastegateThreshold,
                BlowOffLevel = blowOffLevel,
                BlowOffDecaySeconds = blowOffDecaySeconds,
                BlowOffToneHz = blowOffToneHz,
                BlowOffQ = blowOffQ,
                BlowOffMinBoost = blowOffMinBoost,
                BlowOffLiftThreshold = blowOffLiftThreshold,
                VtecEnabled = vtecEnabled,
                VtecEngageRpm = vtecEngageRpm,
                VtecDisengageRpm = vtecDisengageRpm,
                VtecCrossfadeSeconds = vtecCrossfadeSeconds,
                VtecRaspToneHz = vtecRaspToneHz,
                VtecRaspQ = vtecRaspQ,
                VtecRaspLevel = vtecRaspLevel,
                VtecDriveBoost = vtecDriveBoost,
                VtecBrightnessBoostHz = vtecBrightnessBoostHz,
                VtecGainBoost = vtecGainBoost,
                RevLimitEnabled = revLimitEnabled,
                RevLimitRpm = revLimitRpm,
                RevLimitCutRateHz = revLimitCutRateHz,
                RevLimitCutDuty = revLimitCutDuty,
                RevLimitRpmDrop = revLimitRpmDrop,
                RevLimitCutAmp = revLimitCutAmp,
                RevLimitBangLevel = revLimitBangLevel,
                OverrunPopLevel = overrunPopLevel,
                OverrunLoadThreshold = overrunLoadThreshold,
                OverrunMinRpm = overrunMinRpm,
                OverrunPopsPerSecond = overrunPopsPerSecond,
                OverrunPopToneHz = overrunPopToneHz,
                OverrunPopQ = overrunPopQ,
                OverrunPopDecaySeconds = overrunPopDecaySeconds,
                OverrunRequiresDeceleration = overrunRequiresDeceleration,
                OverrunDecelThresholdRpmPerSec = overrunDecelThresholdRpmPerSec,
            };
            if (resonances != null)
            {
                foreach (var r in resonances)
                    m.Resonances.Add(new ResonanceBand(r.frequencyHz, r.q, r.gain));
            }
            if (firingPattern != null)
            {
                foreach (var p in firingPattern)
                    m.FiringPattern.Add(p);
            }
            return m;
        }
    }
}
