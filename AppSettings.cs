using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AudioQuickWidget
{
    public class AppSettings
    {
        public double FullLeft { get; set; } = -1;
        public double FullTop { get; set; } = -1;
        public double CircleLeft { get; set; } = -1;
        public double CircleTop { get; set; } = -1;
        public bool IsCircleMode { get; set; } = false;
        public bool StartWithWindows { get; set; } = false;
        public int SaveMode { get; set; } = 0; // 0: テキストのみ(音声自動削除・推奨), 1: テキスト+軽量音声保存, 2: 音声のみ保存
        public string CustomSaveDirectory { get; set; } = string.Empty;
        public Dictionary<string, float> SavedVolumes { get; set; } = new();
        public Dictionary<string, bool> HiddenItems { get; set; } = new();

        // 字幕オーバーレイ & リアルタイム翻訳設定
        public double SubtitleLeft { get; set; } = -1;
        public double SubtitleTop { get; set; } = -1;
        public double SubtitleWidth { get; set; } = 760;
        public double SubtitleHeight { get; set; } = 125;
        public int SubtitleTheme { get; set; } = 0; // 0: シネマダーク, 1: 洋画イエロー, 2: モダンライト, 3: サイバーネオン, 4: ミニマル透過
        public double SubtitleFontSize { get; set; } = 22.0;
        public int SubtitleDisplayMode { get; set; } = 0; // 0: 翻訳のみ, 1: 原文＋翻訳(2段対訳)
        public bool SubtitleClickThrough { get; set; } = false;
        public bool IsSubtitleOverlayOpen { get; set; } = false;
        public int TranslationMode { get; set; } = 1; // 0: オフ, 1: 自動(PC音:英→日 / 自分:日→英), 2: 英→日, 3: 日→英

        private static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AudioDock",
            "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }

                // 移行フォールバック (旧 AudioQuickWidget の設定があれば引き継ぐ)
                string oldPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "AudioQuickWidget",
                    "settings.json");
                if (File.Exists(oldPath))
                {
                    string json = File.ReadAllText(oldPath);
                    return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(SettingsPath)!;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json);
            }
            catch { }
        }
    }
}
