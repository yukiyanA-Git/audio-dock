# AudioDock (オーディオドック)

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(64--bit)-blue.svg)](https://microsoft.com)
[![Framework](https://img.shields.io/badge/.NET-6.0%20Windows%20(LTS移行検討済)-512BD4.svg)](https://dotnet.microsoft.com)
[![AI Engine](https://img.shields.io/badge/AI-faster--whisper%20(CUDA%20%2F%20CPU)-green.svg)](https://github.com/SYSTRAN/faster-whisper)

Windows向けの超軽量・常駐型オーディオ管理ドック ＆ リアルタイムAI文字起こし・動画字幕翻訳HUDです。  
ゲーム中、Discord通話中、動画・DVD鑑賞時でも、画面端やサブモニターから直感的に操作できます。

---

## 🌟 主な機能・用途

### 1. オーディオ＆マイク コントロールウィジェット
- **フローティング丸ボタン ⇔ フルパネルの自在切替**: 直径約60pxの丸ボタンに折りたたんで画面隅へ常駐可能。
- **ワンクリック・マイクミュート**: 画面端のボタンをクリックするだけでマイクのON/MUTEを即座に切替。
- **アプリ・ゲーム別音量ミキサー**: Discord（通話/通知音）、ブラウザ、ゲーム等の音量を個別にスライダー調整。
- **入出力デバイス切替 & ホットプラグ**: マイクやヘッドホンの抜き差しを自動検出し、即座にUIへ反映。

### 2. デュアル録音 ＆ リアルタイムAI文字起こし
- **マイク音声 ＋ PC内部音声（WASAPI Loopback）の同時キャプチャ**: 自分の声だけでなく、通話相手の声や動画音声も高音質に録音・文字起こし。
- **ローカルAI認識（faster-whisper）**: 外部サーバーへの音声送信なし。PC内のGPU（RTX 4070等）またはCPUで完全ローカル高速処理。
- **話者識別 ＆ 自動メモ保存**: 発話ごとに自動ログ化し、終了時にワンクリックまたは自動でテキスト保存。
- **トークン自己回帰ループ防止**: 繰り返しペナルティと多段正規表現フィルターによる安定した日本語テキスト生成。

### 3. 動画・DVDリアルタイム翻訳 ＆ 字幕オーバーレイ (HUD)
- **字幕なし動画の自動翻訳**: YouTube、Netflix、海外ドラマ・洋画DVD、VLCプレイヤー等の英語音声をリアルタイムに日本語化。
- **双方向翻訳（英 $\leftrightarrow$ 日）**: PC音は「英 $\rightarrow$ 日」、マイク発話は「日 $\rightarrow$ 英」に自動仕分け。
- **自由性のある5つの字幕デザインテーマ**:
  - 🎬 **シネマダーク**: 半透明ブラック（88%）＋ クッキリ白文字（夜間や映画向け）
  - 🍿 **洋画イエロー**: 映画字幕定番の黒縁取り付きイエローテキスト
  - ❄️ **モダンライト**: 半透明フロストホワイト ＋ 濃紺文字（明るい映像向け）
  - ⚡ **サイバーネオン**: 漆黒背景 ＋ シアン発光テキスト（ゲーム配信・SF向け）
  - 👻 **ミニマル透過**: 背景完全透明（枠なし）＋ 輪郭付き文字（映像を一切遮らない）
- **文字サイズ4段階切替**（小 16pt / 中 22pt / 大 28pt / 特大 36pt）＆ 自由リサイズ。
- **表示モード切替**: 「翻訳のみ」または「原文 ＋ 翻訳（2段対訳）」。
- **クリックスルー（マウス透過）対応**: 字幕の上から背後の動画（再生/停止やシークバー）を直接クリック可能。

---

## 💻 動作環境 ＆ 前提条件

### 必須環境
- **OS**: Windows 10 / Windows 11 (64-bit)
- **.NET ランタイム**: .NET 6.0 Desktop Runtime または .NET 8.0 Desktop Runtime (Self-Contained ビルド時は同梱)

### AI文字起こし・翻訳エンジンの前提条件
AI文字起こしおよび翻訳機能は、バックエンドの Python スクリプト (`whisper_engine.py`) と連携して動作します。

- **Python**: Python 3.10 または 3.11 (推奨: 64-bit)
- **必須 Python パッケージ**:
  ```bash
  pip install faster-whisper
  ```
- **GPU実行環境（強く推奨）**:
  - NVIDIA GeForce RTX シリーズ（例: RTX 4070 / RTX 3060 等）
  - CUDA 12 用ライブラリ:
    ```bash
    pip install nvidia-cublas-cu12 nvidia-cudnn-cu12
    ```
  - GPU利用時は `large-v3-turbo` モデルが自動選択され、レイテンシ約0.2〜0.3秒で推論します。
  - ※GPU非搭載環境やVRAM不足時は、自動的にCPUモード（`small` / `base` int8）へ安全にフォールバックします。
- **外部翻訳API（任意・オプション）**:
  - デフォルトではGoogle翻訳の高速フリーエンドポイント（約50ms〜100ms）を利用して外部キー不要で即座に動作します。
  - DeepL API を利用したい場合は、環境変数 `DEEPL_API_KEY` にキーを設定することで自動的にDeepL翻訳が優先適用されます。

---

## 🛠️ ビルド方法

### 開発ビルド (Debug / Release)
```powershell
# ソースコードのビルド
dotnet build -c Release
```

### 配布用パッケージの発行 (Self-Contained / 単一フォルダ)
依存ランタイムを含めた単一フォルダへのパブリッシュコマンドです：
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o dist
```
発行後、バックエンドの `whisper_engine.py` を `dist/` フォルダへ配置してください：
```powershell
Copy-Item "whisper_engine.py" -Destination "dist\whisper_engine.py" -Force
```
配布物は `dist/` フォルダ一式（またはZIP圧縮したもの）で配布可能です。

---

## 📂 プロジェクト構成

```
AudioQuickWidget/
├── AudioQuickWidget.csproj        # プロジェクト定義 (WPF, .NET 6/8, NAudio)
├── App.xaml / App.xaml.cs          # アプリケーションエントリ・クラッシュハンドラ
├── MainWindow.xaml / .cs           # メインUI (音量ミキサー、丸ボタン切替、録音制御)
├── TranscribeWindow.xaml / .cs     # 文字起こし＆翻訳メモ画面 (ログ仮想化表示)
├── SubtitleOverlayWindow.xaml / .cs# 動画用字幕オーバーレイ (HUD、5テーマ、マウス透過)
├── AudioRecorder.cs               # WASAPI マイク＆ループバック録音・VADチャンク分割
├── AudioManager.cs                # Windows CoreAudio (WASAPI) デバイス＆セッション管理
├── SpeakerDiarizer.cs             # ピッチ/音響特徴による話者分離
├── WhisperBridge.cs               # C# ⇔ Python IPC 通信ブリッジ (標準入出力 JSON)
├── whisper_engine.py              # faster-whisper 音声認識 ＆ リアルタイム翻訳エンジン
└── dist/                          # ビルド成果物・配布パッケージ
```

---

## 🔮 将来の .NET 移行検討 (.NET 6 → .NET 8 LTS)

現在のプロジェクトターゲットは `.NET 6 (net6.0-windows)` となっていますが、.NET 6 はサポート終了（EOL）を迎えています。

- **移行可能性の検証結果**:
  - 利用ライブラリ（`NAudio 2.2.1`）およびWPFコードベース全体において、`.NET 8 (net8.0-windows)` との非互換性・破壊的変更はありません。
  - `.NET 8 SDK (8.0.425)` 環境下にて `TargetFramework` を `net8.0-windows` に更新した状態でのクリーンビルドおよび単一ファイルパブリッシュ（Self-Contained）の正常完了を確認済みです。
- **推奨移行スケジュール**:
  - 次期バージョン（v1.1.0以降）にて `TargetFramework` を公式長期サポート版である `.NET 8 LTS` へ切り替えることを推奨します。
