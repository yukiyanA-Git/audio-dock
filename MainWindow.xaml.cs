using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AudioQuickWidget
{
    public partial class MainWindow : Window
    {
        private readonly AudioManager _audioManager;
        private readonly AudioRecorder _recorder;
        private readonly WhisperBridge _whisper;
        private readonly DispatcherTimer _fastSyncTimer;
        private readonly DispatcherTimer _recordingTimer;
        private DateTime _recordStartTime;
        private readonly AppSettings _settings;

        public ObservableCollection<AudioItemViewModel> MasterItems { get; } = new();
        public ObservableCollection<AudioItemViewModel> AppItems { get; } = new();
        public ObservableCollection<AudioItemViewModel> AllConfigurableItems { get; } = new();

        private static readonly Brush CircleMutedBrush = CreateFrozenBrush(220, 53, 69);
        private static readonly Brush CircleActiveBrush = CreateFrozenBrush(40, 167, 69);
        private static readonly Brush CircleDisabledBrush = CreateFrozenBrush(100, 116, 139);
        private static readonly Brush MicActiveBrush = CreateFrozenBrush(74, 222, 128);
        private static readonly Brush MicIdleBrush = CreateFrozenBrush(148, 163, 184);
        private static readonly Brush RecStartBrush = CreateFrozenBrush(220, 53, 69);
        private static readonly Brush RecStopBrush = CreateFrozenBrush(40, 167, 69);
        private static readonly Brush RecActiveTextBrush = CreateFrozenBrush(248, 113, 113);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private bool _isUpdatingDeviceDropdowns = false;
        private Point _circleDragStartMouse;
        private Point _circleDragStartWin;
        private bool _isDraggingCircle = false;
        private bool _hasMovedCircle = false;
        private readonly DispatcherTimer _circleClickTimer;
        private string _currentRecordingModeLabel = "デュアル録音";

        public MainWindow()
        {
            InitializeComponent();

            _settings = AppSettings.Load();

            _recorder = new AudioRecorder();
            _recorder.AudioChunkReady += (chunkFile, speaker, isSelf) =>
            {
                string transMode = _settings.TranslationMode switch
                {
                    1 => "auto",
                    2 => "en_to_ja",
                    3 => "ja_to_en",
                    _ => "none"
                };
                _whisper?.RequestTranscription(chunkFile, speaker, isSelf, transMode);
            };

            DateTime lastMicLevelUpdate = DateTime.MinValue;
            _recorder.MicLevelChanged += (peak) =>
            {
                if ((DateTime.Now - lastMicLevelUpdate).TotalMilliseconds > 150)
                {
                    lastMicLevelUpdate = DateTime.Now;
                    Dispatcher.InvokeAsync(() =>
                    {
                        if (_transcribeWindow != null && _transcribeWindow.IsVisible)
                        {
                            if (peak >= 0.003f)
                            {
                                int pct = Math.Min(100, (int)(peak * 400));
                                _transcribeWindow.StatusInfoText.Text = $"🎤 音声入力中 ({pct}%)";
                                _transcribeWindow.StatusInfoText.Foreground = MicActiveBrush;
                            }
                            else
                            {
                                _transcribeWindow.StatusInfoText.Text = "待機中 (発話待ち)";
                                _transcribeWindow.StatusInfoText.Foreground = MicIdleBrush;
                            }
                        }
                    });
                }
            };

            _whisper = new WhisperBridge();
            _whisper.TranscriptionReceived += (speaker, text, translated, isSelf) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    _transcribeWindow?.AddLine(speaker, text, translated, isSelf);
                    _subtitleOverlayWindow?.UpdateSubtitle(speaker, text, translated, isSelf);
                });
            };
            _whisper.StatusChanged += (msg) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (_transcribeWindow != null)
                    {
                        _transcribeWindow.StatusInfoText.Text = msg;
                    }
                });
            };
            _whisper.Start();

            _recordingTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _recordingTimer.Tick += RecordingTimer_Tick;

            _audioManager = new AudioManager();
            _audioManager.Initialize();
            // イベント駆動による即時同期
            _audioManager.StateChanged += () => Dispatcher.InvokeAsync(SyncState);
            // デバイスの抜き差し（新マイク・新ヘッドホン接続）の即時自動反映
            _audioManager.DevicesChanged += () => Dispatcher.InvokeAsync(RefreshAll);

            MasterItemsList.ItemsSource = MasterItems;
            AppItemsList.ItemsSource = AppItems;
            SettingsItemsList.ItemsSource = AllConfigurableItems;

            // 位置の復元
            if (_settings.IsCircleMode)
            {
                FullPanelContainer.Visibility = Visibility.Collapsed;
                CircleModeContainer.Visibility = Visibility.Visible;
                if (_settings.CircleLeft >= 0 && _settings.CircleTop >= 0)
                {
                    Left = _settings.CircleLeft;
                    Top = _settings.CircleTop;
                }
                else
                {
                    Left = SystemParameters.WorkArea.Right - 80;
                    Top = 100;
                }
            }
            else
            {
                if (_settings.FullLeft >= 0 && _settings.FullTop >= 0)
                {
                    Left = _settings.FullLeft;
                    Top = _settings.FullTop;
                }
                else
                {
                    Left = SystemParameters.WorkArea.Right - 380;
                    Top = 60;
                }
            }

            StartupCheckBox.IsChecked = _settings.StartWithWindows;
            if (SaveModeCombo != null)
            {
                SaveModeCombo.SelectedIndex = Math.Clamp(_settings.SaveMode, 0, 2);
            }

            _circleClickTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(220)
            };
            _circleClickTimer.Tick += (s, e) =>
            {
                _circleClickTimer.Stop();
                var inItem = MasterItems.FirstOrDefault(i => i.Id == "master_capture");
                if (inItem != null && !inItem.IsEnabled)
                {
                    // マイク未検出時はクリックでそのままパネルを開く
                    ExpandPanel_Click(this, new RoutedEventArgs());
                }
                else
                {
                    ToggleMasterMic();
                }
            };

            RefreshAll();

            // 1500ms間隔のフォールバック自動同期（基本はイベント駆動で即時反映しメモリ・CPU負荷を低減）
            _fastSyncTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1500)
            };
            _fastSyncTimer.Tick += (s, e) => SyncState();
            _fastSyncTimer.Start();
        }

        private void RefreshAll()
        {
            LoadDevices();
            LoadAudioControls();
        }

        private void LoadDevices()
        {
            _isUpdatingDeviceDropdowns = true;

            var playbackDevs = _audioManager.GetPlaybackDevices();
            PlaybackDeviceCombo.ItemsSource = playbackDevs;
            PlaybackDeviceCombo.SelectedItem = playbackDevs.FirstOrDefault(d => d.IsDefault);

            var captureDevs = _audioManager.GetCaptureDevices();
            CaptureDeviceCombo.ItemsSource = captureDevs;
            CaptureDeviceCombo.SelectedItem = captureDevs.FirstOrDefault(d => d.IsDefault);

            bool hasCapture = captureDevs.Count > 0;
            CaptureDeviceCombo.IsEnabled = hasCapture;
            NoCaptureDeviceText.Visibility = hasCapture ? Visibility.Collapsed : Visibility.Visible;

            if (!_recorder.IsRecording)
            {
                RecordStatusText.Text = hasCapture ? "待機中 (マイク & PC音声)" : "待機中 (PC音声のみ / マイク未検出)";
                RecordStatusText.Foreground = MicIdleBrush;
            }

            _isUpdatingDeviceDropdowns = false;
        }

        private void LoadAudioControls()
        {
            MasterItems.Clear();
            AppItems.Clear();
            AllConfigurableItems.Clear();

            // 1. スピーカー（マスター出力）
            var (outVol, outMute) = _audioManager.GetMasterPlayback();
            var outItem = new AudioItemViewModel
            {
                Id = "master_playback",
                SettingsKey = "master_playback",
                Name = "スピーカー / 出力",
                SubText = "Windows Master Playback",
                Icon = "🔊",
                Volume = outVol,
                IsMuted = outMute,
                Type = AudioItemType.MasterOutput,
                IsVisible = !_settings.HiddenItems.GetValueOrDefault("master_playback", false),
                OnVolumeChangedByUser = (item, vol) =>
                {
                    _audioManager.SetMasterPlaybackVolume(vol);
                    _settings.SavedVolumes[item.SettingsKey] = vol;
                    _settings.Save();
                },
                OnMuteToggledByUser = (item, mute) => _audioManager.SetMasterPlaybackMute(mute)
            };
            MasterItems.Add(outItem);
            AllConfigurableItems.Add(outItem);

            // 2. マイク（マスター入力）
            bool hasCaptureDevice = _audioManager.DefaultCaptureDevice != null;
            var (inVol, inMute) = _audioManager.GetMasterCapture();
            var inItem = new AudioItemViewModel
            {
                Id = "master_capture",
                SettingsKey = "master_capture",
                Name = "マイク / 入力",
                SubText = hasCaptureDevice ? "Windows Microphone" : "入力デバイス未検出（スライダー無効）",
                Icon = "🎤",
                Volume = inVol,
                IsMuted = inMute,
                IsEnabled = hasCaptureDevice,
                Type = AudioItemType.MasterInput,
                IsVisible = !_settings.HiddenItems.GetValueOrDefault("master_capture", false),
                OnVolumeChangedByUser = (item, vol) =>
                {
                    _audioManager.SetMasterCaptureVolume(vol);
                    _settings.SavedVolumes[item.SettingsKey] = vol;
                    _settings.Save();
                    UpdateCircleIndicator();
                },
                OnMuteToggledByUser = (item, mute) =>
                {
                    _audioManager.SetMasterCaptureMute(mute);
                    UpdateCircleIndicator();
                }
            };
            MasterItems.Add(inItem);
            AllConfigurableItems.Add(inItem);

            // 3. アプリセッション
            var apps = _audioManager.GetAppSessions();
            foreach (var app in apps)
            {
                AddAppItem(app);
            }

            AppCountBadge.Text = $"({AppItems.Count})";
            UpdateAppEmptyState();
            UpdateCircleIndicator();
        }

        private void UpdateAppEmptyState()
        {
            NoAppSessionsText.Visibility = (AppItemsList.Visibility == Visibility.Visible && AppItems.Count == 0)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void AddAppItem(AppSessionInfo app)
        {
            string id = app.SessionKey;
            string icon = "🎵";
            string lower = app.ProcessName.ToLower();
            if (lower.Contains("discord")) icon = "💬";
            else if (lower.Contains("chrome") || lower.Contains("msedge") || lower.Contains("firefox") || lower.Contains("brave")) icon = "🌐";
            else if (lower.Contains("spotify")) icon = "🎧";
            else if (lower.Contains("game") || lower.Contains("steam")) icon = "🎮";

            // サブテキスト（Discordの通話/通知音などを明示）
            string subText = !string.IsNullOrEmpty(app.SubTypeName) ? app.SubTypeName : $"PID: {app.ProcessId}";

            string settingsKey = $"app_{app.ProcessName.ToLower()}_{app.SubTypeName}";
            float initialVolume = app.Volume;
            if (_settings.SavedVolumes.TryGetValue(settingsKey, out float savedVol))
            {
                if (Math.Abs(initialVolume - savedVol) > 1.0f)
                {
                    initialVolume = savedVol;
                    _audioManager.SetAppSessionVolume(app.DeviceId, app.ProcessId, app.SessionIndex, initialVolume);
                }
            }

            var newItem = new AudioItemViewModel
            {
                Id = id,
                SettingsKey = settingsKey,
                Name = app.ProcessName,
                SubText = subText,
                Icon = icon,
                Volume = initialVolume,
                IsMuted = app.IsMuted,
                Type = AudioItemType.ApplicationSession,
                IsVisible = !_settings.HiddenItems.GetValueOrDefault(settingsKey, false),
                OnVolumeChangedByUser = (item, vol) =>
                {
                    _audioManager.SetAppSessionVolume(app.DeviceId, app.ProcessId, app.SessionIndex, vol);
                    _settings.SavedVolumes[item.SettingsKey] = vol;
                    _settings.Save();
                },
                OnMuteToggledByUser = (item, mute) => _audioManager.SetAppSessionMute(app.DeviceId, app.ProcessId, app.SessionIndex, mute)
            };

            AppItems.Add(newItem);
            AllConfigurableItems.Add(newItem);
        }

        private void SyncState()
        {
            // マスター出力同期
            var outItem = MasterItems.FirstOrDefault(i => i.Id == "master_playback");
            if (outItem != null)
            {
                var (outVol, outMute) = _audioManager.GetMasterPlayback();
                outItem.Volume = outVol;
                outItem.IsMuted = outMute;
            }

            // マイク同期
            var inItem = MasterItems.FirstOrDefault(i => i.Id == "master_capture");
            if (inItem != null)
            {
                bool hasCapture = _audioManager.DefaultCaptureDevice != null;
                inItem.IsEnabled = hasCapture;
                inItem.SubText = hasCapture ? "Windows Microphone" : "入力デバイス未検出（スライダー無効）";
                var (inVol, inMute) = _audioManager.GetMasterCapture();
                inItem.Volume = inVol;
                inItem.IsMuted = inMute;
                UpdateCircleIndicator();
            }

            // 丸ボタンモード中または最小化中はアプリ別セッション列挙をスキップして負荷・メモリを削減
            if (FullPanelContainer.Visibility != Visibility.Visible || WindowState == WindowState.Minimized)
            {
                return;
            }

            // アプリ同期
            var apps = _audioManager.GetAppSessions();
            var currentKeys = apps.Select(a => a.SessionKey).ToHashSet();

            // 終了アプリ削除
            var toRemove = AppItems.Where(i => !currentKeys.Contains(i.Id)).ToList();
            foreach (var r in toRemove)
            {
                AppItems.Remove(r);
                AllConfigurableItems.Remove(r);
            }

            // 更新または追加
            foreach (var app in apps)
            {
                var existing = AppItems.FirstOrDefault(i => i.Id == app.SessionKey);
                if (existing != null)
                {
                    existing.Volume = app.Volume;
                    existing.IsMuted = app.IsMuted;
                    if (!string.IsNullOrEmpty(app.SubTypeName))
                    {
                        existing.SubText = app.SubTypeName;
                    }
                }
                else
                {
                    AddAppItem(app);
                }
            }

            AppCountBadge.Text = $"({AppItems.Count})";
            UpdateAppEmptyState();
        }

        private void UpdateCircleIndicator()
        {
            var inItem = MasterItems.FirstOrDefault(i => i.Id == "master_capture");
            if (inItem != null && !inItem.IsEnabled)
            {
                CircleIndicator.Fill = CircleDisabledBrush;
                CircleMicIcon.Text = "🎧";
                CircleModeContainer.ToolTip = "入力デバイス未検出\nクリック / 右クリック: AudioDock を開く";
            }
            else if (inItem != null && inItem.IsMuted)
            {
                CircleIndicator.Fill = CircleMutedBrush;
                CircleMicIcon.Text = "🔇";
                CircleModeContainer.ToolTip = "左クリック: マイクミュート解除\nダブルクリック / 右クリック: AudioDock を開く";
            }
            else
            {
                CircleIndicator.Fill = CircleActiveBrush;
                CircleMicIcon.Text = "🎤";
                CircleModeContainer.ToolTip = "左クリック: マイクミュート切替\nダブルクリック / 右クリック: AudioDock を開く";
            }
        }

        // ==========================================
        // 丸ボタンのドラッグ＆クリック高精度ハンドラ
        // ==========================================
        private void Circle_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                _circleClickTimer.Stop();
                _isDraggingCircle = false;
                CircleModeContainer.ReleaseMouseCapture();
                ExpandPanel_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            _isDraggingCircle = true;
            _hasMovedCircle = false;
            _circleDragStartMouse = PointToScreen(e.GetPosition(this));
            _circleDragStartWin = new Point(Left, Top);
            CircleModeContainer.CaptureMouse();
        }

        private void Circle_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_isDraggingCircle)
            {
                Point curMouse = PointToScreen(e.GetPosition(this));
                double deltaX = curMouse.X - _circleDragStartMouse.X;
                double deltaY = curMouse.Y - _circleDragStartMouse.Y;

                if (Math.Abs(deltaX) > 3 || Math.Abs(deltaY) > 3)
                {
                    _hasMovedCircle = true;
                    Left = _circleDragStartWin.X + deltaX;
                    Top = _circleDragStartWin.Y + deltaY;
                }
            }
        }

        private void Circle_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDraggingCircle)
            {
                _isDraggingCircle = false;
                CircleModeContainer.ReleaseMouseCapture();

                if (_hasMovedCircle)
                {
                    // ドラッグ移動完了時：位置を保存
                    _settings.CircleLeft = Left;
                    _settings.CircleTop = Top;
                    _settings.Save();
                }
                else
                {
                    // 移動していなければクリックとみなし、ダブルクリック判定後に処理
                    _circleClickTimer.Stop();
                    _circleClickTimer.Start();
                }
            }
        }

        private void ToggleMasterMic()
        {
            var inItem = MasterItems.FirstOrDefault(i => i.Id == "master_capture");
            if (inItem != null)
            {
                inItem.ToggleMuteFromUser();
                UpdateCircleIndicator();
            }
        }

        // デバイス選択変更
        private void PlaybackDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingDeviceDropdowns) return;
            if (PlaybackDeviceCombo.SelectedItem is DeviceItem dev)
            {
                _audioManager.SwitchDefaultDevice(dev.Id);
                RefreshAll();
            }
        }

        private void CaptureDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingDeviceDropdowns) return;
            if (CaptureDeviceCombo.SelectedItem is DeviceItem dev)
            {
                _audioManager.SwitchDefaultDevice(dev.Id);
                RefreshAll();
            }
        }

        // 丸ボタンモード / フルモード切り替え
        private void CollapseToCircle_Click(object sender, RoutedEventArgs e)
        {
            // フルモード位置を保存
            _settings.FullLeft = Left;
            _settings.FullTop = Top;
            _settings.IsCircleMode = true;

            FullPanelContainer.Visibility = Visibility.Collapsed;
            CircleModeContainer.Visibility = Visibility.Visible;

            // 丸ボタン位置へ移動
            if (_settings.CircleLeft >= 0 && _settings.CircleTop >= 0)
            {
                Left = _settings.CircleLeft;
                Top = _settings.CircleTop;
            }
            else
            {
                Left = SystemParameters.WorkArea.Right - 80;
                Top = 100;
            }

            _settings.Save();
            UpdateCircleIndicator();
        }

        private void ExpandPanel_Click(object sender, RoutedEventArgs e)
        {
            // 丸ボタン位置を保存
            _settings.CircleLeft = Left;
            _settings.CircleTop = Top;
            _settings.IsCircleMode = false;

            CircleModeContainer.Visibility = Visibility.Collapsed;
            FullPanelContainer.Visibility = Visibility.Visible;

            // フルモード位置へ戻す
            if (_settings.FullLeft >= 0 && _settings.FullTop >= 0)
            {
                Left = _settings.FullLeft;
                Top = _settings.FullTop;
            }
            else
            {
                Left = SystemParameters.WorkArea.Right - 380;
                Top = 60;
            }

            _settings.Save();
            SyncState();
        }

        // アコーディオン開閉
        private void ToggleAppSection_Click(object sender, RoutedEventArgs e)
        {
            if (AppItemsList.Visibility == Visibility.Visible)
            {
                AppItemsList.Visibility = Visibility.Collapsed;
                AppAccordionArrow.Text = "▶";
            }
            else
            {
                AppItemsList.Visibility = Visibility.Visible;
                AppAccordionArrow.Text = "▼";
            }
            UpdateAppEmptyState();
        }

        // ウィンドウドラッグ（フルパネル時）
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && CircleModeContainer.Visibility != Visibility.Visible)
            {
                DragMove();
                _settings.FullLeft = Left;
                _settings.FullTop = Top;
                _settings.Save();
            }
        }

        // 各種ボタン
        private void MuteButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is AudioItemViewModel vm)
            {
                vm.ToggleMuteFromUser();
            }
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (sender is Slider slider && slider.Tag is AudioItemViewModel vm)
            {
                vm.ChangeVolumeFromUser((float)e.NewValue);
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            _audioManager.Initialize();
            RefreshAll();
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void CloseSettings_Click(object sender, RoutedEventArgs e)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
        }

        private void CheckBox_CheckedChanged(object sender, RoutedEventArgs e)
        {
            foreach (var item in AllConfigurableItems)
            {
                _settings.HiddenItems[item.SettingsKey] = !item.IsVisible;
            }
            _settings.Save();

            MasterItemsList.Items.Refresh();
            AppItemsList.Items.Refresh();
        }

        // スタートアップ常駐設定
        private void StartupCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            bool isChecked = StartupCheckBox.IsChecked == true;
            _settings.StartWithWindows = isChecked;
            _settings.Save();

            SetStartupRegistry(isChecked);
        }

        private void SetStartupRegistry(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (key != null)
                {
                    string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
                    if (enable && !string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue("AudioDock", $"\"{exePath}\"");
                    }
                    else
                    {
                        key.DeleteValue("AudioDock", false);
                    }
                }
            }
            catch { }
        }

        private TranscribeWindow? _transcribeWindow;

        // 録音 & 文字起こしコントロール
        private void RecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_recorder.IsRecording)
            {
                // 録音開始 (ドロップダウン選択中のデバイスを優先)
                NAudio.CoreAudioApi.MMDevice? capDev = null;
                if (CaptureDeviceCombo?.SelectedItem is DeviceItem capItem && !string.IsNullOrEmpty(capItem.Id))
                {
                    capDev = _audioManager.GetDeviceById(capItem.Id);
                }
                capDev ??= _audioManager.DefaultCaptureDevice;

                NAudio.CoreAudioApi.MMDevice? playDev = null;
                if (PlaybackDeviceCombo?.SelectedItem is DeviceItem playItem && !string.IsNullOrEmpty(playItem.Id))
                {
                    playDev = _audioManager.GetDeviceById(playItem.Id);
                }
                playDev ??= _audioManager.DefaultPlaybackDevice;

                _recorder.StartRecording(capDev, playDev);
                _recordStartTime = DateTime.Now;
                _recordingTimer.Start();

                if (_recorder.HasMicCapture && _recorder.HasLoopbackCapture)
                    _currentRecordingModeLabel = "デュアル録音";
                else if (_recorder.HasLoopbackCapture)
                    _currentRecordingModeLabel = "PC音声のみ";
                else if (_recorder.HasMicCapture)
                    _currentRecordingModeLabel = "マイクのみ";
                else
                    _currentRecordingModeLabel = "録音デバイスなし";

                RecordButton.Content = "■ 停止";
                RecordButton.Background = RecStopBrush; // 録音中は緑の停止ボタン
                RecordStatusText.Text = $"録音中: 00:00 ({_currentRecordingModeLabel})";
                RecordStatusText.Foreground = RecActiveTextBrush;

                // 文字起こし画面を自動オープン（または待機表示）
                EnsureTranscribeWindow();
                if (_recorder.HasMicCapture)
                {
                    string micName = capDev?.FriendlyName ?? "既定マイク";
                    _transcribeWindow?.AddLine("システム", $"録音・文字起こしを開始しました (使用マイク: {micName})", true);
                }
                else
                {
                    _transcribeWindow?.AddLine("システム", "録音・文字起こしを開始しました (マイク未検出のためPC音声のみ録音)", false);
                }
            }
            else
            {
                // 録音停止
                _recordingTimer.Stop();
                var (micFile, pcFile) = _recorder.StopRecording();

                RecordButton.Content = "● 録音開始";
                RecordButton.Background = RecStartBrush; // 赤
                RecordStatusText.Text = "録音完了！";
                RecordStatusText.Foreground = MicActiveBrush;

                _transcribeWindow?.AddLine("システム", "録音を停止しました。メモを自動保存しました。", false);

                // メモを自動保存 (.txt)
                string? memoPath = _transcribeWindow?.AutoSaveMemo();

                // 保存モードに応じた後処理 (0: テキストのみ/音声削除, 1: テキスト+音声保存, 2: 音声のみ)
                HandleRecordingSaveMode(micFile, pcFile, memoPath);
            }
        }

        private void HandleRecordingSaveMode(string? micFile, string? pcFile, string? memoPath)
        {
            try
            {
                if (_settings.SaveMode == 0) // テキストのみ (音声ファイル自動削除で容量ゼロ運用)
                {
                    if (!string.IsNullOrEmpty(micFile) && System.IO.File.Exists(micFile))
                    {
                        System.IO.File.Delete(micFile);
                    }
                    if (!string.IsNullOrEmpty(pcFile) && System.IO.File.Exists(pcFile))
                    {
                        System.IO.File.Delete(pcFile);
                    }
                    RecordStatusText.Text = "メモ保存完了 (音声自動削除・容量0MB)";
                }
                else
                {
                    RecordStatusText.Text = "メモ & 音声WAV保存完了！ (📁で確認)";
                }
            }
            catch { }
        }

        private SubtitleOverlayWindow? _subtitleOverlayWindow;

        public void EnsureSubtitleOverlayWindow()
        {
            if (_subtitleOverlayWindow == null || !_subtitleOverlayWindow.IsLoaded)
            {
                _subtitleOverlayWindow = new SubtitleOverlayWindow(_settings);
                _subtitleOverlayWindow.ClosedByUser += () =>
                {
                    _settings.IsSubtitleOverlayOpen = false;
                    _settings.Save();
                };
                _subtitleOverlayWindow.SettingsChanged += () =>
                {
                    _settings.Save();
                };
            }
            _subtitleOverlayWindow.Show();
            _subtitleOverlayWindow.Activate();
            _settings.IsSubtitleOverlayOpen = true;
            _settings.Save();

            // 字幕オーバーレイ表示時は、動画やDVD音声を拾えるよう自動的にPC音ループバックを有効化
            _recorder.TranscribeLoopback = true;
            if (_transcribeWindow != null)
            {
                _transcribeWindow.SetLoopbackChecked(true);
            }
        }

        public void ToggleSubtitleOverlay()
        {
            if (_subtitleOverlayWindow != null && _subtitleOverlayWindow.IsVisible)
            {
                _subtitleOverlayWindow.Hide();
                _settings.IsSubtitleOverlayOpen = false;
                _settings.Save();
            }
            else
            {
                EnsureSubtitleOverlayWindow();
            }
        }

        private void ToggleSubtitleOverlay_Click(object sender, RoutedEventArgs e)
        {
            ToggleSubtitleOverlay();
        }

        private void EnsureTranscribeWindow()
        {
            if (_transcribeWindow == null || !_transcribeWindow.IsLoaded)
            {
                _transcribeWindow = new TranscribeWindow();
                _transcribeWindow.SetTranslationMode(_settings.TranslationMode);
                _transcribeWindow.SetLoopbackChecked(_recorder.TranscribeLoopback);
                _transcribeWindow.TranscribeLoopbackChanged += (enabled) =>
                {
                    _recorder.TranscribeLoopback = enabled;
                };
                _transcribeWindow.TranslationModeChanged += (mode) =>
                {
                    _settings.TranslationMode = mode;
                    _settings.Save();
                };
                _transcribeWindow.ToggleOverlayRequested += () =>
                {
                    ToggleSubtitleOverlay();
                };
                // メインウィンドウのすぐ左に配置
                _transcribeWindow.Left = Math.Max(20, Left - 430);
                _transcribeWindow.Top = Top;
            }
            _transcribeWindow.Show();
            _transcribeWindow.Activate();
        }

        private void OpenTranscribeWindow_Click(object sender, RoutedEventArgs e)
        {
            EnsureTranscribeWindow();
        }

        private void SaveModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SaveModeCombo != null && _settings != null)
            {
                _settings.SaveMode = SaveModeCombo.SelectedIndex;
                _settings.Save();
            }
        }

        private void RecordingTimer_Tick(object? sender, EventArgs e)
        {
            if (_recorder.IsRecording)
            {
                TimeSpan elapsed = DateTime.Now - _recordStartTime;
                RecordStatusText.Text = $"録音中: {elapsed:mm\\:ss} ({_currentRecordingModeLabel})";
            }
        }

        private void OpenRecordFolder_Click(object sender, RoutedEventArgs e)
        {
            string docPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string folder = System.IO.Path.Combine(docPath, "AudioDock_Recordings");
            if (!System.IO.Directory.Exists(folder))
            {
                System.IO.Directory.CreateDirectory(folder);
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            _recordingTimer.Stop();
            _recorder.Dispose();
            _whisper.Dispose();
            _subtitleOverlayWindow?.Close();
            _transcribeWindow?.Close();
            _settings.Save();
            _fastSyncTimer.Stop();
            _audioManager.Dispose();
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            _recordingTimer.Stop();
            _recorder.Dispose();
            _whisper.Dispose();
            _subtitleOverlayWindow?.Close();
            _transcribeWindow?.Close();
            _settings.Save();
            _fastSyncTimer.Stop();
            _audioManager.Dispose();
            base.OnClosed(e);
        }
    }
}