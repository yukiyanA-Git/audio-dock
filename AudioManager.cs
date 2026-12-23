using System;
using System.Collections.Generic;
using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace AudioQuickWidget
{
    public class DeviceItem
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsDefault { get; set; }
        public override string ToString() => Name;
    }

    public class AudioManager : IDisposable, NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
    {
        private readonly MMDeviceEnumerator _deviceEnumerator;
        private MMDevice? _defaultPlaybackDevice;
        private MMDevice? _defaultCaptureDevice;
        public MMDevice? DefaultPlaybackDevice => _defaultPlaybackDevice;
        public MMDevice? DefaultCaptureDevice => _defaultCaptureDevice;

        public event Action? StateChanged;
        public event Action? DevicesChanged;

        public AudioManager()
        {
            _deviceEnumerator = new MMDeviceEnumerator();
            try
            {
                _deviceEnumerator.RegisterEndpointNotificationCallback(this);
            }
            catch { }
        }

        public void Initialize()
        {
            try
            {
                if (_defaultPlaybackDevice != null)
                {
                    try { _defaultPlaybackDevice.AudioEndpointVolume.OnVolumeNotification -= OnPlaybackVolumeChanged; } catch { }
                    try { _defaultPlaybackDevice.AudioSessionManager.OnSessionCreated -= OnSessionCreated; } catch { }
                    _defaultPlaybackDevice.Dispose();
                }
                _defaultPlaybackDevice = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (_defaultPlaybackDevice != null)
                {
                    _defaultPlaybackDevice.AudioEndpointVolume.OnVolumeNotification += OnPlaybackVolumeChanged;
                    _defaultPlaybackDevice.AudioSessionManager.OnSessionCreated += OnSessionCreated;
                }
            }
            catch { _defaultPlaybackDevice = null; }

            try
            {
                if (_defaultCaptureDevice != null)
                {
                    try { _defaultCaptureDevice.AudioEndpointVolume.OnVolumeNotification -= OnCaptureVolumeChanged; } catch { }
                    _defaultCaptureDevice.Dispose();
                }
                _defaultCaptureDevice = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
                if (_defaultCaptureDevice != null)
                {
                    _defaultCaptureDevice.AudioEndpointVolume.OnVolumeNotification += OnCaptureVolumeChanged;
                }
            }
            catch { _defaultCaptureDevice = null; }
        }

        private void OnPlaybackVolumeChanged(AudioVolumeNotificationData data) => StateChanged?.Invoke();
        private void OnCaptureVolumeChanged(AudioVolumeNotificationData data) => StateChanged?.Invoke();
        private void OnSessionCreated(object sender, NAudio.CoreAudioApi.Interfaces.IAudioSessionControl newSession) => StateChanged?.Invoke();

        // IMMNotificationClient コールバック（デバイスの抜き差しを即検知）
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => DevicesChanged?.Invoke();
        public void OnDeviceAdded(string pwstrDeviceId) => DevicesChanged?.Invoke();
        public void OnDeviceRemoved(string deviceId) => DevicesChanged?.Invoke();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => DevicesChanged?.Invoke();
        public void OnPropertyValueChanged(string pwstrDeviceId, NAudio.CoreAudioApi.PropertyKey key) { }

        public List<DeviceItem> GetPlaybackDevices()
        {
            var list = new List<DeviceItem>();
            string defaultId = _defaultPlaybackDevice?.ID ?? string.Empty;
            try
            {
                var devices = _deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                foreach (var dev in devices)
                {
                    using (dev)
                    {
                        list.Add(new DeviceItem
                        {
                            Id = dev.ID,
                            Name = dev.FriendlyName,
                            IsDefault = (dev.ID == defaultId)
                        });
                    }
                }
            }
            catch { }
            return list;
        }

        public List<DeviceItem> GetCaptureDevices()
        {
            var list = new List<DeviceItem>();
            string defaultId = _defaultCaptureDevice?.ID ?? string.Empty;
            try
            {
                var devices = _deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
                foreach (var dev in devices)
                {
                    using (dev)
                    {
                        list.Add(new DeviceItem
                        {
                            Id = dev.ID,
                            Name = dev.FriendlyName,
                            IsDefault = (dev.ID == defaultId)
                        });
                    }
                }
            }
            catch { }
            return list;
        }

        public bool SwitchDefaultDevice(string deviceId)
        {
            bool success = AudioDeviceSwitcher.SetDefaultEndpoint(deviceId);
            if (success)
            {
                Initialize();
            }
            return success;
        }

        public MMDevice? GetDeviceById(string deviceId)
        {
            try
            {
                return _deviceEnumerator.GetDevice(deviceId);
            }
            catch
            {
                return null;
            }
        }

        public (float volume, bool isMuted) GetMasterPlayback()
        {
            if (_defaultPlaybackDevice == null) return (0, false);
            try
            {
                return (_defaultPlaybackDevice.AudioEndpointVolume.MasterVolumeLevelScalar * 100f,
                        _defaultPlaybackDevice.AudioEndpointVolume.Mute);
            }
            catch
            {
                return (0, false);
            }
        }

        public void SetMasterPlaybackVolume(float volume)
        {
            if (_defaultPlaybackDevice == null) return;
            try
            {
                _defaultPlaybackDevice.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(volume / 100f, 0f, 1f);
            }
            catch { }
        }

        public void SetMasterPlaybackMute(bool isMuted)
        {
            if (_defaultPlaybackDevice == null) return;
            try
            {
                _defaultPlaybackDevice.AudioEndpointVolume.Mute = isMuted;
            }
            catch { }
        }

        public (float volume, bool isMuted) GetMasterCapture()
        {
            if (_defaultCaptureDevice == null) return (0, false);
            try
            {
                return (_defaultCaptureDevice.AudioEndpointVolume.MasterVolumeLevelScalar * 100f,
                        _defaultCaptureDevice.AudioEndpointVolume.Mute);
            }
            catch
            {
                return (0, false);
            }
        }

        public void SetMasterCaptureVolume(float volume)
        {
            if (_defaultCaptureDevice == null) return;
            try
            {
                _defaultCaptureDevice.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(volume / 100f, 0f, 1f);
            }
            catch { }
        }

        public void SetMasterCaptureMute(bool isMuted)
        {
            if (_defaultCaptureDevice == null) return;
            try
            {
                _defaultCaptureDevice.AudioEndpointVolume.Mute = isMuted;
            }
            catch { }
        }

        /// <summary>
        /// 全てのアクティブな出力デバイスからアプリのオーディオセッションを収集します。
        /// Discordなどが規定デバイス以外のヘッドセット等に割り当てられている場合も確実に検出します。
        /// </summary>
        public List<AppSessionInfo> GetAppSessions()
        {
            var results = new List<AppSessionInfo>();

            try
            {
                int selfPid = Environment.ProcessId;
                var renderDevices = _deviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                int discordCounter = 1;

                foreach (var device in renderDevices)
                {
                    using (device)
                    {
                        try
                        {
                            var sessionManager = device.AudioSessionManager;
                            sessionManager.RefreshSessions();
                            var sessions = sessionManager.Sessions;
                            var count = sessions.Count;

                            for (int i = 0; i < count; i++)
                            {
                                using var session = sessions[i];
                                var processId = (int)session.GetProcessID;
                                if (processId == 0 || processId == selfPid) continue;

                                string processName = "アプリ";
                                try
                                {
                                    using var proc = Process.GetProcessById(processId);
                                    processName = proc.ProcessName;
                                }
                                catch { }

                                if (string.Equals(processName, "AudioDock", StringComparison.OrdinalIgnoreCase)) continue;

                                string lowerProc = processName.ToLower();
                                string instanceId = session.GetSessionInstanceIdentifier ?? string.Empty;
                                string identifier = session.GetSessionIdentifier ?? string.Empty;

                                // サブテキストの判定
                                string subType = string.Empty;
                                if (lowerProc.Contains("discord"))
                                {
                                    if (instanceId.Contains("communications", StringComparison.OrdinalIgnoreCase) ||
                                        identifier.Contains("communications", StringComparison.OrdinalIgnoreCase))
                                    {
                                        subType = "ボイス通話音声";
                                    }
                                    else if (count > 1)
                                    {
                                        subType = $"セッション #{discordCounter++}";
                                    }
                                    else
                                    {
                                        subType = "通知音・効果音";
                                    }
                                }
                                else if (session.IsSystemSoundsSession)
                                {
                                    subType = "システム音";
                                }
                                else
                                {
                                    subType = $"PID: {processId}";
                                }

                                // 固有のキー（デバイスID + プロセスID + 種別）でリフレッシュ時のチラつきを防止
                                string uniqueKey = $"{device.ID}_{processId}_{subType}";

                                results.Add(new AppSessionInfo
                                {
                                    ProcessId = processId,
                                    ProcessName = processName,
                                    SubTypeName = subType,
                                    SessionKey = uniqueKey,
                                    DeviceId = device.ID,
                                    Volume = session.SimpleAudioVolume.Volume * 100f,
                                    IsMuted = session.SimpleAudioVolume.Mute,
                                    SessionIndex = i
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // Discordが「画面を開いて起動中」なのに音声セッションが待機（休止）状態になっている場合のみ保持
            try
            {
                bool hasDiscordSession = results.Any(r => r.ProcessName.ToLower().Contains("discord"));
                if (!hasDiscordSession)
                {
                    // ウィンドウが表示されている（完全に終了またはトレイに隠れていない）Discordプロセスのみ対象
                    var discordProcs = Process.GetProcessesByName("Discord");
                    try
                    {
                        var activeGuiProc = discordProcs.FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrEmpty(p.MainWindowTitle));

                        if (activeGuiProc != null)
                        {
                            string defaultDevId = _defaultPlaybackDevice?.ID ?? string.Empty;

                            results.Add(new AppSessionInfo
                            {
                                ProcessId = activeGuiProc.Id,
                                ProcessName = "Discord",
                                SubTypeName = "待機中 (通話・通知)",
                                SessionKey = $"standby_discord_{activeGuiProc.Id}",
                                DeviceId = defaultDevId,
                                Volume = 100f,
                                IsMuted = false,
                                SessionIndex = -1
                            });
                        }
                    }
                    finally
                    {
                        foreach (var p in discordProcs) p.Dispose();
                    }
                }
            }
            catch { }

            return results;
        }

        public void SetAppSessionVolume(string deviceId, int processId, int sessionIndex, float volume)
        {
            try
            {
                using var device = _deviceEnumerator.GetDevice(deviceId);
                if (device != null)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    if (sessionIndex >= 0 && sessionIndex < sessions.Count)
                    {
                        using var targetSession = sessions[sessionIndex];
                        if ((int)targetSession.GetProcessID == processId)
                        {
                            targetSession.SimpleAudioVolume.Volume = Math.Clamp(volume / 100f, 0f, 1f);
                            return;
                        }
                    }

                    // インデックスが合わない場合はプロセスID一致でフォールバック
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        using var s = sessions[i];
                        if ((int)s.GetProcessID == processId)
                        {
                            s.SimpleAudioVolume.Volume = Math.Clamp(volume / 100f, 0f, 1f);
                        }
                    }
                }
            }
            catch { }
        }

        public void SetAppSessionMute(string deviceId, int processId, int sessionIndex, bool isMuted)
        {
            try
            {
                using var device = _deviceEnumerator.GetDevice(deviceId);
                if (device != null)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    if (sessionIndex >= 0 && sessionIndex < sessions.Count)
                    {
                        using var targetSession = sessions[sessionIndex];
                        if ((int)targetSession.GetProcessID == processId)
                        {
                            targetSession.SimpleAudioVolume.Mute = isMuted;
                            return;
                        }
                    }

                    // インデックスが合わない場合はプロセスID一致でフォールバック
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        using var s = sessions[i];
                        if ((int)s.GetProcessID == processId)
                        {
                            s.SimpleAudioVolume.Mute = isMuted;
                        }
                    }
                }
            }
            catch { }
        }

        public void Dispose()
        {
            if (_defaultPlaybackDevice != null)
            {
                try { _defaultPlaybackDevice.AudioEndpointVolume.OnVolumeNotification -= OnPlaybackVolumeChanged; } catch { }
                try { _defaultPlaybackDevice.AudioSessionManager.OnSessionCreated -= OnSessionCreated; } catch { }
                _defaultPlaybackDevice.Dispose();
            }
            if (_defaultCaptureDevice != null)
            {
                try { _defaultCaptureDevice.AudioEndpointVolume.OnVolumeNotification -= OnCaptureVolumeChanged; } catch { }
                _defaultCaptureDevice.Dispose();
            }
            try { _deviceEnumerator.UnregisterEndpointNotificationCallback(this); } catch { }
            _deviceEnumerator.Dispose();
        }
    }

    public class AppSessionInfo
    {
        public int ProcessId { get; set; }
        public string ProcessName { get; set; } = string.Empty;
        public string SubTypeName { get; set; } = string.Empty;
        public string SessionKey { get; set; } = string.Empty;
        public string DeviceId { get; set; } = string.Empty;
        public float Volume { get; set; }
        public bool IsMuted { get; set; }
        public int SessionIndex { get; set; }
    }
}
