using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace AudioQuickWidget
{
    public partial class SubtitleOverlayWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly DispatcherTimer _autoClearTimer;
        private bool _isClickThrough = false;

        // Win32 API for Click-through
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;

        public event Action? ClosedByUser;
        public event Action? SettingsChanged;

        public SubtitleOverlayWindow(AppSettings settings)
        {
            InitializeComponent();
            _settings = settings;

            // 位置とサイズの復元
            if (_settings.SubtitleLeft >= 0 && _settings.SubtitleTop >= 0)
            {
                Left = _settings.SubtitleLeft;
                Top = _settings.SubtitleTop;
            }
            else
            {
                // 画面下部中央の映画字幕ポジション
                Left = Math.Max(40, (SystemParameters.WorkArea.Width - 760) / 2);
                Top = Math.Max(40, SystemParameters.WorkArea.Bottom - 145);
            }

            if (_settings.SubtitleWidth >= 300) Width = _settings.SubtitleWidth;
            if (_settings.SubtitleHeight >= 70) Height = _settings.SubtitleHeight;

            // テーマ・フォントサイズ・表示モードの適用
            ApplyTheme(_settings.SubtitleTheme);
            ApplyFontSize(_settings.SubtitleFontSize);
            ApplyDualMode(_settings.SubtitleDisplayMode == 1);

            // 一定時間（12秒）発話が途切れたら字幕を自動フェード/クリア
            _autoClearTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(12)
            };
            _autoClearTimer.Tick += (s, e) =>
            {
                _autoClearTimer.Stop();
                TranslatedTextBlock.Opacity = 0.5;
            };

            // ツールバーのホバー表示アニメーション
            MainBorder.MouseEnter += (s, e) =>
            {
                if (!_isClickThrough)
                {
                    ToolbarGrid.Opacity = 1.0;
                }
            };
            MainBorder.MouseLeave += (s, e) =>
            {
                ToolbarGrid.Opacity = 0.25;
            };
        }

        public void UpdateSubtitle(string speaker, string originalText, string translatedText, bool isSelf)
        {
            Dispatcher.InvokeAsync(() =>
            {
                _autoClearTimer.Stop();
                TranslatedTextBlock.Opacity = 1.0;

                string mainText = !string.IsNullOrWhiteSpace(translatedText) ? translatedText : originalText;
                string subText = !string.IsNullOrWhiteSpace(translatedText) ? originalText : "";

                TranslatedTextBlock.Text = mainText;
                OriginalTextBlock.Text = subText;

                // 2段モード時は原文を表示
                if (_settings.SubtitleDisplayMode == 1 && !string.IsNullOrWhiteSpace(subText))
                {
                    OriginalTextBlock.Visibility = Visibility.Visible;
                }
                else
                {
                    OriginalTextBlock.Visibility = Visibility.Collapsed;
                }

                _autoClearTimer.Start();
            });
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_isClickThrough)
            {
                DragMove();
                _settings.SubtitleLeft = Left;
                _settings.SubtitleTop = Top;
                _settings.SubtitleWidth = Width;
                _settings.SubtitleHeight = Height;
                _settings.Save();
            }
        }

        #region テーマ切替 (5パターン)

        private void ThemeDark_Click(object sender, RoutedEventArgs e) => SetTheme(0);
        private void ThemeYellow_Click(object sender, RoutedEventArgs e) => SetTheme(1);
        private void ThemeLight_Click(object sender, RoutedEventArgs e) => SetTheme(2);
        private void ThemeNeon_Click(object sender, RoutedEventArgs e) => SetTheme(3);
        private void ThemeTransparent_Click(object sender, RoutedEventArgs e) => SetTheme(4);

        public void SetTheme(int themeIndex)
        {
            _settings.SubtitleTheme = themeIndex;
            _settings.Save();
            ApplyTheme(themeIndex);
            SettingsChanged?.Invoke();
        }

        private void ApplyTheme(int theme)
        {
            switch (theme)
            {
                case 0: // 🎬 シネマダーク (標準ダークモード)
                    MainBorder.Background = new SolidColorBrush(Color.FromArgb(224, 12, 14, 23));
                    MainBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
                    BorderShadow.Opacity = 0.7;
                    TranslatedTextBlock.Foreground = Brushes.White;
                    OriginalTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                    TextShadowEffect.Color = Colors.Black;
                    TextShadowEffect.BlurRadius = 6;
                    TextShadowEffect.ShadowDepth = 0;
                    break;

                case 1: // 🍿 洋画クラシックイエロー (映画字幕定番)
                    MainBorder.Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
                    MainBorder.BorderBrush = Brushes.Transparent;
                    BorderShadow.Opacity = 0.3;
                    TranslatedTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(255, 230, 0)); // Cinema Yellow
                    OriginalTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240));
                    TextShadowEffect.Color = Colors.Black;
                    TextShadowEffect.BlurRadius = 8;
                    TextShadowEffect.ShadowDepth = 1.5;
                    break;

                case 2: // ❄️ モダンライト (白フロストガラス風)
                    MainBorder.Background = new SolidColorBrush(Color.FromArgb(235, 248, 250, 252));
                    MainBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(180, 203, 213, 225));
                    BorderShadow.Opacity = 0.4;
                    TranslatedTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)); // 濃紺
                    OriginalTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                    TextShadowEffect.Color = Color.FromArgb(180, 255, 255, 255);
                    TextShadowEffect.BlurRadius = 4;
                    TextShadowEffect.ShadowDepth = 0;
                    break;

                case 3: // ⚡ サイバーネオン (漆黒＋シアン発光)
                    MainBorder.Background = new SolidColorBrush(Color.FromArgb(240, 5, 8, 17));
                    MainBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(140, 34, 211, 238));
                    BorderShadow.Opacity = 0.8;
                    TranslatedTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(34, 211, 238)); // Electric Cyan
                    OriginalTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128)); // Mint Green
                    TextShadowEffect.Color = Color.FromRgb(6, 182, 212);
                    TextShadowEffect.BlurRadius = 12;
                    TextShadowEffect.ShadowDepth = 0;
                    break;

                case 4: // 👻 ミニマル透明 (背景完全透明・文字のみ)
                    MainBorder.Background = Brushes.Transparent;
                    MainBorder.BorderBrush = Brushes.Transparent;
                    BorderShadow.Opacity = 0;
                    TranslatedTextBlock.Foreground = Brushes.White;
                    OriginalTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225));
                    TextShadowEffect.Color = Colors.Black;
                    TextShadowEffect.BlurRadius = 8;
                    TextShadowEffect.ShadowDepth = 1.5;
                    break;
            }
        }

        #endregion

        #region サイズ切替 (小 / 中 / 大 / 特大)

        private void CycleFontSize_Click(object sender, RoutedEventArgs e)
        {
            double nextSize;
            if (_settings.SubtitleFontSize < 18) nextSize = 22;      // 中
            else if (_settings.SubtitleFontSize < 25) nextSize = 28; // 大
            else if (_settings.SubtitleFontSize < 32) nextSize = 36; // 特大
            else nextSize = 16;                                      // 小

            _settings.SubtitleFontSize = nextSize;
            _settings.Save();
            ApplyFontSize(nextSize);
            SettingsChanged?.Invoke();
        }

        private void ApplyFontSize(double size)
        {
            TranslatedTextBlock.FontSize = size;
            TranslatedTextBlock.LineHeight = size * 1.3;

            OriginalTextBlock.FontSize = Math.Max(11, size * 0.6);

            if (size <= 16) FontSizeBtn.Content = "🔤 小";
            else if (size <= 22) FontSizeBtn.Content = "🔤 中";
            else if (size <= 28) FontSizeBtn.Content = "🔤 大";
            else FontSizeBtn.Content = "🔤 特大";
        }

        #endregion

        #region 原文/対訳モード切替

        private void ToggleDualMode_Click(object sender, RoutedEventArgs e)
        {
            bool isDual = _settings.SubtitleDisplayMode == 0; // 反転
            _settings.SubtitleDisplayMode = isDual ? 1 : 0;
            _settings.Save();
            ApplyDualMode(isDual);
            SettingsChanged?.Invoke();
        }

        private void ApplyDualMode(bool isDual)
        {
            DualModeBtn.Content = isDual ? "🔀 原文＋訳" : "🔀 翻訳のみ";
            OriginalTextBlock.Visibility = (isDual && !string.IsNullOrWhiteSpace(OriginalTextBlock.Text))
                ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        #region クリックスルー (マウス透過)

        private void ToggleClickThrough_Click(object sender, RoutedEventArgs e)
        {
            SetClickThrough(!_isClickThrough);
        }

        public void SetClickThrough(bool enable)
        {
            _isClickThrough = enable;
            _settings.SubtitleClickThrough = enable;
            _settings.Save();

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                if (enable)
                {
                    SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle | WS_EX_TRANSPARENT);
                    ClickThroughBtn.Content = "🖱️ 透過:ON";
                    ClickThroughBtn.Background = new SolidColorBrush(Color.FromArgb(160, 37, 99, 235));
                    ToolbarGrid.Opacity = 0.15;
                }
                else
                {
                    SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle & ~WS_EX_TRANSPARENT);
                    ClickThroughBtn.Content = "🖱️ 透過:OFF";
                    ClickThroughBtn.Background = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255));
                    ToolbarGrid.Opacity = 0.8;
                }
            }
        }

        #endregion

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            _settings.IsSubtitleOverlayOpen = false;
            _settings.Save();
            Hide();
            ClosedByUser?.Invoke();
        }

        protected override void OnClosed(EventArgs e)
        {
            _autoClearTimer.Stop();
            _settings.SubtitleLeft = Left;
            _settings.SubtitleTop = Top;
            _settings.SubtitleWidth = Width;
            _settings.SubtitleHeight = Height;
            _settings.Save();
            base.OnClosed(e);
        }
    }
}
