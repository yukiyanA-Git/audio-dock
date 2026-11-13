import sys
import os
import glob
import json
import time
import urllib.parse
import urllib.request
import re

# HuggingFace & Tokenizer warnings suppression
os.environ["HF_HUB_DISABLE_SYMLINKS_WARNING"] = "1"
os.environ["TOKENIZERS_PARALLELISM"] = "false"

import warnings
warnings.filterwarnings("ignore")

# 標準入出力のUTF-8化
sys.stdin.reconfigure(encoding='utf-8')
sys.stdout.reconfigure(encoding='utf-8')
sys.stderr.reconfigure(encoding='utf-8')

# Windows で pip インストールされた nvidia-*-cu12 パッケージの DLL (cublas, cudnn等) を自動登録
try:
    site_dirs = [p for p in sys.path if "site-packages" in p]
    for site in site_dirs:
        bin_dirs = glob.glob(os.path.join(site, "nvidia", "*", "bin"))
        for d in bin_dirs:
            if hasattr(os, "add_dll_directory"):
                os.add_dll_directory(d)
            os.environ["PATH"] = d + os.pathsep + os.environ.get("PATH", "")
except Exception as ex:
    pass

from faster_whisper import WhisperModel

# 高速・自然な翻訳関数 (Google Translate free endpoint + DeepL API 対応)
def translate_text(text: str, sl: str = "auto", tl: str = "ja") -> str:
    if not text or not text.strip():
        return ""
    
    # 1. DeepL API Key が環境変数に設定されている場合は DeepL を利用
    deepl_key = os.environ.get("DEEPL_API_KEY", "").strip()
    if deepl_key:
        try:
            target_lang = tl.upper()
            if target_lang == "EN":
                target_lang = "EN-US"
            url = "https://api-free.deepl.com/v2/translate"
            data = urllib.parse.urlencode({
                "auth_key": deepl_key,
                "text": text,
                "target_lang": target_lang
            }).encode("utf-8")
            req = urllib.request.Request(url, data=data, method="POST")
            with urllib.request.urlopen(req, timeout=2.5) as resp:
                res_data = json.loads(resp.read().decode("utf-8"))
                if res_data and "translations" in res_data:
                    return res_data["translations"][0]["text"].strip()
        except Exception:
            pass

    # 2. 超高速・無料の Google Translate エンドポイント
    try:
        url = f"https://translate.googleapis.com/translate_a/single?client=gtx&sl={sl}&tl={tl}&dt=t&q={urllib.parse.quote(text)}"
        req = urllib.request.Request(url, headers={'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'})
        with urllib.request.urlopen(req, timeout=2.5) as resp:
            data = json.loads(resp.read().decode('utf-8'))
            if data and data[0]:
                translated = "".join(part[0] for part in data[0] if part and part[0])
                return translated.strip()
    except Exception:
        pass

    return ""

# モデル初期化 (RTX 4070 GPU優先 / 他PC環境・CPUへも柔軟に自動フォールバック)
model = None
model_name = "unknown"

try:
    print(json.dumps({"type": "status", "message": "AIモデル読込中 (GPU: RTX 4070 / large-v3-turbo)..."}), flush=True)
    model = WhisperModel("large-v3-turbo", device="cuda", compute_type="float16")
    model_name = "GPU: RTX 4070 / large-v3-turbo"
    print(json.dumps({"type": "ready", "message": f"● AI音声認識・リアルタイム翻訳エンジン準備完了 ({model_name})"}), flush=True)
except Exception as e:
    try:
        print(json.dumps({"type": "status", "message": f"GPU初期化(small)... ({str(e)})"}), flush=True)
        model = WhisperModel("small", device="cuda", compute_type="float16")
        model_name = "GPU: RTX 4070 / small"
        print(json.dumps({"type": "ready", "message": f"● AI音声認識・リアルタイム翻訳エンジン準備完了 ({model_name})"}), flush=True)
    except Exception as ex2:
        try:
            print(json.dumps({"type": "status", "message": "CPUモードで起動中 (small)..."}), flush=True)
            model = WhisperModel("small", device="cpu", compute_type="int8")
            model_name = "CPU / small"
            print(json.dumps({"type": "ready", "message": f"● AI音声認識・リアルタイム翻訳エンジン準備完了 ({model_name})"}), flush=True)
        except Exception as ex3:
            try:
                print(json.dumps({"type": "status", "message": "CPUモードで起動中 (base)..."}), flush=True)
                model = WhisperModel("base", device="cpu", compute_type="int8")
                model_name = "CPU / base"
                print(json.dumps({"type": "ready", "message": f"● AI音声認識・リアルタイム翻訳エンジン準備完了 ({model_name})"}), flush=True)
            except Exception as ex4:
                try:
                    model = WhisperModel("tiny", device="cpu", compute_type="int8")
                    model_name = "CPU / tiny"
                    print(json.dumps({"type": "ready", "message": f"● AI音声認識・リアルタイム翻訳エンジン準備完了 ({model_name})"}), flush=True)
                except Exception as ex5:
                    print(json.dumps({"type": "error", "message": str(ex5)}), flush=True)
                    sys.exit(1)

# 無音・ノイズ時にWhisperが自動生成しやすいハルシネーションフレーズの除外リスト
FILTER_PHRASES = {
    "ご視聴ありがとうございました",
    "ご視聴ありがとうございました。",
    "視聴ありがとうございました",
    "視聴ありがとうございました。",
    "チャンネル登録お願いします",
    "チャンネル登録よろしくお願いします",
    "チャンネル登録をお願いします",
    "字幕なし",
    "字幕：",
    "お疲れ様でした",
    "お疲れ様でした。"
}

def deduplicate_text(text: str) -> str:
    if not text:
        return ""
    # 4文字以上の同一フレーズの連続重複（2回以上出現）を1回に縮約 (例: 'さすぎとさすぎと...' -> 'さすぎと')
    for _ in range(3):
        text = re.sub(r'(.{4,30}?)\1+', r'\1', text)
    # 2〜3文字の同一フレーズの連続重複（3回以上出現）を最大2回に縮約 (例: はいはいはいはい -> はいはい)
    for _ in range(2):
        text = re.sub(r'(.{2,3}?)\1{2,}', r'\1\1', text)
    # 1文字の異常な連続（4回以上）を最大2回に制限 (例: あああああ -> ああ)
    text = re.sub(r'(.)\1{3,}', r'\1\1', text)
    return text.strip()

# メインループ: C# (AudioDock) から JSON 形式で音声ファイルパスや指示を受け取る
while True:
    line = sys.stdin.readline()
    if not line:
        break
    
    line = line.strip()
    if not line:
        continue
    
    try:
        data = json.loads(line)
        cmd = data.get("cmd")
        
        if cmd == "transcribe":
            audio_path = data.get("path")
            speaker = data.get("speaker", "話者")
            is_self = data.get("is_self", False)
            translate_mode = data.get("translate_mode", "auto")

            if audio_path and os.path.exists(audio_path):
                try:
                    file_size = os.path.getsize(audio_path)
                    if file_size < 4000:
                        # 短すぎる音声データはスキップ
                        print(json.dumps({"type": "empty"}), flush=True)
                    else:
                        # 翻訳モードに応じた言語設定
                        lang_to_use = "ja"
                        if translate_mode == "en_to_ja":
                            lang_to_use = "en"
                        elif translate_mode == "ja_to_en":
                            lang_to_use = "ja"
                        elif translate_mode == "auto":
                            lang_to_use = "ja" if is_self else None
                        elif translate_mode == "none":
                            lang_to_use = "ja"

                        # 文字起こし実行 (リピート・無限ループ抑制を強化)
                        segments, info = model.transcribe(
                            audio_path,
                            language=lang_to_use,
                            beam_size=3,
                            temperature=0.0,
                            repetition_penalty=1.25,
                            no_repeat_ngram_size=3,
                            vad_filter=True,
                            vad_parameters=dict(min_silence_duration_ms=300),
                            condition_on_previous_text=False,
                            no_speech_threshold=0.6,
                            compression_ratio_threshold=2.2,
                            hallucination_silence_threshold=1.5
                        )

                        text_list = []
                        for s in segments:
                            if getattr(s, "no_speech_prob", 0.0) < 0.65:
                                t = s.text.strip()
                                if t and t not in FILTER_PHRASES:
                                    text_list.append(t)

                        raw_text = "".join(text_list).strip()
                        # ループ・無限リピートの安全クリーンアップ
                        text_result = deduplicate_text(raw_text)

                        if text_result and text_result not in FILTER_PHRASES:
                            detected_lang = getattr(info, "language", "ja") if info else "ja"
                            translated_text = ""

                            # リアルタイム翻訳処理
                            if translate_mode == "en_to_ja":
                                translated_text = translate_text(text_result, sl="en", tl="ja")
                            elif translate_mode == "ja_to_en":
                                translated_text = translate_text(text_result, sl="ja", tl="en")
                            elif translate_mode == "auto":
                                if is_self:
                                    # 自分の発話 (日本語) -> 英語化
                                    translated_text = translate_text(text_result, sl="ja", tl="en")
                                else:
                                    # PC動画・DVD・通話相手 (英語等) -> 日本語化
                                    if detected_lang != "ja":
                                        translated_text = translate_text(text_result, sl=detected_lang, tl="ja")

                            print(json.dumps({
                                "type": "result",
                                "speaker": speaker,
                                "text": text_result,
                                "translated": translated_text,
                                "source_lang": detected_lang,
                                "is_self": is_self
                            }), flush=True)
                        else:
                            print(json.dumps({"type": "empty"}), flush=True)
                except Exception as ex:
                    print(json.dumps({"type": "error", "message": f"transcribe error: {str(ex)}"}), flush=True)
                finally:
                    # 一時チャンクファイルの自動クリーンアップ
                    try:
                        if os.path.exists(audio_path):
                            os.remove(audio_path)
                    except Exception:
                        pass
            else:
                print(json.dumps({"type": "error", "message": "file not found"}), flush=True)

        elif cmd == "exit":
            break

    except Exception as err:
        print(json.dumps({"type": "error", "message": str(err)}), flush=True)
