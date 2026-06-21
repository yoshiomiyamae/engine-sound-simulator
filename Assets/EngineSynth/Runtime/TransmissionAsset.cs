using System.Collections.Generic;
using UnityEngine;
using EngineSim.Core;

namespace EngineSim.Runtime
{
    /// <summary>
    /// トランスミッション＆車両ダイナミクスの設定アセット（.asset）。
    /// ギア段数（＝ギア比リストの要素数）・変速点・車両特性を編集／保存できる。
    /// 音響モデル（<see cref="EngineModelAsset"/>）とは別レイヤ（車両側）。
    /// </summary>
    [CreateAssetMenu(menuName = "EngineSim/Transmission", fileName = "Transmission")]
    public class TransmissionAsset : ScriptableObject
    {
        [Header("ギア（要素数＝段数。上から1速…）")]
        public List<float> gearRatios = new List<float> { 3.5f, 2.1f, 1.4f, 1.0f, 0.8f };
        public float finalDrive = 3.9f;
        public float driveEfficiency = 0.9f;

        [Header("変速点")]
        public float shiftUpRpm = 6000f;
        [Tooltip("踏んでいる時のダウンシフトrpm（緩め）。")]
        public float shiftDownRpm = 2200f;
        [Tooltip("アクセルオフ時のダウンシフトrpm（高め＝エンジンブレーキでこまめに落とす）。")]
        public float coastDownshiftRpm = 3700f;
        [Range(0f, 1f)] public float coastThrottle = 0.15f;
        public float shiftCooldownSeconds = 0.6f;

        // ※ エンジン特性（アイドル/レッドライン/トルク/エンジンブレーキ/VTEC/レブリミッター）は
        //    エンジンの機構なので EngineModelAsset 側に置き、ランタイムで車両へ同期する（駆動系には持たない）。

        [Header("車両")]
        public float mass = 1200f;
        public float dragCoefficient = 0.55f;
        public float rollingResistance = 250f;
        public float wheelRadius = 0.3f;
        [Tooltip("ブレーキ全踏みの制動力[N]。大きいほどよく止まる。")]
        public float maxBrakeForce = 9000f;
        [Tooltip("エンジン+フライホイールの回転慣性[kg·m^2]。重いほど吹け上がりが鈍く、軽いほどレスポンス鋭い。")]
        public float flywheelInertia = 0.15f;

        /// <summary>この設定を EngineDynamics に反映する（走行状態は保持）。</summary>
        public void Apply(EngineDynamics d)
        {
            if (d == null) return;

            if (gearRatios != null && gearRatios.Count > 0)
            {
                var ratios = new double[gearRatios.Count];
                for (int i = 0; i < ratios.Length; i++) ratios[i] = gearRatios[i];
                d.GearRatios = ratios;
            }
            d.FinalDrive = finalDrive;
            d.DriveEfficiency = driveEfficiency;

            d.ShiftUpRpm = shiftUpRpm;
            d.ShiftDownRpm = shiftDownRpm;
            d.CoastDownshiftRpm = coastDownshiftRpm;
            d.CoastThrottle = coastThrottle;
            d.ShiftCooldownSeconds = shiftCooldownSeconds;

            d.Mass = mass;
            d.DragCoefficient = dragCoefficient;
            d.RollingResistance = rollingResistance;
            d.WheelRadius = wheelRadius;
            d.MaxBrakeForce = maxBrakeForce;
            d.FlywheelInertia = flywheelInertia;
            // エンジン特性(アイドル/レッドライン/トルク/VTEC/レブリミッター)は EngineSoundSource が
            // エンジンモデルから同期する（駆動系には持たない）。
        }
    }
}
