using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace AudioQuickWidget
{
    public class AudioItemViewModel : INotifyPropertyChanged
    {
        private string _name = string.Empty;
        private string _subText = string.Empty;
        private float _volume;
        private bool _isMuted;
        private bool _isVisible = true;
        private string _icon = "🔊";

        public string Id { get; set; } = string.Empty;
        public string SettingsKey { get; set; } = string.Empty;
        public AudioItemType Type { get; set; }

        public string Name
        {
            get => _name;
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        public string SubText
        {
            get => _subText;
            set { if (_subText != value) { _subText = value; OnPropertyChanged(); } }
        }

        public string Icon
        {
            get => _icon;
            set { if (_icon != value) { _icon = value; OnPropertyChanged(); } }
        }

        public float Volume
        {
            get => _volume;
            set
            {
                var clamped = Math.Clamp(value, 0f, 100f);
                if (Math.Abs(_volume - clamped) > 0.1f)
                {
                    _volume = clamped;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(VolumeText));
                }
            }
        }

        public string VolumeText => $"{(int)Math.Round(Volume)}%";

        public bool IsMuted
        {
            get => _isMuted;
            set
            {
                if (_isMuted != value)
                {
                    _isMuted = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(MuteButtonText));
                    OnPropertyChanged(nameof(MuteButtonBrush));
                }
            }
        }

        public bool IsVisible
        {
            get => _isVisible;
            set { if (_isVisible != value) { _isVisible = value; OnPropertyChanged(); } }
        }

        // ラベル改善: 「ON (通常)」 / 「MUTE (消音)」
        public string MuteButtonText => IsMuted ? "🔇 MUTE" : "🔊 ON";

        public Brush MuteButtonBrush => IsMuted
            ? new SolidColorBrush(Color.FromRgb(220, 53, 69)) // 赤
            : new SolidColorBrush(Color.FromRgb(40, 167, 69)); // 緑

        // コールバック
        public Action<AudioItemViewModel, float>? OnVolumeChangedByUser { get; set; }
        public Action<AudioItemViewModel, bool>? OnMuteToggledByUser { get; set; }

        public void ChangeVolumeFromUser(float newVolume)
        {
            Volume = newVolume;
            OnVolumeChangedByUser?.Invoke(this, newVolume);
        }

        public void ToggleMuteFromUser()
        {
            IsMuted = !IsMuted;
            OnMuteToggledByUser?.Invoke(this, IsMuted);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public enum AudioItemType
    {
        MasterOutput,
        MasterInput,
        ApplicationSession
    }
}
