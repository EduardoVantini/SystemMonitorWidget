using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace SystemMonitorWidget
{
    public enum BackupState { Disabled, NeverRan, Running, Ok, Late, Error, Interrupted }

    public record BackupStatus(BackupState State, int Percent, int Done, int Total, DateTime? LastSuccess, DateTime? FinishedAt, string? Message);

    // Lê o status.json gravado pelo script de backup (backup-dev.ps1).
    public static class BackupMonitor
    {
        private static Settings _cfg = new();

        public static void Configure(Settings settings) => _cfg = settings;

        public static BackupStatus Check()
        {
            string? path = _cfg.BackupStatusPath;
            if (string.IsNullOrWhiteSpace(path)) return new(BackupState.Disabled, 0, 0, 0, null, null, null);
            if (!File.Exists(path)) return new(BackupState.NeverRan, 0, 0, 0, null, null, null);

            try
            {
                using var doc = JsonDocument.Parse(ReadShared(path));
                var r = doc.RootElement;

                string state = Str(r, "state") ?? "";
                int percent = Int(r, "percent");
                int done = Int(r, "done");
                int total = Int(r, "total");
                DateTime? lastSuccess = Date(r, "lastSuccess");
                DateTime? finishedAt = Date(r, "finishedAt");
                string? message = Str(r, "message");
                int pid = Int(r, "pid");

                switch (state)
                {
                    case "running":
                        bool alive = pid > 0 && IsAlive(pid);
                        return new(alive ? BackupState.Running : BackupState.Interrupted, percent, done, total, lastSuccess, finishedAt, message);
                    case "error":
                        return new(BackupState.Error, percent, done, total, lastSuccess, finishedAt, message);
                    default:
                        bool late = lastSuccess == null
                                    || DateTime.Now - lastSuccess.Value > TimeSpan.FromHours(_cfg.BackupLateHours);
                        return new(late ? BackupState.Late : BackupState.Ok, percent, done, total, lastSuccess, finishedAt, message);
                }
            }
            catch
            {
                return new(BackupState.NeverRan, 0, 0, 0, null, null, null);
            }
        }

        public static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "agora";
            if (d.TotalHours < 1) return $"há {(int)d.TotalMinutes} min";
            if (d.TotalDays < 1) return $"há {(int)d.TotalHours}h";
            return $"há {(int)d.TotalDays}d";
        }

        private static string ReadShared(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd();
        }

        private static bool IsAlive(int pid)
        {
            try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
            catch { return false; }
        }

        private static string? Str(JsonElement r, string name) =>
            r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static int Int(JsonElement r, string name) =>
            r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : 0;

        private static DateTime? Date(JsonElement r, string name) =>
            DateTime.TryParse(Str(r, name), out var d) ? d : null;
    }
}
