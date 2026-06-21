using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using EngineSim.Core;
using EngineSim.Runtime;

namespace EngineSim.Editor
{
    /// <summary>
    /// エンジン音シミュレーターのGUI。パラメータを編集し、rpm/load を動かしながら試聴する。
    ///  - 再生モード：シーンの EngineSoundSource にスライダー値をリアルタイム反映（生の即試聴）。
    ///  - 編集モード：Core でオフラインに回転スイープを合成し、WAV に書き出してその場で再生。
    /// </summary>
    public class EngineSimulatorWindow : EditorWindow
    {
        // ドメインリロード（再生モード切替・再コンパイル）をまたいで参照を保持するため SerializeField
        [SerializeField] private EngineModelAsset _asset;
        private UnityEditor.Editor _assetEditor; // ドメインリロードで null になり得る → OnGUIで作り直す
        [SerializeField] private TransmissionAsset _transmission;
        private UnityEditor.Editor _transmissionEditor;
        private EngineSoundSource _source;

        private float _rpm = 900f;
        private float _load = 0.2f;
        private bool _auto = true;
        private float _throttle = 0f;
        private float _brake = 0f;
        private Vector2 _scroll;

        [MenuItem("Window/EngineSim/Simulator")]
        public static void Open()
        {
            var w = GetWindow<EngineSimulatorWindow>("Engine Simulator");
            w.minSize = new Vector2(360, 480);
            w.Show();
        }

        private void OnDisable()
        {
            if (_assetEditor != null) DestroyImmediate(_assetEditor);
            if (_transmissionEditor != null) DestroyImmediate(_transmissionEditor);
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("エンジンモデル", EditorStyles.boldLabel);
            var newAsset = (EngineModelAsset)EditorGUILayout.ObjectField("Model Asset", _asset, typeof(EngineModelAsset), false);
            if (newAsset != _asset)
            {
                _asset = newAsset;
                if (_assetEditor != null) { DestroyImmediate(_assetEditor); _assetEditor = null; }
            }

            // ドメインリロードで _assetEditor が null になっても（_asset は残る）作り直す。
            // ターゲットがズレている場合も作り直す。
            if (_asset != null && (_assetEditor == null || _assetEditor.target != _asset))
            {
                if (_assetEditor != null) DestroyImmediate(_assetEditor);
                _assetEditor = UnityEditor.Editor.CreateEditor(_asset);
            }

            if (_asset == null)
            {
                EditorGUILayout.HelpBox("EngineSim/Engine Model アセットを作成して割り当ててください。\n(Project右クリック → Create → EngineSim → Engine Model)", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }

            EditorGUILayout.Space();
            DrawTransport();

            if (_auto)
            {
                EditorGUILayout.Space();
                DrawTransmission();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("パラメータ", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            if (_assetEditor != null) _assetEditor.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck())
            {
                // 再生中ならパラメータ変更を即時反映
                if (Application.isPlaying && _source != null) _source.Rebuild();
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawTransport()
        {
            EditorGUILayout.LabelField("試聴", EditorStyles.boldLabel);

            _auto = EditorGUILayout.ToggleLeft("オートマ（アクセルだけで運転）", _auto);

            if (_auto)
            {
                _throttle = EditorGUILayout.Slider("アクセル", _throttle, 0f, 1f);
                _brake = EditorGUILayout.Slider("ブレーキ", _brake, 0f, 1f);
            }
            else
            {
                _rpm = EditorGUILayout.Slider("回転数 (rpm)", _rpm, 0f, 9000f);
                _load = EditorGUILayout.Slider("負荷 / スロットル", _load, 0f, 1f);
            }

            if (Application.isPlaying)
            {
                if (_source == null) _source = FindObjectOfType<EngineSoundSource>();

                if (_source == null)
                {
                    if (GUILayout.Button("シーンに音源を生成して再生"))
                        CreatePreviewSource();
                }
                else
                {
                    if (_source.modelAsset != _asset)
                    {
                        _source.modelAsset = _asset;
                        _source.Rebuild();
                    }
                    _source.autoTransmission = _auto;

                    if (_auto)
                    {
                        // ウィンドウ側が未指定ならコンポーネント側の割当を採用（null上書きで既定に戻さない）
                        if (_transmission == null && _source.transmission != null)
                        {
                            _transmission = _source.transmission;
                        }
                        else if (_source.transmission != _transmission)
                        {
                            _source.transmission = _transmission;
                            _source.ApplyTransmission();
                        }
                        _source.throttle = _throttle;
                        _source.brake = _brake;
                        var dyn = _source.Dynamics;
                        if (dyn != null)
                            EditorGUILayout.HelpBox(
                                $"● 運転中　{dyn.Rpm:0} rpm　/　{dyn.Gear} 速　/　{dyn.SpeedKmh:0} km/h",
                                MessageType.None);
                    }
                    else
                    {
                        _source.rpm = _rpm;
                        _source.load = _load;
                        EditorGUILayout.HelpBox("● 再生中（スライダーで即変化）", MessageType.None);
                    }
                }
            }
            else
            {
                EditorGUILayout.HelpBox("再生モードで生試聴、または↓でWAV書き出し", MessageType.Info);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_auto ? "オートマ試走をWAV書き出し" : "回転スイープをWAV書き出し"))
                    BakeAndPlay();
                if (Application.isPlaying && _source != null && GUILayout.Button("パラメータ再反映"))
                    _source.Rebuild();
            }

            Repaint();
        }

        private void CreatePreviewSource()
        {
            var go = new GameObject("EngineSoundPreview");
            var src = go.AddComponent<EngineSoundSource>();
            src.modelAsset = _asset;
            src.transmission = _transmission;
            src.autoTransmission = _auto;
            src.rpm = _rpm;
            src.load = _load;
            src.throttle = _throttle;
            src.brake = _brake;
            src.ApplyTransmission(); // transmission をセットした後に必ず反映する
            _source = src;
            Selection.activeGameObject = go;
        }

        private void DrawTransmission()
        {
            EditorGUILayout.LabelField("トランスミッション設定（段数＝ギア比の要素数）", EditorStyles.boldLabel);

            var newTrans = (TransmissionAsset)EditorGUILayout.ObjectField("Transmission Asset", _transmission, typeof(TransmissionAsset), false);
            if (newTrans != _transmission)
            {
                _transmission = newTrans;
                if (_transmissionEditor != null) { DestroyImmediate(_transmissionEditor); _transmissionEditor = null; }
                PushTransmissionToSource();
            }

            if (_transmission == null)
            {
                EditorGUILayout.HelpBox("Transmission アセット未割当（既定の5速で走行）。\nProject右クリック → Create → EngineSim → Transmission で作成。", MessageType.Info);
                return;
            }

            if (_transmissionEditor == null || _transmissionEditor.target != _transmission)
            {
                if (_transmissionEditor != null) DestroyImmediate(_transmissionEditor);
                _transmissionEditor = UnityEditor.Editor.CreateEditor(_transmission);
            }

            EditorGUI.BeginChangeCheck();
            _transmissionEditor.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck()) PushTransmissionToSource();
        }

        private void PushTransmissionToSource()
        {
            if (Application.isPlaying && _source != null)
            {
                _source.transmission = _transmission;
                _source.ApplyTransmission();
            }
        }

        // --- 編集モード用：オフライン合成 → WAV → 再生 ---

        private void BakeAndPlay()
        {
            const int sampleRate = 48000;
            var synth = new EngineSynth(_asset.ToModel(), sampleRate, 0.005, 12345);
            var samples = new System.Collections.Generic.List<float>();

            if (_auto)
            {
                // アクセルだけで試走：発進→巡航→惰行→ブリッピング→惰行
                var dyn = new EngineDynamics();
                RenderAuto(synth, dyn, samples, sampleRate, 6.0, 1.0);            // 発進・加速
                RenderAuto(synth, dyn, samples, sampleRate, 4.0, 0.0);            // 惰行
                RenderAuto(synth, dyn, samples, sampleRate, 3.0, 1.0);            // 再加速
                RenderAuto(synth, dyn, samples, sampleRate, 5.0, 0.0, brake: 0.8); // ブレーキ急減速
            }
            else
            {
                // アイドル → 吹け上がり → ホールド → アクセルオフ
                RenderSeg(synth, samples, sampleRate, 1.5, 900, 900, 0.15, 0.15);
                RenderSeg(synth, samples, sampleRate, 2.5, 900, 6500, 0.3, 0.95);
                RenderSeg(synth, samples, sampleRate, 1.0, 6500, 6500, 0.95, 0.95);
                RenderSeg(synth, samples, sampleRate, 2.0, 6500, 900, 0.05, 0.05);
            }

            string dir = "Assets/EngineSynth/Preview";
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string path = dir + "/preview.wav";
            WriteWav16(path, samples.ToArray(), sampleRate);
            AssetDatabase.ImportAsset(path);

            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            EditorGUIUtility.PingObject(clip);
            TryPlayClipInEditor(clip);
            Debug.Log($"[EngineSim] 試聴WAVを書き出しました: {path}");
        }

        // オートマ：アクセル一定の区間を、車両ダイナミクスで回転数を動かしながら合成
        private static void RenderAuto(EngineSynth synth, EngineDynamics dyn,
                                       System.Collections.Generic.List<float> sink, int sr, double seconds, double throttle, double brake = 0.0)
        {
            int total = (int)(seconds * sr);
            const int block = 512;
            int done = 0;
            while (done < total)
            {
                int n = Math.Min(block, total - done);
                dyn.Step(throttle, brake, n / (double)sr);
                var buf = new float[n];
                synth.FillBuffer(dyn.Rpm, throttle, buf); // 負荷 ≒ アクセル開度
                sink.AddRange(buf);
                done += n;
            }
        }

        private static void RenderSeg(EngineSynth synth, System.Collections.Generic.List<float> sink, int sr,
                                      double seconds, double rpm0, double rpm1, double load0, double load1)
        {
            int total = (int)(seconds * sr);
            const int block = 1024;
            int done = 0;
            while (done < total)
            {
                int n = Math.Min(block, total - done);
                double t = total <= 1 ? 0.0 : (done + n * 0.5) / total;
                var buf = new float[n];
                synth.FillBuffer(rpm0 + (rpm1 - rpm0) * t, load0 + (load1 - load0) * t, buf);
                sink.AddRange(buf);
                done += n;
            }
        }

        private static void WriteWav16(string path, float[] data, int sampleRate)
        {
            using var fs = File.Create(path);
            using var bw = new BinaryWriter(fs);
            int dataSize = data.Length * 2;
            bw.Write(new[] { 'R', 'I', 'F', 'F' });
            bw.Write(36 + dataSize);
            bw.Write(new[] { 'W', 'A', 'V', 'E' });
            bw.Write(new[] { 'f', 'm', 't', ' ' });
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(new[] { 'd', 'a', 't', 'a' });
            bw.Write(dataSize);
            foreach (var f in data)
            {
                float c = f < -1f ? -1f : (f > 1f ? 1f : f);
                bw.Write((short)Mathf.RoundToInt(c * 32767f));
            }
        }

        /// <summary>編集モードでも AudioClip を鳴らす（内部 AudioUtil をリフレクションで叩く。失敗しても無害）。</summary>
        private static void TryPlayClipInEditor(AudioClip clip)
        {
            if (clip == null) return;
            try
            {
                var asm = typeof(AudioImporter).Assembly;
                var audioUtil = asm.GetType("UnityEditor.AudioUtil");
                if (audioUtil == null) return;

                // バージョンによりメソッド名/シグネチャが異なるので候補を順に試す
                MethodInfo m =
                    audioUtil.GetMethod("PlayPreviewClip", new[] { typeof(AudioClip), typeof(int), typeof(bool) })
                    ?? audioUtil.GetMethod("PlayClip", new[] { typeof(AudioClip), typeof(int), typeof(bool) })
                    ?? audioUtil.GetMethod("PlayClip", new[] { typeof(AudioClip) });

                if (m == null) return;
                object[] args = m.GetParameters().Length == 3
                    ? new object[] { clip, 0, false }
                    : new object[] { clip };
                m.Invoke(null, args);
            }
            catch
            {
                // 再生に失敗しても WAV は保存済み。ダブルクリックで再生できる。
            }
        }
    }
}
