using System;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioQuickWidget
{
    public class AudioRecorder : IDisposable
    {
        private WasapiCapture? _micCapture;
        private WasapiLoopbackCapture? _loopbackCapture;
        private WaveFileWriter? _micWriter;
        private WaveFileWriter? _loopbackWriter;

        // 音声アクティビティ検出 (VAD) & フレーズ単位のチャンク分割
        private float _micNoiseFloor = 0.005f;
        private const int MaxChunkMs = 4500;         // 1チャンクの最大長 (4.5秒)
        private const int SilencePauseMs = 600;      // フレーズ終了判定の無音期間 (0.6秒)

        // マイク (自分) チャンク状態
        private WaveFileWriter? _micChunkWriter;
        private string? _micChunkPath;
        private DateTime _micChunkStartTime = DateTime.MinValue;
        private DateTime _micLastVoiceTime = DateTime.MinValue;
        private bool _micIsSpeaking = false;
        private float _micChunkPeak = 0f;

        // ループバック (相手) チャンク状態
        private WaveFileWriter? _loopbackChunkWriter;
        private string? _loopbackChunkPath;
        private DateTime _loopbackChunkStartTime = DateTime.MinValue;
        private DateTime _loopbackLastVoiceTime = DateTime.MinValue;
        private bool _loopbackIsSpeaking = false;
        private float _loopbackChunkPeak = 0f;
        private string _currentLoopbackSpeaker = "相手";

        private readonly object _chunkLock = new();

        private string? _micFilePath;
        private string? _loopbackFilePath;
        private string? _outputDirectory;
        private string? _tempChunkDir;

        private readonly SpeakerDiarizer _diarizer = new();

        public bool IsRecording { get; private set; }
        public bool HasMicCapture { get; private set; }
        public bool HasLoopbackCapture { get; private set; }
        public bool TranscribeLoopback { get; set; } = false; // デフォルトはOFF (ゲーム音・BGMの誤文字起こしを防止)

        public event Action<string, string, bool>? AudioChunkReady; // chunkFilePath, speaker, isSelf
        public event Action<float>? MicLevelChanged;

        public string? LastMicFile => _micFilePath;
        public string? LastLoopbackFile => _loopbackFilePath;

        public void StartRecording(MMDevice? micDevice, MMDevice? playbackDevice)
        {
            if (IsRecording) return;
            _diarizer.Reset();
            _micNoiseFloor = 0.005f;

            string docPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            _outputDirectory = Path.Combine(docPath, "AudioDock_Recordings");
            if (!Directory.Exists(_outputDirectory))
            {
                Directory.CreateDirectory(_outputDirectory);
            }

            _tempChunkDir = Path.Combine(Path.GetTempPath(), "AudioDock_Chunks");
            if (!Directory.Exists(_tempChunkDir))
            {
                Directory.CreateDirectory(_tempChunkDir);
            }

            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            _micFilePath = null;
            _loopbackFilePath = null;
            HasMicCapture = false;
            HasLoopbackCapture = false;

            // 1. マイク録音 (自分の声) — 入力デバイスが存在する場合のみ開始
            if (micDevice != null)
            {
                try
                {
                    _micFilePath = Path.Combine(_outputDirectory, $"Record_{timestamp}_MyVoice.wav");
                    _micCapture = new WasapiCapture(micDevice);
                    _micWriter = new WaveFileWriter(_micFilePath, _micCapture.WaveFormat);

                    _micIsSpeaking = false;
                    _micChunkPeak = 0f;

                    _micCapture.DataAvailable += (s, a) =>
                    {
                        _micWriter?.Write(a.Buffer, 0, a.BytesRecorded);

                        // 32-bit float のピーク音量を計測
                        float peak = GetPeakAmplitude(a.Buffer, a.BytesRecorded);
                        MicLevelChanged?.Invoke(peak);

                        // 環境音・マイク固有の暗騒音レベルを適応学習
                        if (peak < 0.025f)
                        {
                            _micNoiseFloor = _micNoiseFloor * 0.95f + peak * 0.05f;
                        }
                        float activeThreshold = Math.Max(0.012f, _micNoiseFloor * 2.2f);

                        lock (_chunkLock)
                        {
                            var now = DateTime.Now;

                            if (peak >= activeThreshold)
                            {
                                // 声を検出
                                _micLastVoiceTime = now;
                                _micChunkPeak = Math.Max(_micChunkPeak, peak);

                                if (!_micIsSpeaking)
                                {
                                    // 新しい発話の開始
                                    _micIsSpeaking = true;
                                    StartNewMicChunk();
                                }
                            }

                            if (_micIsSpeaking)
                            {
                                _micChunkWriter?.Write(a.Buffer, 0, a.BytesRecorded);

                                double speechDuration = (now - _micChunkStartTime).TotalMilliseconds;
                                double silenceDuration = (now - _micLastVoiceTime).TotalMilliseconds;

                                // フレーズの区切り (0.6秒の沈黙、または4.5秒の最大長に達した場合)
                                if (silenceDuration >= SilencePauseMs || speechDuration >= MaxChunkMs)
                                {
                                    FinalizeMicChunk(activeThreshold);
                                }
                            }
                        }
                    };

                    _micCapture.StartRecording();
                    HasMicCapture = true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Mic capture error: {ex.Message}");
                    _micFilePath = null;
                    HasMicCapture = false;
                }
            }

            // 2. ループバック録音 (PC音声・相手の声・Discord)
            try
            {
                _loopbackFilePath = Path.Combine(_outputDirectory, $"Record_{timestamp}_PCVoice.wav");
                _loopbackCapture = playbackDevice != null ? new WasapiLoopbackCapture(playbackDevice) : new WasapiLoopbackCapture();
                _loopbackWriter = new WaveFileWriter(_loopbackFilePath, _loopbackCapture.WaveFormat);

                _loopbackIsSpeaking = false;
                _loopbackChunkPeak = 0f;
                _currentLoopbackSpeaker = "相手";

                _loopbackCapture.DataAvailable += (s, a) =>
                {
                    _loopbackWriter?.Write(a.Buffer, 0, a.BytesRecorded);

                    // 相手の文字起こしが無効の場合はPC音声チャンクを生成しない (ゲーム音・BGMの誤爆防止)
                    if (!TranscribeLoopback) return;

                    float peak = GetPeakAmplitude(a.Buffer, a.BytesRecorded);

                    lock (_chunkLock)
                    {
                        var now = DateTime.Now;

                        if (peak >= 0.015f)
                        {
                            _loopbackLastVoiceTime = now;
                            _loopbackChunkPeak = Math.Max(_loopbackChunkPeak, peak);

                            if (!_loopbackIsSpeaking)
                            {
                                _loopbackIsSpeaking = true;
                                StartNewLoopbackChunk();
                            }

                            // 相手の声紋判定
                            if (a.BytesRecorded > 400)
                            {
                                _currentLoopbackSpeaker = _diarizer.IdentifySpeaker(a.Buffer, 0, Math.Min(a.BytesRecorded, 4000));
                            }
                        }

                        if (_loopbackIsSpeaking)
                        {
                            _loopbackChunkWriter?.Write(a.Buffer, 0, a.BytesRecorded);

                            double speechDuration = (now - _loopbackChunkStartTime).TotalMilliseconds;
                            double silenceDuration = (now - _loopbackLastVoiceTime).TotalMilliseconds;

                            if (silenceDuration >= SilencePauseMs || speechDuration >= MaxChunkMs)
                            {
                                FinalizeLoopbackChunk(_currentLoopbackSpeaker);
                            }
                        }
                    }
                };

                _loopbackCapture.StartRecording();
                HasLoopbackCapture = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Loopback capture error: {ex.Message}");
                _loopbackFilePath = null;
                HasLoopbackCapture = false;
            }

            IsRecording = true;
        }

        private static float GetPeakAmplitude(byte[] buffer, int bytesRecorded)
        {
            float max = 0f;
            for (int i = 0; i <= bytesRecorded - 4; i += 4)
            {
                float val = Math.Abs(BitConverter.ToSingle(buffer, i));
                if (val > max) max = val;
            }
            return max;
        }

        private void StartNewMicChunk()
        {
            if (_micCapture == null || _tempChunkDir == null) return;
            try
            {
                _micChunkPath = Path.Combine(_tempChunkDir, $"mic_chunk_{Guid.NewGuid():N}.wav");
                _micChunkWriter = new WaveFileWriter(_micChunkPath, _micCapture.WaveFormat);
                _micChunkStartTime = DateTime.Now;
            }
            catch { }
        }

        private void FinalizeMicChunk(float minThreshold = 0.010f)
        {
            string? chunkToProcess = null;
            bool shouldSend = false;

            try
            {
                _micChunkWriter?.Flush();
                _micChunkWriter?.Dispose();
                _micChunkWriter = null;
                chunkToProcess = _micChunkPath;

                // 0.25秒以上かつ十分な音声エネルギーがある場合のみWhisperへ送信
                if (_micChunkPeak >= minThreshold &&
                    (DateTime.Now - _micChunkStartTime).TotalMilliseconds >= 250 &&
                    !string.IsNullOrEmpty(chunkToProcess) &&
                    File.Exists(chunkToProcess) &&
                    new FileInfo(chunkToProcess).Length > 6000)
                {
                    shouldSend = true;
                }
                else if (!string.IsNullOrEmpty(chunkToProcess) && File.Exists(chunkToProcess))
                {
                    // 無音または短すぎるゴミチャンクは破棄
                    try { File.Delete(chunkToProcess); } catch { }
                }
            }
            catch { }
            finally
            {
                _micIsSpeaking = false;
                _micChunkPeak = 0f;
            }

            if (shouldSend && !string.IsNullOrEmpty(chunkToProcess))
            {
                AudioChunkReady?.Invoke(chunkToProcess, "自分", true);
            }
        }

        private void StartNewLoopbackChunk()
        {
            if (_loopbackCapture == null || _tempChunkDir == null) return;
            try
            {
                _loopbackChunkPath = Path.Combine(_tempChunkDir, $"pc_chunk_{Guid.NewGuid():N}.wav");
                _loopbackChunkWriter = new WaveFileWriter(_loopbackChunkPath, _loopbackCapture.WaveFormat);
                _loopbackChunkStartTime = DateTime.Now;
            }
            catch { }
        }

        private void FinalizeLoopbackChunk(string speaker)
        {
            string? chunkToProcess = null;
            bool shouldSend = false;

            try
            {
                _loopbackChunkWriter?.Flush();
                _loopbackChunkWriter?.Dispose();
                _loopbackChunkWriter = null;
                chunkToProcess = _loopbackChunkPath;

                if (_loopbackChunkPeak >= 0.015f &&
                    (DateTime.Now - _loopbackChunkStartTime).TotalMilliseconds >= 250 &&
                    !string.IsNullOrEmpty(chunkToProcess) &&
                    File.Exists(chunkToProcess) &&
                    new FileInfo(chunkToProcess).Length > 6000)
                {
                    shouldSend = true;
                }
                else if (!string.IsNullOrEmpty(chunkToProcess) && File.Exists(chunkToProcess))
                {
                    try { File.Delete(chunkToProcess); } catch { }
                }
            }
            catch { }
            finally
            {
                _loopbackIsSpeaking = false;
                _loopbackChunkPeak = 0f;
            }

            if (shouldSend && !string.IsNullOrEmpty(chunkToProcess))
            {
                AudioChunkReady?.Invoke(chunkToProcess, speaker, false);
            }
        }

        public (string? micPath, string? loopbackPath) StopRecording()
        {
            if (!IsRecording) return (null, null);

            lock (_chunkLock)
            {
                if (_micIsSpeaking)
                {
                    FinalizeMicChunk();
                }
                if (_loopbackIsSpeaking)
                {
                    FinalizeLoopbackChunk(_currentLoopbackSpeaker);
                }
            }

            try
            {
                _micCapture?.StopRecording();
                _micCapture?.Dispose();
                _micCapture = null;

                _micWriter?.Flush();
                _micWriter?.Dispose();
                _micWriter = null;
            }
            catch { }

            try
            {
                _loopbackCapture?.StopRecording();
                _loopbackCapture?.Dispose();
                _loopbackCapture = null;

                _loopbackWriter?.Flush();
                _loopbackWriter?.Dispose();
                _loopbackWriter = null;
            }
            catch { }

            IsRecording = false;
            return (_micFilePath, _loopbackFilePath);
        }

        public void Dispose()
        {
            if (IsRecording)
            {
                StopRecording();
            }
        }
    }
}
