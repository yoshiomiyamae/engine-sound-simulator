# Engine Sound Simulator

パラメータからエンジン音をリアルタイム生成する**プロシージャル音響合成**エンジン。
録音の貼り合わせではなく、点火・共鳴・過給・歪みといった物理モデルから音を組み立てる。
回転数（rpm）と負荷（load）を与えるだけで音が出て、モデルは軽量なのでモバイルゲームにも組み込める。

- **GUIシミュレーター**（Unityエディタ拡張）でパラメータを編集しながら即試聴
- **オートマ運転モード** — アクセル/ブレーキだけで、車両物理がギアと回転数を駆動
- **Unity非依存の純粋C#コア** — `dotnet test` で高速にTDD、ゲーム側でも同じコードで再生

> 設計の詳細・経緯は [PLAN.md](PLAN.md) を参照。

---

## アーキテクチャ

3層に分離し、音響コアは `UnityEngine` に一切依存しない（asmdef の `noEngineReferences` でビルドレベルに強制）。
Editor と Runtime は同じ Core を共有する。

```mermaid
graph TB
    Editor["<b>EngineSim.Editor</b><br/>シミュレーターGUI (EditorWindow)"]
    Runtime["<b>EngineSim.Runtime</b><br/>EngineSoundSource (OnAudioFilterRead 再生)<br/>EngineModelAsset / TransmissionAsset"]
    Core["<b>EngineSim.Core</b> （純粋C#・Unity非依存）<br/>EngineSynth : rpm, load → 音声バッファ<br/>EngineDynamics : throttle, brake → rpm<br/>Dsp : Biquad, ExhaustWaveguide, Rng …<br/><i>dotnet test でヘッドレスにTDD / ゲーム側も同じコードを共有</i>"]
    Editor --> Core
    Runtime --> Core
```

### ドメイン分離：エンジン / 駆動系

| | **エンジン**（`EngineModelAsset`） | **駆動系**（`TransmissionAsset`） |
|---|---|---|
| 内容 | 音響パラメータ全部 ＋ エンジン物理（アイドル/レッドライン/トルク/ピークトルク/エンジンブレーキ/VTEC/レブリミッター） | ギア比・ファイナル・効率・変速点・車重・空力・転がり抵抗・タイヤ半径・ブレーキ力・フライホイール慣性 |

`EngineSoundSource` が両者を `EngineDynamics` に組み立てる。同じエンジンに別の駆動系を組む、といった組み合わせができる。

---

## 機能

### 音響合成パイプライン（`EngineSynth`）

```mermaid
graph LR
    A["点火パルス列<br/>+ ゆらぎ"] --> B["共鳴バンク<br/>(フォルマント)"]
    B --> C["排気管共鳴<br/>+ マフラー"]
    C --> D["ブライトネス"]
    D --> E["サチュレーション<br/>(倍音生成)"]
    E --> F["出力ゲイン<br/>× rpm-音量カーブ"]
    F --> G["+ ターボ / ブローオフ<br/>+ オーバーラン / レブバン"]
    G --> H["DCブロッカー<br/>→ 出力"]
```

- **点火パルス列** — クランク角ベース。気筒数・2/4ストローク・点火パターン（等間隔／不等間隔でV8やVツインの質感）
- **燃焼ごとのゆらぎ** — タイミング・振幅の微小ランダム（再現可能なxorshift乱数）で機械的すぎない生々しさ
- **点火周期ベースのパルス減衰** — 高回転でパルスが溶けて音量が痩せるのを防ぐ
- **共鳴バンク** — 排気/車体のフォルマント（バイカッド）／**負荷連動ブライトネス**（明るさ）
- **排気管の定在波共鳴** — チューンドパイプ（フィードバック・コム）で「鳴き」／**マフラー**（拡張室ローパス＋ヘルムホルツ・ノッチ）
- **サチュレーション** — tanh波形整形で倍音を生成（実車の厚み・ザラつき）
- **ターボ** — ブースト・スプール（ターボラグ）／回転数追従ホイッスル／吸気roar／ウェイストゲート・フラッター／**ブローオフバルブ**「コー」。レブリミッターの燃料カットでタービン駆動も連動して揺れる
- **VTEC** — しきい値でカム切替（ヒステリシス＋クロスフェード）。倍音ドライブ・明るさ・ゲイン・トルクが豹変
- **オーバーラン**（アフターファイア）— 減速時に共鳴フィルタで胴のある「パパンッ」
- **レブリミッター** — 燃料カットで失火＋ピッチ低下＋排気バン、回転を頭打ちに
- **rpm-音量カーブ** / **DCブロッカー**（直流除去）

### 車両ダイナミクス（`EngineDynamics`）
- アクセル/ブレーキ → トルク・慣性・抵抗・ギア比 → 車速 → 回転数
- **オートマ変速** — 全開はレッドライン手前まで引っ張り、惰行はエンジンブレーキでこまめにシフトダウン
- **フライホイール慣性** — 吹け上がりの鋭さ（ギア比²で効く）
- **レブリミッター** — 燃料カットで回転を物理的に頭打ち

### プリセット
| 車 | エンジン | 特徴 |
|---|---|---|
| **Lamborghini Aventador** | 6.5L NA V12 | 高い点火周波数の咆哮、8500rpm、7速ISR |
| **Honda Civic Type R EK9** | B16B 1.6L VTEC | 5800rpmでVTEC切替、軽量1040kg、5速 |

プリセットの `.asset` は `Assets/` に同梱。試聴用WAVは下記レンダラーで `out/` に生成（WAVはコミットしない）。

---

## セットアップ

### 必要環境
- **Unity 6000.5.0f1**（GUI／ゲーム再生）
- **.NET 10 SDK**（コアのテスト／オフラインWAVレンダラー）

### Unityで開く
1. Unity Hub → Add → このリポジトリのフォルダを選択 → 6000.5.0f1 で開く
2. メニュー **Window → EngineSim → Simulator**
3. **Model Asset** に `EngineModelAsset`（例 `EK9Engine`）、オートマONなら **Transmission Asset** に `TransmissionAsset`（例 `EK9Transmission`）を割り当て
4. ▶ 再生 →「シーンに音源を生成して再生」→ **アクセル／ブレーキ**スライダーで運転

新しいモデルは Project ビュー右クリック → Create → EngineSim → Engine Model / Transmission で作成。

### ゲームに組み込む
任意の GameObject に `EngineSoundSource` を付け、`EngineModelAsset` を割り当て、毎フレーム `rpm`/`load`（または `autoTransmission` + `throttle`/`brake`）を与えるだけ。

---

## 開発（コアのテスト・試聴）

音響コアは Unity を起動せず `dotnet` で高速に回せる。

```bash
# テスト（NUnit）
dotnet test dev/EngineSynth.Tests

# 試聴WAVを書き出す（Unity不要）
dotnet run --project dev/EngineSynth.Render -- out/engine.wav 4          # 直4・回転スイープ
dotnet run --project dev/EngineSynth.Render -- out/drive.wav 4 auto      # オートマ試走
dotnet run --project dev/EngineSynth.Render -- ek9                       # EK9プリセット → out/ek9.wav
dotnet run --project dev/EngineSynth.Render -- aventador                 # Aventadorプリセット → out/aventador.wav
```

開発方針：**TDDを守る**（テストファースト）。音響コアは `UnityEngine` 非依存を維持する。

---

## プロジェクト構成

```
Assets/EngineSynth/
  Core/          純粋C#のDSPコア（EngineSynth, EngineDynamics, EngineMath, Dsp/…）
  Runtime/       Unity再生層（EngineSoundSource, EngineModelAsset, TransmissionAsset）
  Editor/        シミュレーターGUI（EngineSimulatorWindow）
Assets/*.asset   プリセット（Aventador / EK9 など）
dev/
  EngineSynth.Tests/   NUnitテスト（dotnet test）
  EngineSynth.Render/  オフラインWAVレンダラー（dotnet run）
out/             試聴用に書き出したWAV
PLAN.md          設計ドキュメント
```
