using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SystemMonitorWidget
{
    public class Settings
    {
        public double? Left { get; set; }
        public double? Top { get; set; }
        public bool Locked { get; set; } = true;

        public int RestartWarnDays { get; set; } = 7;

        // Monitoramento do Fluig local no WSL. Sem WslDistro, o recurso fica desligado.
        public string? WslDistro { get; set; }
        public string FluigLogPath { get; set; } = "/opt/fluig/inst/appserver/domain/servers/fluig1/log/server.log";
        public int FluigHttpPort { get; set; } = 8080;
        public string? FluigServiceScript { get; set; }
        public string? FluigLogScript { get; set; }

        // Status do backup gravado pelo backup-dev.ps1. Vazio/null esconde a linha do backup.
        public string? BackupStatusPath { get; set; } = @"C:\Dev\_backup\status.json";
        public string BackupTaskName { get; set; } = "BackupDev";
        public int BackupLateHours { get; set; } = 30;

        [JsonIgnore]
        public bool FluigEnabled => !string.IsNullOrWhiteSpace(WslDistro);

        public static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SystemMonitorWidget", "settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOptions) ?? new Settings();
            }
            catch { }
            return new Settings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
            }
            catch { }
        }
    }
}
