using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace SystemMonitorWidget
{
    public enum FluigState { Disabled, WslOff, Stopped, Starting, Up }

    public record FluigStatus(FluigState State, double? StartedInSec, bool StartedWithErrors, int DbErrors, string? Step);

    public static class FluigMonitor
    {
        private static Settings _cfg = new();

        public static void Configure(Settings settings) => _cfg = settings;

        private static string LogPath =>
            $@"\\wsl.localhost\{_cfg.WslDistro}{_cfg.FluigLogPath.Replace('/', '\\')}";

        private const int TailBytes = 512 * 1024;
        private static readonly TimeSpan BootGrace = TimeSpan.FromMinutes(10);

        // WFLYSRV0049 = WildFly iniciando, 0025/0026 = WildFly no ar (sem/com erros), 0050 = parado.
        // "Fluig is up and running" = FluigStartupBean terminou: Fluig pronto para uso.
        private const string ReadyText = "Fluig is up and running";
        private static readonly Regex Marker = new(@"WFLYSRV00(25|26|49|50)|" + ReadyText, RegexOptions.Compiled);
        private static readonly Regex Waiting = new(@"== Waiting for (.+?)\s*\.?\s*==", RegexOptions.Compiled);
        private static readonly string[] DbErrorPatterns =
        {
            "Unable to get managed connection",
            "Communications link failure",
            "Could not obtain connection",
            "Public Key Retrieval is not allowed"
        };

        private static double? _lastStartedIn;

        public static FluigStatus Check()
        {
            if (!_cfg.FluigEnabled) return new(FluigState.Disabled, null, false, 0, null);

            var wslStart = SystemStatus.WslStartTime();
            if (wslStart == null) return new(FluigState.WslOff, null, false, 0, null);

            bool portOpen = IsPortOpen(_cfg.FluigHttpPort);
            string[]? lines = ReadTailLines();
            if (lines == null) return new(portOpen ? FluigState.Up : FluigState.Stopped, _lastStartedIn, false, 0, null);

            int idx = -1;
            string code = "";
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                var m = Marker.Match(lines[i]);
                if (!m.Success) continue;
                idx = i;
                code = m.Groups[1].Success ? m.Groups[1].Value : "ready";
                break;
            }

            if (idx < 0)
            {
                // Log muito volumoso: o início saiu da janela lida, mas o FluigStartupBean ainda avisa que está subindo.
                if (lines.Any(l => l.Contains("Fluig is starting")))
                    return new(FluigState.Starting, null, false, 0, LastStep(lines, 0));
                return new(portOpen ? FluigState.Up : FluigState.Stopped, _lastStartedIn, false, 0, null);
            }

            // Marcador anterior ao boot do WSL: os serviços ainda não chegaram a logar o início.
            var markerTime = ParseTime(lines[idx]);
            if (markerTime.HasValue && markerTime.Value < wslStart.Value)
            {
                bool waiting = DateTime.Now - wslStart.Value < BootGrace;
                return new(waiting ? FluigState.Starting : FluigState.Stopped, null, false, 0, null);
            }

            if (code == "50") return new(FluigState.Stopped, null, false, 0, null);

            int startIdx = -1;
            for (int i = idx; i >= 0; i--)
                if (lines[i].Contains("WFLYSRV0049")) { startIdx = i; break; }

            int from = Math.Max(startIdx, 0);
            bool withErrors = lines.Skip(from).Any(l => l.Contains("WFLYSRV0026"));
            int dbErrors = CountDbErrors(lines, from);

            if (code == "ready")
            {
                double? secs = _lastStartedIn;
                if (startIdx >= 0)
                {
                    var t0 = ParseTime(lines[startIdx]);
                    var t1 = ParseTime(lines[idx]);
                    if (t0.HasValue && t1.HasValue) secs = (t1.Value - t0.Value).TotalSeconds;
                }
                _lastStartedIn = secs;
                return new(portOpen ? FluigState.Up : FluigState.Stopped, secs, withErrors, dbErrors, null);
            }

            // 0049, 0025 ou 0026: WildFly subindo ou no ar, Fluig ainda inicializando.
            return new(FluigState.Starting, null, withErrors, dbErrors, LastStep(lines, idx));
        }

        private static string? LastStep(string[] lines, int after)
        {
            for (int i = lines.Length - 1; i > after; i--)
            {
                var w = Waiting.Match(lines[i]);
                if (w.Success) return w.Groups[1].Value.Trim();
            }
            return null;
        }

        public static string FormatDuration(double secs) =>
            secs >= 60 ? $"{(int)(secs / 60)}min {(int)(secs % 60):00}s" : $"{secs:0}s";

        private static int CountDbErrors(string[] lines, int from) =>
            lines.Skip(from)
                 .Count(l => (l.Contains(" ERROR ") || l.Contains(" WARN "))
                          && DbErrorPatterns.Any(p => l.Contains(p, StringComparison.OrdinalIgnoreCase)));

        private static DateTime? ParseTime(string line)
        {
            if (line.Length < 23) return null;
            return DateTime.TryParseExact(line.Substring(0, 23), "yyyy-MM-dd HH:mm:ss,fff",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t) ? t : null;
        }

        private static string[]? ReadTailLines()
        {
            try
            {
                using var fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long start = Math.Max(0, fs.Length - TailBytes);
                fs.Seek(start, SeekOrigin.Begin);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                return sr.ReadToEnd().Split('\n');
            }
            catch { return null; }
        }

        private static bool IsPortOpen(int port)
        {
            try
            {
                using var client = new TcpClient();
                var task = client.ConnectAsync("127.0.0.1", port);
                return task.Wait(400) && client.Connected;
            }
            catch { return false; }
        }
    }
}
