using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AudioQuickWidget
{
    public partial class TranscribeWindow : Window
    {
        public ObservableCollection<TranscriptionItem> Items { get; } = new();
        public event Action<bool>? TranscribeLoopbackChanged;
        public event Action? ToggleOverlayRequested;
        public event Action<int>? TranslationModeChanged;

        public TranscribeWindow()
        {
            InitializeComponent();
            LogItemsControl.ItemsSource = Items;
            TranslateModeCombo.SelectedIndex = 0; // 自動翻訳がデフォルト
        }

        public void SetTranslationMode(int mode)
        {
            if (mode >= 0 && mode < TranslateModeCombo.Items.Count)
            {
                TranslateModeCombo.SelectedIndex = mode;
            }
        }

        public void SetLoopbackChecked(bool isChecked)
        {
            LoopbackCheck.IsChecked = isChecked;
        }

        private void LoopbackCheck_Changed(object sender, RoutedEventArgs e)
        {
            TranscribeLoopbackChanged?.Invoke(LoopbackCheck.IsChecked == true);
        }

        private void TranslateModeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            TranslationModeChanged?.Invoke(TranslateModeCombo.SelectedIndex);
        }

        private void ToggleOverlay_Click(object sender, RoutedEventArgs e)
        {
            ToggleOverlayRequested?.Invoke();
        }

        public void AddLine(string speaker, string text, string translatedText, bool isSelf)
        {
            Dispatcher.Invoke(() =>
            {
                // 話者ごとの自動カラーマッピング
                Brush speakerColor;
                Brush bgColor;

                if (isSelf)
                {
                    speakerColor = new SolidColorBrush(Color.FromRgb(56, 189, 248)); // 水色（自分）
                    bgColor = new SolidColorBrush(Color.FromArgb(28, 56, 189, 248));
                }
                else if (speaker.Contains("相手 B"))
                {
                    speakerColor = new SolidColorBrush(Color.FromRgb(245, 158, 11)); // オレンジ（相手 B）
                    bgColor = new SolidColorBrush(Color.FromArgb(28, 245, 158, 11));
                }
                else if (speaker.Contains("相手 C"))
                {
                    speakerColor = new SolidColorBrush(Color.FromRgb(168, 85, 247)); // パープル（相手 C）
                    bgColor = new SolidColorBrush(Color.FromArgb(28, 168, 85, 247));
                }
                else
                {
                    speakerColor = new SolidColorBrush(Color.FromRgb(74, 222, 128)); // エメラルドグリーン（PC音声 / 相手 A）
                    bgColor = new SolidColorBrush(Color.FromArgb(28, 74, 222, 128));
                }

                var item = new TranscriptionItem
                {
                    TimeStr = DateTime.Now.ToString("HH:mm:ss"),
                    Speaker = speaker,
                    Text = text,
                    TranslatedText = translatedText,
                    SpeakerColor = speakerColor,
                    BackgroundColor = bgColor
                };

                Items.Add(item);
                StatusInfoText.Text = $"発話ログ: {Items.Count} 件";
                LogItemsControl.ScrollIntoView(item);
            });
        }

        // 後方互換性オーバーロード
        public void AddLine(string speaker, string text, bool isSelf)
        {
            AddLine(speaker, text, "", isSelf);
        }

        public string GetFullText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# AudioDock 文字起こし＆翻訳メモ ({DateTime.Now:yyyy-MM-dd HH:mm})");
            sb.AppendLine("---");
            foreach (var item in Items)
            {
                if (!string.IsNullOrWhiteSpace(item.TranslatedText))
                {
                    sb.AppendLine($"[{item.TimeStr}] {item.Speaker}: {item.TranslatedText} (原文: {item.Text})");
                }
                else
                {
                    sb.AppendLine($"[{item.TimeStr}] {item.Speaker}: {item.Text}");
                }
            }
            return sb.ToString();
        }

        private void CopyAll_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string text = GetFullText();
                Clipboard.SetText(text);
                StatusInfoText.Text = "クリップボードにコピーしました！";
            }
            catch { }
        }

        public string? AutoSaveMemo()
        {
            try
            {
                if (Items.Count == 0) return null;

                string text = GetFullText();
                string docPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string folder = Path.Combine(docPath, "AudioDock_Recordings");
                if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                string filePath = Path.Combine(folder, $"Memo_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
                File.WriteAllText(filePath, text, Encoding.UTF8);

                StatusInfoText.Text = $"自動保存完了: {Path.GetFileName(filePath)}";
                return filePath;
            }
            catch (Exception ex)
            {
                StatusInfoText.Text = $"保存失敗: {ex.Message}";
                return null;
            }
        }

        private void SaveMemo_Click(object sender, RoutedEventArgs e)
        {
            AutoSaveMemo();
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            Items.Clear();
            StatusInfoText.Text = "ログをクリアしました";
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }
    }
}
