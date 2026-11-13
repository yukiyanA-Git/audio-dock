using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace AudioQuickWidget
{
    public class WhisperBridge : IDisposable
    {
        private Process? _process;
        private StreamWriter? _writer;
        private readonly object _lock = new();

        public event Action<string, string, string, bool>? TranscriptionReceived; // speaker, text, translatedText, isSelf
        public event Action<string>? StatusChanged;

        public bool IsRunning => _process != null && !_process.HasExited;

        public void Start()
        {
            if (IsRunning) return;

            string pythonExe = "python.exe";
            string localPython = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Python\Python311\python.exe");

            if (File.Exists(localPython))
            {
                pythonExe = localPython;
            }

            string scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "whisper_engine.py");

            if (!File.Exists(scriptPath))
            {
                // 開発パスの動的フォールバック
                string devScript = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    @".gemini\antigravity\scratch\AudioQuickWidget\whisper_engine.py");
                if (File.Exists(devScript))
                {
                    scriptPath = devScript;
                }
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = $"\"{scriptPath}\"",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                };

                _process = new Process { StartInfo = psi };
                _process.OutputDataReceived += Process_OutputDataReceived;
                _process.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        Debug.WriteLine($"[Whisper Error] {e.Data}");
                    }
                };

                _process.EnableRaisingEvents = true;
                _process.Exited += (s, e) =>
                {
                    StatusChanged?.Invoke("AIエンジン停止 (次回発話時に自動再起動)");
                };

                _process.Start();
                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();
                _writer = _process.StandardInput;

                StatusChanged?.Invoke("AIエンジン起動中 (GPU/CPU自動検出)...");
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"AI起動失敗: {ex.Message}");
            }
        }

        private void Process_OutputDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;

            try
            {
                using var doc = JsonDocument.Parse(e.Data);
                var root = doc.RootElement;
                string type = root.GetProperty("type").GetString() ?? "";

                if (type == "ready")
                {
                    string msg = root.GetProperty("message").GetString() ?? "準備完了";
                    StatusChanged?.Invoke(msg);
                }
                else if (type == "status")
                {
                    string msg = root.GetProperty("message").GetString() ?? "";
                    StatusChanged?.Invoke(msg);
                }
                else if (type == "result")
                {
                    string speaker = root.GetProperty("speaker").GetString() ?? "話者";
                    string text = root.GetProperty("text").GetString() ?? "";
                    string translated = "";
                    if (root.TryGetProperty("translated", out var transEl))
                    {
                        translated = transEl.GetString() ?? "";
                    }
                    bool isSelf = root.GetProperty("is_self").GetBoolean();

                    if (!string.IsNullOrWhiteSpace(text) || !string.IsNullOrWhiteSpace(translated))
                    {
                        TranscriptionReceived?.Invoke(speaker, text, translated, isSelf);
                    }
                }
                else if (type == "error")
                {
                    string msg = root.GetProperty("message").GetString() ?? "エラー";
                    StatusChanged?.Invoke($"AIエラー: {msg}");
                }
            }
            catch
            {
                Debug.WriteLine($"Raw Whisper output: {e.Data}");
            }
        }

        public void RequestTranscription(string audioFilePath, string speaker, bool isSelf, string translateMode = "auto")
        {
            if (!IsRunning || _writer == null)
            {
                Start();
                if (!IsRunning || _writer == null) return;
            }

            lock (_lock)
            {
                try
                {
                    var payload = new
                    {
                        cmd = "transcribe",
                        path = audioFilePath,
                        speaker = speaker,
                        is_self = isSelf,
                        translate_mode = translateMode
                    };

                    string json = JsonSerializer.Serialize(payload);
                    _writer.WriteLine(json);
                    _writer.Flush();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Send to whisper failed: {ex.Message}");
                }
            }
        }

        public void Dispose()
        {
            if (_process != null)
            {
                try
                {
                    if (IsRunning && _writer != null)
                    {
                        _writer.WriteLine("{\"cmd\":\"exit\"}");
                        _writer.Flush();
                    }
                    if (!_process.WaitForExit(1000))
                    {
                        _process.Kill();
                    }
                }
                catch { }
                finally
                {
                    _process.Dispose();
                    _process = null;
                }
            }
        }
    }
}
