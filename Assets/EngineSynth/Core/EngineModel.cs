using System.Collections.Generic;

namespace EngineSim.Core
{
    /// <summary>エンジンの行程方式。</summary>
    public enum StrokeType
    {
        /// <summary>2ストローク：毎回転燃焼する。</summary>
        TwoStroke,
        /// <summary>4ストローク：2回転に1回燃焼する。</summary>
        FourStroke
    }

    /// <summary>
    /// 共鳴ピーク1本ぶんの定義（排気/車体などのフォルマント）。
    /// バンドパスで励起信号から切り出し、Gain の重みで本線にミックスする。
    /// </summary>
    public struct ResonanceBand
    {
        /// <summary>中心周波数[Hz]。</summary>
        public double FrequencyHz;
        /// <summary>尖鋭度。大きいほど鋭い共鳴。</summary>
        public double Q;
        /// <summary>ミックス重み（線形）。</summary>
        public double Gain;

        public ResonanceBand(double frequencyHz, double q, double gain)
        {
            FrequencyHz = frequencyHz;
            Q = q;
            Gain = gain;
        }
    }

    /// <summary>
    /// エンジン音モデルのパラメータ（マイルストーン1の最小版）。
    /// UnityEngine には依存しない純粋C#。後段で共鳴・過給機などのパラメータを足していく。
    /// </summary>
    public sealed class EngineModel
    {
        /// <summary>気筒数。</summary>
        public int Cylinders { get; set; } = 4;

        /// <summary>行程方式（2/4ストローク）。</summary>
        public StrokeType Stroke { get; set; } = StrokeType.FourStroke;

        /// <summary>
        /// クランク1回転あたりの点火回数。
        ///   4ストローク: 気筒数 / 2 （2回転で全気筒が1回ずつ燃焼）
        ///   2ストローク: 気筒数   （1回転で全気筒が1回ずつ燃焼）
        /// </summary>
        public double FiringsPerRevolution =>
            Stroke == StrokeType.FourStroke ? Cylinders / 2.0 : Cylinders;

        /// <summary>1サイクル(全気筒が1回ずつ燃焼)あたりの回転数。4ストローク=2、2ストローク=1。</summary>
        public double RevolutionsPerCycle => Stroke == StrokeType.FourStroke ? 2.0 : 1.0;

        /// <summary>指定回転数での1サイクルの周波数[Hz]（サイクル位相の進む速さ）。</summary>
        public double CycleFrequencyHz(double rpm) => (rpm / 60.0) / RevolutionsPerCycle;

        /// <summary>
        /// 指定回転数(rpm)での点火（基本）周波数[Hz]。
        /// f = (rpm / 60) * FiringsPerRevolution
        /// </summary>
        public double FiringFrequencyHz(double rpm) => (rpm / 60.0) * FiringsPerRevolution;

        // --- M2: 共鳴・音色 ---

        /// <summary>共鳴を通さない素の励起信号を混ぜる割合（0..1）。</summary>
        public double DryMix { get; set; } = 1.0;

        /// <summary>共鳴ピーク群（排気/車体などのフォルマント）。空なら素のパルス列。</summary>
        public List<ResonanceBand> Resonances { get; } = new List<ResonanceBand>();

        /// <summary>負荷で高域カットオフを動かすブライトネス（明るさ）を有効にするか。</summary>
        public bool BrightnessEnabled { get; set; } = false;

        /// <summary>負荷0のときのブライトネス・ローパスのカットオフ[Hz]（暗い）。</summary>
        public double BrightnessMinCutoffHz { get; set; } = 1500.0;

        /// <summary>負荷1のときのブライトネス・ローパスのカットオフ[Hz]（明るい）。</summary>
        public double BrightnessMaxCutoffHz { get; set; } = 9000.0;

        /// <summary>最終出力ゲイン。</summary>
        public double OutputGain { get; set; } = 1.0;

        // --- rpm-音量カーブ（高回転で大きくする。固定共鳴で痩せる分を補償）---

        /// <summary>低回転側のゲイン倍率。</summary>
        public double RpmVolumeLowGain { get; set; } = 1.0;

        /// <summary>高回転側（RpmVolumeRefRpm以上）のゲイン倍率。1より大で高回転を持ち上げる。</summary>
        public double RpmVolumeHighGain { get; set; } = 1.6;

        /// <summary>High側ゲインに達する基準回転数。Low→Highをrpm/Refで補間。</summary>
        public double RpmVolumeRefRpm { get; set; } = 7000.0;

        // --- サチュレーション（非線形に潰して倍音を生成＝実車の厚み・ザラつき）---

        /// <summary>サチュレーション（歪み）を有効にするか。</summary>
        public bool SaturationEnabled { get; set; } = false;

        /// <summary>ドライブ量。大きいほど強く潰れて倍音が増える（1≒軽い、3〜5で濃い）。</summary>
        public double SaturationDrive { get; set; } = 2.0;

        /// <summary>原音とのミックス（0=ドライ、1=フル歪み）。</summary>
        public double SaturationMix { get; set; } = 0.6;

        // --- 排気管の定在波共鳴（チューンドパイプ）---

        /// <summary>排気管の定在波共鳴を有効にするか（「鳴き」を作る）。</summary>
        public bool ExhaustResonanceEnabled { get; set; } = false;

        /// <summary>排気管の基音周波数[Hz]。短い管＝高い。</summary>
        public double ExhaustPipeFundamentalHz { get; set; } = 120.0;

        /// <summary>共鳴の強さ（0..1）。大きいほど鋭く鳴く。</summary>
        public double ExhaustResonanceFeedback { get; set; } = 0.85;

        /// <summary>共鳴ループのローパス・カットオフ[Hz]（管壁損失）。</summary>
        public double ExhaustResonanceDampingHz { get; set; } = 4000.0;

        /// <summary>共鳴音を混ぜる割合（0..1）。</summary>
        public double ExhaustResonanceMix { get; set; } = 0.3;

        // --- マフラー（拡張室ローパス＋ヘルムホルツ・ノッチ）---

        /// <summary>マフラーを有効にするか。</summary>
        public bool MufflerEnabled { get; set; } = false;

        /// <summary>拡張室ローパスのカットオフ[Hz]（高域を削って角を取る）。</summary>
        public double MufflerLowpassHz { get; set; } = 4000.0;

        /// <summary>ヘルムホルツ・ノッチの周波数[Hz]（耳障りなドローンを消す。0=無効）。</summary>
        public double MufflerNotchHz { get; set; } = 0.0;

        /// <summary>ヘルムホルツ・ノッチのQ。</summary>
        public double MufflerNotchQ { get; set; } = 3.0;

        // --- M3: 不等間隔点火・ゆらぎ ---

        /// <summary>
        /// 1サイクル内の各点火の位置（[0,1) を昇順、要素数＝1サイクルの点火数）。
        /// 空なら気筒数ぶんの等間隔（i/Cylinders）。不等間隔にすると V8/Vツインのキャラが出る。
        /// </summary>
        public List<double> FiringPattern { get; } = new List<double>();

        /// <summary>
        /// 燃焼パルスの立ち上がり時間[秒]。0=瞬間（デジタルなプチ音・エイリアシングの原因）。
        /// 0.3〜0.8ms 程度の極短いアタックで角が取れてクリックが消える。
        /// </summary>
        public double PulseAttackSeconds { get; set; } = 0.0003;

        /// <summary>
        /// 燃焼パルスの減衰を点火周期に対する割合で決める（0より大で有効）。
        /// 0.35＝周期の35%で1/eに減衰。これにより高回転でもパルスが溶けず、音量が一定に保たれる。
        /// 0にすると固定減衰（ctorの pulseDecaySeconds）にフォールバック。
        /// </summary>
        public double PulseDecayFraction { get; set; } = 0.35;

        /// <summary>点火タイミングのゆらぎ量（平均点火間隔に対する標準偏差の割合。0=無し）。</summary>
        public double TimingJitter { get; set; } = 0.0;

        /// <summary>燃焼の強さ（振幅）のゆらぎ量（標準偏差の割合。0=無し）。</summary>
        public double AmplitudeJitter { get; set; } = 0.0;

        // --- M4: 過給機（ターボ） ---

        /// <summary>ターボを有効にするか。</summary>
        public bool TurboEnabled { get; set; } = false;

        /// <summary>最大ブースト（正規化 0..1）。</summary>
        public double TurboMaxBoost { get; set; } = 1.0;

        /// <summary>ブーストが立ち上がり始める回転数。</summary>
        public double TurboThresholdRpm { get; set; } = 2500.0;

        /// <summary>閾値からこの回転幅で最大ブーストに達する。</summary>
        public double TurboSpoolRangeRpm { get; set; } = 2000.0;

        /// <summary>スプールアップ（ブースト上昇）の時定数[秒]。ターボラグ。</summary>
        public double TurboSpoolUpSeconds { get; set; } = 0.6;

        /// <summary>スプールダウン（ブースト低下）の時定数[秒]。</summary>
        public double TurboSpoolDownSeconds { get; set; } = 0.4;

        /// <summary>ホイッスル周波数：低回転側[Hz]。音程はブーストでなく回転数(タービン軸速)で動く。</summary>
        public double TurboWhistleMinHz { get; set; } = 1500.0;

        /// <summary>ホイッスル周波数：高回転側[Hz]。</summary>
        public double TurboWhistleMaxHz { get; set; } = 5000.0;

        /// <summary>ホイッスルが最高音程に達する基準回転数。音程 = Min→Max を rpm/RefRpm で補間。</summary>
        public double TurboWhistleRefRpm { get; set; } = 8000.0;

        /// <summary>ホイッスルの最大音量（0=無効）。ブーストでスケールする（＝音量はブースト、音程は回転）。</summary>
        public double TurboWhistleLevel { get; set; } = 0.0;

        /// <summary>吸気roar（ブースト連動の広帯域ノイズ）の最大音量（0=無効）。</summary>
        public double TurboInductionLevel { get; set; } = 0.0;

        // --- ウェイストゲート（ブースト上限での規制フラッター）---

        /// <summary>ウェイストゲート・フラッターの音量（0=無効）。「ブラブラ」というチャタリング。</summary>
        public double WastegateFlutterLevel { get; set; } = 0.0;

        /// <summary>フラッターの周期[Hz]。</summary>
        public double WastegateFlutterRateHz { get; set; } = 25.0;

        /// <summary>最大ブーストに対しこの割合を超えたら規制が働きフラッターが出る（0..1）。</summary>
        public double WastegateThreshold { get; set; } = 0.85;

        // --- ブローオフ／ダンプバルブ（アクセルオフで加圧空気が抜ける「コー」）---

        /// <summary>ブローオフの音量（0=無効）。アクセルを閉じた瞬間にブーストが残っていると鳴る。</summary>
        public double BlowOffLevel { get; set; } = 0.0;

        /// <summary>「コー」の減衰時間[秒]。空気が抜けきるまで。</summary>
        public double BlowOffDecaySeconds { get; set; } = 0.25;

        /// <summary>抜け音の帯域中心[Hz]。低め＝こもった「コー」、高め＝「プシャー」。</summary>
        public double BlowOffToneHz { get; set; } = 1100.0;

        /// <summary>抜け音の帯域幅（Q）。小さいほど広く空気っぽい。</summary>
        public double BlowOffQ { get; set; } = 1.0;

        /// <summary>これ以上ブーストが残っている時だけ抜ける（0..1）。</summary>
        public double BlowOffMinBoost { get; set; } = 0.25;

        /// <summary>アクセル開度がこれだけ急に下がったらブローオフ発動（負荷の落差）。</summary>
        public double BlowOffLiftThreshold { get; set; } = 0.2;

        // --- M4: オーバーラン（アクセルオフのパンパン/バックファイア） ---

        /// <summary>オーバーラン時のパン音の音量（0=無効）。</summary>
        public double OverrunPopLevel { get; set; } = 0.0;

        /// <summary>これ未満の負荷を「アクセルオフ」とみなす。</summary>
        public double OverrunLoadThreshold { get; set; } = 0.2;

        /// <summary>この回転数以上でのみオーバーラン音を出す。</summary>
        public double OverrunMinRpm { get; set; } = 2500.0;

        /// <summary>オーバーラン中のパン音の発生頻度[回/秒]。</summary>
        public double OverrunPopsPerSecond { get; set; } = 12.0;

        /// <summary>パン音の帯域中心[Hz]。低め(200〜350)で「ドンッ」という胴のある破裂、高めで乾いた「パンッ」。</summary>
        public double OverrunPopToneHz { get; set; } = 250.0;

        /// <summary>パン音の帯域幅（Q）。小さいほど広く、大きいほど締まった共鳴。</summary>
        public double OverrunPopQ { get; set; } = 0.8;

        /// <summary>パン音1発の減衰時間[秒]。</summary>
        public double OverrunPopDecaySeconds { get; set; } = 0.03;

        /// <summary>
        /// パン音を「減速中のみ」に限定するか（true=実車的）。
        /// false にすると、アクセル全閉＆高回転の状態なら回転一定でも鳴り続ける（クラックル排気向け）。
        /// </summary>
        public bool OverrunRequiresDeceleration { get; set; } = true;

        /// <summary>減速とみなす最小の回転低下率[rpm/秒]。これ以上の速さで下がっている時だけパン音。</summary>
        public double OverrunDecelThresholdRpmPerSec { get; set; } = 200.0;

        // --- VTEC（可変バルブ：高回転で凶暴カムに切替＝音色が豹変）---

        /// <summary>VTEC（カム切替）を有効にするか。</summary>
        public bool VtecEnabled { get; set; } = false;

        /// <summary>凶暴カムに切り替わる回転数。</summary>
        public double VtecEngageRpm { get; set; } = 5800.0;

        /// <summary>おとなしいカムに戻る回転数（EngageRpmより低くしてヒステリシス）。</summary>
        public double VtecDisengageRpm { get; set; } = 5500.0;

        /// <summary>切替時の音色クロスフェードの時定数[秒]（小さい＝カチッと切替）。</summary>
        public double VtecCrossfadeSeconds { get; set; } = 0.04;

        /// <summary>凶暴カム時に乗るラスプ（鳴き）の帯域中心[Hz]。</summary>
        public double VtecRaspToneHz { get; set; } = 3500.0;

        /// <summary>ラスプの帯域幅（Q）。</summary>
        public double VtecRaspQ { get; set; } = 1.5;

        /// <summary>ラスプ（鳴き）の音量（0=無効）。帯域ノイズによる「サー」という空気感。出しすぎるとヒスっぽい。</summary>
        public double VtecRaspLevel { get; set; } = 0.0;

        /// <summary>
        /// 凶暴カム時にサチュレーション・ドライブへ加える量（要 SaturationEnabled）。
        /// ノイズでなく倍音で「鳴き」の攻撃性を出す。砂嵐にならない本命のVTECラスプ。
        /// </summary>
        public double VtecDriveBoost { get; set; } = 0.0;

        /// <summary>凶暴カム時にブライトネス上限カットオフへ加える増分[Hz]（明るく硬く）。</summary>
        public double VtecBrightnessBoostHz { get; set; } = 3000.0;

        /// <summary>凶暴カム時の出力ゲイン増分（0.2＝最大2割増し）。</summary>
        public double VtecGainBoost { get; set; } = 0.2;

        // --- レブリミッター（燃料カット：当たると失火＋バン）---

        /// <summary>レブリミッター（燃料カット）を有効にするか。</summary>
        public bool RevLimitEnabled { get; set; } = false;

        /// <summary>燃料カットが始まる回転数。</summary>
        public double RevLimitRpm { get; set; } = 7000.0;

        /// <summary>カット/復帰を繰り返す周期[Hz]（リミッターの「バウンッ」の速さ）。</summary>
        public double RevLimitCutRateHz { get; set; } = 18.0;

        /// <summary>1周期中で燃料カット（失火）している割合（0..1）。</summary>
        public double RevLimitCutDuty { get; set; } = 0.5;

        /// <summary>カット中に回転（点火周波数）が落ちる割合（0.1＝1割下がる）。ピッチが上下に暴れる。</summary>
        public double RevLimitRpmDrop { get; set; } = 0.1;

        /// <summary>カット中の燃焼の強さ（0=完全失火で無音、1=変化なし）。0.5前後で「失火しつつ無音にはならない」。</summary>
        public double RevLimitCutAmp { get; set; } = 0.55;

        /// <summary>カットの瞬間に出る排気バン（生ガスの爆ぜ）の音量（0=無効）。</summary>
        public double RevLimitBangLevel { get; set; } = 0.0;
    }
}
