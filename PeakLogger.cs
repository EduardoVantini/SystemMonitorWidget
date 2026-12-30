using System;
using System.IO;
using System.Linq;

namespace SystemMonitorWidget
{
    public sealed class PeakLogger
    {
        private const double Threshold = 90;
        private const int SustainSeconds = 5;
        private const long MaxBytes = 1024 * 1024;
        private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

        public static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SystemMonitorWidget", "picos.log");

        private int _highSeconds;
        private DateTime _lastLog = DateTime.MinValue;

        // Chamado a cada 1s com a leitura atual.
        public void Feed(double? cpu, double? temp, ProcessSnapshot? snap)
        {
            if (!cpu.HasValue || cpu.Value < Threshold)
            {
                _highSeconds = 0;
                return;
            }

            _highSeconds++;
            if (_highSeconds < SustainSeconds) return;
            if (DateTime.Now - _lastLog < Cooldown) return;
            _lastLog = DateTime.Now;

            string tempTxt = temp.HasValue ? $"{temp.Value:0} °C" : "temp n/d";
            string tops = snap == null || snap.TopCpu.Count == 0
                ? "(sem amostra de processos)"
                : string.Join(", ", snap.TopCpu.Take(5).Select(p => $"{p.Name} {p.Value:0}%"));

            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | CPU {cpu.Value:0}% ({_highSeconds}s acima de {Threshold:0}%) | {tempTxt} | {tops}";
            Write(line);
        }

        private static void Write(string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > MaxBytes)
                    File.Move(LogPath, Path.ChangeExtension(LogPath, ".old.log"), true);
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
            catch { }
        }
    }
}
