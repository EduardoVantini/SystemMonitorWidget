using System;
using System.Net.NetworkInformation;

namespace SystemMonitorWidget
{
    public static class SystemStatus
    {
        private static readonly (string Match, string Label)[] VpnAdapters =
        {
            ("Fortinet", "FortiClient"),
            ("TAP-Windows", "OpenVPN"),
            ("OpenVPN", "OpenVPN"),
            ("Wintun", "VPN")
        };

        public static string? ActiveVpn()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var (match, label) in VpnAdapters)
                        if (ni.Description.Contains(match, StringComparison.OrdinalIgnoreCase))
                            return label;
                }
            }
            catch { }
            return null;
        }

        public static bool IsWslRunning() => WslStartTime() != null;

        // Hora em que a VM do WSL subiu (processo vmmemWSL); null se o WSL está desligado.
        public static DateTime? WslStartTime()
        {
            var procs = System.Diagnostics.Process.GetProcessesByName("vmmemWSL");
            try
            {
                if (procs.Length == 0) return null;
                DateTime? earliest = null;
                foreach (var p in procs)
                {
                    try { if (earliest == null || p.StartTime < earliest) earliest = p.StartTime; }
                    catch { earliest ??= DateTime.MinValue; }
                }
                return earliest;
            }
            finally
            {
                foreach (var p in procs) p.Dispose();
            }
        }

        // Conta desde o último boot real; com a Inicialização Rápida, "Desligar" não zera, só "Reiniciar".
        public static TimeSpan Uptime => TimeSpan.FromMilliseconds(Environment.TickCount64);

        public static string Format(TimeSpan t) =>
            t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : $"{t.Hours}h {t.Minutes:00}min";
    }
}
