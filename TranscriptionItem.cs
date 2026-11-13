using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AudioQuickWidget
{
    public class TranscriptionItem
    {
        public string TimeStr { get; set; } = string.Empty;
        public string Speaker { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string TranslatedText { get; set; } = string.Empty;
        public string SourceLang { get; set; } = string.Empty;
        public bool HasTranslation => !string.IsNullOrWhiteSpace(TranslatedText);
        public Visibility TranslationVisibility => HasTranslation ? Visibility.Visible : Visibility.Collapsed;
        public Brush SpeakerColor { get; set; } = Brushes.White;
        public Brush BackgroundColor { get; set; } = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
    }
}
