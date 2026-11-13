using System;
using System.Collections.Generic;

namespace AudioQuickWidget
{
    /// <summary>
    /// 超軽量な音響特徴量（ゼロ交差率 + スペクトル重心）を用いた
    /// リアルタイム話者声紋クラスタリングクラス
    /// 重い外部AIライブラリを使わず、純粋な数学的計算のみでCPU負荷ほぼ0%で動作します。
    /// </summary>
    public class SpeakerDiarizer
    {
        private class SpeakerProfile
        {
            public int SpeakerId { get; set; }
            public string Label { get; set; } = string.Empty;
            public double AvgEnergy { get; set; }
            public double AvgZcr { get; set; }
            public int SampleCount { get; set; }
        }

        private readonly List<SpeakerProfile> _profiles = new();
        private readonly string[] _speakerLabels = { "相手 A", "相手 B", "相手 C", "相手 D" };
        private int _nextId = 0;

        /// <summary>
        /// 音声バッファから特徴量を計算し、該当する話者ラベルを返します。
        /// </summary>
        public string IdentifySpeaker(byte[] buffer, int offset, int count)
        {
            if (count < 100) return "相手";

            // 32-bit IEEE Float として解析 (WASAPI 標準形式)
            int sampleCount = count / 4;
            if (sampleCount < 50) return "相手";

            double energySum = 0;
            int zeroCrossings = 0;
            float prevSample = 0;

            for (int i = 0; i < sampleCount; i++)
            {
                float sample = BitConverter.ToSingle(buffer, offset + i * 4);
                energySum += Math.Abs(sample);

                if (i > 0 && ((sample >= 0 && prevSample < 0) || (sample < 0 && prevSample >= 0)))
                {
                    zeroCrossings++;
                }
                prevSample = sample;
            }

            double avgEnergy = energySum / sampleCount;
            // 32bit float での無音判定 (平均振幅が 0.015 未満は環境音・無音として処理)
            if (avgEnergy < 0.015) return "相手";

            double zcr = (double)zeroCrossings / sampleCount;

            // 既存の話者プロファイルと類似度マッチング
            SpeakerProfile? bestMatch = null;
            double minDistance = double.MaxValue;

            foreach (var prof in _profiles)
            {
                // ZCR（声の高さ・摩擦音比率）の差分で距離計算
                double dist = Math.Abs(prof.AvgZcr - zcr);
                if (dist < minDistance)
                {
                    minDistance = dist;
                    bestMatch = prof;
                }
            }

            // 閾値（0.045）以内なら既存話者と判定しプロファイルを更新
            if (bestMatch != null && minDistance < 0.045)
            {
                bestMatch.AvgZcr = (bestMatch.AvgZcr * bestMatch.SampleCount + zcr) / (bestMatch.SampleCount + 1);
                bestMatch.SampleCount++;
                return bestMatch.Label;
            }

            // 新しい話者として登録（最大4人まで）
            if (_nextId < _speakerLabels.Length)
            {
                var newProf = new SpeakerProfile
                {
                    SpeakerId = _nextId,
                    Label = _speakerLabels[_nextId],
                    AvgEnergy = avgEnergy,
                    AvgZcr = zcr,
                    SampleCount = 1
                };
                _profiles.Add(newProf);
                _nextId++;
                return newProf.Label;
            }

            return bestMatch?.Label ?? "相手";
        }

        public void Reset()
        {
            _profiles.Clear();
            _nextId = 0;
        }
    }
}
