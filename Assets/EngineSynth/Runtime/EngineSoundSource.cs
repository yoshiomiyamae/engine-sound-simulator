using UnityEngine;
using EngineSim.Core;

namespace EngineSim.Runtime
{
    /// <summary>
    /// エンジン音をリアルタイム生成して鳴らす MonoBehaviour。
    /// 同じ GameObject の AudioSource の DSP チェーンに割り込み（OnAudioFilterRead）、
    /// Core の <see cref="EngineSynth"/> で毎フレーム分のサンプルを合成する。
    /// rpm / load を外部（車両ロジックやシミュレーターGUI）から与えるだけで音が出る。
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    [AddComponentMenu("EngineSim/Engine Sound Source")]
    public class EngineSoundSource : MonoBehaviour
    {
        [Tooltip("鳴らすエンジンモデル。")]
        public EngineModelAsset modelAsset;

        [Range(0f, 9000f)] public float rpm = 900f;
        [Range(0f, 1f)] public float load = 0.2f;
        public int seed = 12345;

        [Header("オートマ（アクセルだけで運転）")]
        [Tooltip("ONにすると rpm/load はアクセル開度から自動算出される（手動の rpm/load は無視）。")]
        public bool autoTransmission = false;
        [Range(0f, 1f)] public float throttle = 0f;
        [Range(0f, 1f)] public float brake = 0f;
        [Tooltip("トランスミッション設定（未割当なら既定値）。")]
        public TransmissionAsset transmission;

        private EngineSynth _synth;
        private EngineDynamics _dynamics;
        private int _sampleRate;
        private float[] _mono;
        private readonly object _lock = new object();

        /// <summary>オートマの内部状態（ギア・車速表示用）。</summary>
        public EngineDynamics Dynamics => _dynamics;

        private void OnEnable()
        {
            EnsureAudioSourcePlaying();
            if (_dynamics == null) _dynamics = new EngineDynamics();
            ApplyTransmission();
            Rebuild();
        }

        /// <summary>トランスミッション（駆動系）とエンジン物理をダイナミクスへ反映する。</summary>
        public void ApplyTransmission()
        {
            if (_dynamics == null) _dynamics = new EngineDynamics();
            if (transmission != null) transmission.Apply(_dynamics); // 駆動系
            ApplyEnginePhysics();                                    // エンジン側
        }

        /// <summary>
        /// エンジン物理（アイドル・レッドライン・トルク・VTEC・レブリミッター）を車両ダイナミクスへ同期する。
        /// これらはエンジンの特性なのでエンジンモデル側に持ち、駆動系（トランスミッション）には置かない。
        /// </summary>
        private void ApplyEnginePhysics()
        {
            if (_dynamics == null || modelAsset == null) return;
            _dynamics.IdleRpm = modelAsset.idleRpm;
            _dynamics.RedlineRpm = modelAsset.redlineRpm;
            _dynamics.MaxTorque = modelAsset.maxTorque;
            _dynamics.PeakTorqueRpm = modelAsset.peakTorqueRpm;
            _dynamics.EngineBrakingTorque = modelAsset.engineBrakingTorque;
            _dynamics.VtecEnabled = modelAsset.vtecEnabled;
            _dynamics.VtecEngageRpm = modelAsset.vtecEngageRpm;
            _dynamics.VtecTorqueBoost = modelAsset.vtecTorqueBoost;
            _dynamics.RevLimitEnabled = modelAsset.revLimitEnabled;
            _dynamics.RevLimitRpm = modelAsset.revLimitRpm;
        }

        private void Update()
        {
            if (autoTransmission && _dynamics != null)
            {
                ApplyEnginePhysics(); // エンジン特性を毎フレーム同期（インスペクタでの即時調整に追従）
                _dynamics.Step(throttle, brake, Time.deltaTime);
                rpm = (float)_dynamics.Rpm;
                load = throttle; // 負荷 ≒ アクセル開度（明るさ・オーバーランの駆動に使う）
            }
        }

        /// <summary>モデルを読み直してシンセを作り直す（パラメータ変更後に呼ぶ）。</summary>
        public void Rebuild()
        {
            _sampleRate = AudioSettings.outputSampleRate;
            var synth = modelAsset != null
                ? new EngineSynth(modelAsset.ToModel(), _sampleRate, 0.005, seed)
                : null;
            lock (_lock) { _synth = synth; }
        }

        /// <summary>OnAudioFilterRead を受け取れるよう、無音ループクリップで AudioSource を回しておく。</summary>
        private void EnsureAudioSourcePlaying()
        {
            var src = GetComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.loop = true;
            src.playOnAwake = true;
            if (src.clip == null)
            {
                int sr = AudioSettings.outputSampleRate;
                src.clip = AudioClip.Create("EngineSilentDriver", sr, 1, sr, false);
            }
            if (!src.isPlaying) src.Play();
        }

        // オーディオスレッドで呼ばれる。data はチャンネルインターリーブ。
        private void OnAudioFilterRead(float[] data, int channels)
        {
            EngineSynth synth;
            lock (_lock) { synth = _synth; }
            if (synth == null || channels <= 0) return;

            int frames = data.Length / channels;
            if (_mono == null || _mono.Length != frames) _mono = new float[frames];

            synth.FillBuffer(rpm, load, _mono);

            int idx = 0;
            for (int f = 0; f < frames; f++)
            {
                float s = _mono[f];
                for (int c = 0; c < channels; c++) data[idx++] = s;
            }
        }
    }
}
