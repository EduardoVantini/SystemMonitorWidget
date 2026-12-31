using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SystemMonitorWidget
{
    public record ProcRow(string Name, string Text);

    public partial class MainWindow : Window
    {
        private readonly Settings _settings;
        private IntPtr _hwnd;

        public MainWindow(Settings settings)
        {
            _settings = settings;
            InitializeComponent();
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            MouseLeftButtonDown += (_, e) =>
            {
                if (!_settings.Locked && e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                    _settings.Left = Left;
                    _settings.Top = Top;
                    _settings.Save();
                }
            };
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);

            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);

            ApplyLock();
            SendToBottom();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_settings.Left.HasValue && _settings.Top.HasValue)
            {
                Left = _settings.Left.Value;
                Top = _settings.Top.Value;
            }
            else
            {
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - ActualWidth - 24;
                Top = wa.Top + 24;
            }
            SendToBottom();
        }

        // Mantém a janela sempre no fundo da pilha (acima só do papel de parede).
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING)
            {
                var pos = System.Runtime.InteropServices.Marshal.PtrToStructure<NativeMethods.WINDOWPOS>(lParam);
                pos.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                pos.flags &= ~NativeMethods.SWP_NOZORDER;
                System.Runtime.InteropServices.Marshal.StructureToPtr(pos, lParam, false);
            }
            return IntPtr.Zero;
        }

        public void SendToBottom()
        {
            if (_hwnd == IntPtr.Zero) return;
            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        // Travado = o mouse atravessa o widget (clica nos ícones do desktop normalmente).
        public void ApplyLock()
        {
            if (_hwnd == IntPtr.Zero) return;
            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            ex = _settings.Locked ? (ex | NativeMethods.WS_EX_TRANSPARENT) : (ex & ~NativeMethods.WS_EX_TRANSPARENT);
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);
        }

        public void Update(Reading r)
        {
            if (r.CpuTempC.HasValue)
            {
                TxtTemp.Text = $"{r.CpuTempC.Value:0} °C";
                BarTemp.Value = r.CpuTempC.Value;
                var c = TempColor(r.CpuTempC.Value);
                TxtTemp.Foreground = c;
                BarTemp.Foreground = c;
            }
            else
            {
                TxtTemp.Text = "n/d";
                BarTemp.Value = 0;
            }

            if (r.CpuLoadPct.HasValue)
            {
                TxtCpu.Text = $"{r.CpuLoadPct.Value:0} %";
                BarCpu.Value = r.CpuLoadPct.Value;
                var c = LoadColor(r.CpuLoadPct.Value);
                BarCpu.Foreground = c;
            }

            if (r.MemLoadPct.HasValue)
            {
                TxtMem.Text = $"{r.MemLoadPct.Value:0} %";
                BarMem.Value = r.MemLoadPct.Value;
                BarMem.Foreground = LoadColor(r.MemLoadPct.Value);
            }

            string clock = r.CpuClockMHz.HasValue ? $"{r.CpuClockMHz.Value / 1000:0.00} GHz" : "";
            string mem = (r.MemUsedGB.HasValue && r.MemTotalGB.HasValue)
                ? $"{r.MemUsedGB.Value:0.0} / {r.MemTotalGB.Value:0.0} GB" : "";
            TxtDetail.Text = string.Join("  •  ", new[] { mem, clock }.Where(s => s.Length > 0));
        }

        public void UpdateProcesses(ProcessSnapshot s)
        {
            ListCpu.ItemsSource = s.TopCpu.Take(3)
                .Select(p => new ProcRow(p.Name, $"{p.Value:0.0}%")).ToList();
            ListMem.ItemsSource = s.TopMem.Take(3)
                .Select(p => new ProcRow(p.Name, FormatBytes(p.Value))).ToList();
            TxtWsl.Text = s.WslMemGB.HasValue ? $"WSL {s.WslMemGB.Value:0.0} GB" : "WSL desligado";
        }

        public void UpdateStatus(string? vpn, TimeSpan uptime, bool restartDue)
        {
            DotVpn.Fill = vpn != null ? Brushes.LightGreen : Brushes.Gray;
            TxtVpn.Text = vpn != null ? $"VPN {vpn}" : "VPN desconectada";
            TxtUptime.Text = $"Ligado há {SystemStatus.Format(uptime)}" + (restartDue ? " — hora de reiniciar" : "");
            TxtUptime.Foreground = restartDue ? Brushes.Gold : Brushes.White;
            TxtUptime.Opacity = restartDue ? 1 : 0.6;
        }

        public void UpdateFluig(FluigStatus s)
        {
            FluigRow.Visibility = s.State == FluigState.Disabled ? Visibility.Collapsed : Visibility.Visible;
            if (s.State == FluigState.Disabled) return;

            bool problems = s.StartedWithErrors || s.DbErrors > 0;
            (Brush dot, string text) = s.State switch
            {
                FluigState.Up when problems => (Brushes.OrangeRed, "Fluig pronto (com erros)"),
                FluigState.Up => (Brushes.LightGreen,
                    s.StartedInSec.HasValue ? $"Fluig pronto (subiu em {FluigMonitor.FormatDuration(s.StartedInSec.Value)})" : "Fluig pronto"),
                FluigState.Starting => (problems ? Brushes.OrangeRed : Brushes.Gold,
                    s.Step != null ? $"Fluig iniciando… ({s.Step})" : "Fluig iniciando…"),
                _ => (Brushes.Gray, "Fluig parado")
            };
            DotFluig.Fill = dot;
            TxtFluig.Text = text;
        }

        public void UpdateBackup(BackupStatus s)
        {
            BackupRow.Visibility = s.State == BackupState.Disabled ? Visibility.Collapsed : Visibility.Visible;
            BarBackup.Visibility = s.State == BackupState.Running ? Visibility.Visible : Visibility.Collapsed;
            if (s.State == BackupState.Disabled) return;

            string last = s.LastSuccess.HasValue ? BackupMonitor.Ago(s.LastSuccess.Value) : "nunca";
            (Brush dot, string text) = s.State switch
            {
                BackupState.Running when s.Total > 0 => (Brushes.Gold, $"Backup {s.Percent}% ({s.Done}/{s.Total})"),
                BackupState.Running => (Brushes.Gold, "Backup preparando…"),
                BackupState.Ok => (Brushes.LightGreen, $"Backup ok {last}"),
                BackupState.Late => (Brushes.Gold, $"Backup atrasado (último {last})"),
                BackupState.Error => (Brushes.OrangeRed, "Backup falhou" + (s.FinishedAt.HasValue ? $" {BackupMonitor.Ago(s.FinishedAt.Value)}" : "")),
                BackupState.Interrupted => (Brushes.OrangeRed, $"Backup interrompido (último ok {last})"),
                _ => (Brushes.Gray, "Backup ainda não rodou")
            };
            DotBackup.Fill = dot;
            TxtBackup.Text = text;
            BarBackup.Value = s.Percent;
        }

        private static string FormatBytes(double bytes) =>
            bytes >= 1024d * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.0} GB" : $"{bytes / (1024d * 1024):0} MB";

        private static Brush TempColor(double t) =>
            t < 70 ? Brushes.LightGreen : t < 85 ? Brushes.Gold : Brushes.OrangeRed;

        private static Brush LoadColor(double p) =>
            p < 70 ? Brushes.DeepSkyBlue : p < 90 ? Brushes.Gold : Brushes.OrangeRed;
    }

}
