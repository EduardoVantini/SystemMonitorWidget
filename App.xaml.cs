using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace SystemMonitorWidget
{
    public partial class App : System.Windows.Application
    {
        private const string TaskName = "SystemMonitorWidget";

        private Settings _settings = new Settings();
        private HardwareReader? _reader;
        private MainWindow? _window;
        private System.Windows.Forms.NotifyIcon? _tray;
        private System.Windows.Forms.ToolStripMenuItem? _lockItem;
        private System.Windows.Forms.ToolStripMenuItem? _startupItem;
        private DispatcherTimer? _timer;
        private System.Threading.Mutex? _mutex;

        private const int FluigStopTimeoutMs = 120000;
        private readonly ProcessMonitor _procMon = new();
        private readonly PeakLogger _peaks = new();
        private ProcessSnapshot? _lastSnap;
        private long _ticks;
        private bool _sampling;
        private DateTime _lastRestartWarn = DateTime.MinValue;
        private bool _fluigChecking;
        private FluigState? _lastFluigState;
        private BackupState? _lastBackupState;

        private void OnStartup(object sender, System.Windows.StartupEventArgs e)
        {
            _mutex = new System.Threading.Mutex(true, "SystemMonitorWidget_SingleInstance", out bool isNew);
            if (!isNew) { Shutdown(); return; }

            _settings = Settings.Load();
            _settings.Save();
            FluigMonitor.Configure(_settings);
            BackupMonitor.Configure(_settings);

            try { _reader = new HardwareReader(); }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Falha ao iniciar a leitura de hardware:\n" + ex.Message,
                    "SystemMonitorWidget");
                Shutdown();
                return;
            }

            _window = new MainWindow(_settings);
            _window.Show();

            BuildTray();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
            Tick();
        }

        private void Tick()
        {
            if (_reader == null || _window == null) return;
            Reading r;
            try { r = _reader.Read(); }
            catch { return; }

            _window.Update(r);
            UpdateTray(r);

            _ticks++;
            _peaks.Feed(r.CpuLoadPct, r.CpuTempC, _lastSnap);

            if (_ticks % 2 == 1) SampleProcesses();
            if (_ticks % 5 == 1) UpdateStatus();
            if (_ticks % 2 == 0) UpdateBackup();
        }

        private void SampleProcesses()
        {
            if (_sampling) return;
            _sampling = true;
            Task.Run(() => _procMon.Sample(5)).ContinueWith(t =>
            {
                _sampling = false;
                if (t.IsCompletedSuccessfully && _window != null)
                {
                    _lastSnap = t.Result;
                    _window.UpdateProcesses(t.Result);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void UpdateStatus()
        {
            if (_window == null) return;
            var uptime = SystemStatus.Uptime;
            bool restartDue = _settings.RestartWarnDays > 0 && uptime.TotalDays >= _settings.RestartWarnDays;
            _window.UpdateStatus(SystemStatus.ActiveVpn(), uptime, restartDue);
            CheckFluig();

            if (restartDue && _tray != null && DateTime.Now - _lastRestartWarn > TimeSpan.FromHours(24))
            {
                _lastRestartWarn = DateTime.Now;
                _tray.ShowBalloonTip(10000, "Hora de reiniciar",
                    $"O notebook está ligado há {(int)uptime.TotalDays} dias. Reiniciar libera memória e aplica atualizações.",
                    System.Windows.Forms.ToolTipIcon.Info);
            }
        }

        private void UpdateBackup()
        {
            if (_window == null) return;
            var s = BackupMonitor.Check();
            _window.UpdateBackup(s);

            if (_tray != null && _lastBackupState == BackupState.Running)
            {
                if (s.State == BackupState.Error)
                    _tray.ShowBalloonTip(8000, "Backup falhou", s.Message ?? "Veja o log do backup.", System.Windows.Forms.ToolTipIcon.Warning);
                else if (s.State == BackupState.Interrupted)
                    _tray.ShowBalloonTip(8000, "Backup interrompido", "O backup parou antes de terminar.", System.Windows.Forms.ToolTipIcon.Warning);
            }
            _lastBackupState = s.State;
        }

        private void RunBackupNow()
        {
            if (string.IsNullOrWhiteSpace(_settings.BackupTaskName)) return;
            RunHidden("schtasks.exe", $"/Run /TN \"{_settings.BackupTaskName}\"", 10000);
        }

        private void CheckFluig()
        {
            if (_fluigChecking) return;
            _fluigChecking = true;
            Task.Run(FluigMonitor.Check).ContinueWith(t =>
            {
                _fluigChecking = false;
                if (!t.IsCompletedSuccessfully || _window == null) return;

                var s = t.Result;
                _window.UpdateFluig(s);
                NotifyFluig(s);
                _lastFluigState = s.State;
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void NotifyFluig(FluigStatus s)
        {
            if (_tray == null || _lastFluigState != FluigState.Starting) return;

            if (s.State == FluigState.Up)
            {
                string tempo = s.StartedInSec.HasValue
                    ? $"Pronto para uso. Subiu em {FluigMonitor.FormatDuration(s.StartedInSec.Value)}."
                    : "Pronto para uso.";
                bool problems = s.StartedWithErrors || s.DbErrors > 0;
                string extra = s.DbErrors > 0
                    ? $" {s.DbErrors} erro(s) de conexão com o banco na subida — veja o log."
                    : s.StartedWithErrors ? " O WildFly subiu com erros — veja o log." : "";
                _tray.ShowBalloonTip(8000, problems ? "Fluig pronto (com erros)" : "Fluig pronto", tempo + extra,
                    problems ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info);
            }
            else if (s.State == FluigState.Stopped)
            {
                _tray.ShowBalloonTip(8000, "Fluig parou", "O Fluig parou durante a inicialização — veja o log.",
                    System.Windows.Forms.ToolTipIcon.Warning);
            }
        }

        private string WslTarget =>
            string.IsNullOrWhiteSpace(_settings.WslDistro) ? "" : $"-d {_settings.WslDistro} ";

        private void OpenFluigLog()
        {
            string cmd = string.IsNullOrWhiteSpace(_settings.FluigLogScript)
                ? $"tail -f {_settings.FluigLogPath}"
                : _settings.FluigLogScript;
            string wslArgs = $"{WslTarget}-- {cmd}";
            try { Process.Start(new ProcessStartInfo("wt.exe", $"wsl.exe {wslArgs}") { UseShellExecute = true }); }
            catch
            {
                try { Process.Start(new ProcessStartInfo("wsl.exe", wslArgs) { UseShellExecute = true }); }
                catch { }
            }
        }

        private static void OpenPeakLog()
        {
            if (!File.Exists(PeakLogger.LogPath))
            {
                System.Windows.MessageBox.Show("Nenhum pico registrado ainda.", "SystemMonitorWidget");
                return;
            }
            try { Process.Start(new ProcessStartInfo(PeakLogger.LogPath) { UseShellExecute = true }); }
            catch { }
        }

        private void ShutdownWsl()
        {
            string? script = _settings.FluigServiceScript;
            bool hasScript = !string.IsNullOrWhiteSpace(script);
            string question = hasScript
                ? "Os serviços do Fluig serão parados e o WSL será desligado (todas as distros, incluindo o MySQL).\n\nContinuar?"
                : "O WSL será desligado (todas as distros).\n\nNenhum script de parada do Fluig está configurado " +
                  "(FluigServiceScript no settings.json), então serviços em execução serão derrubados.\n\nContinuar?";

            var answer = System.Windows.MessageBox.Show(question,
                "SystemMonitorWidget", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
            if (answer != System.Windows.MessageBoxResult.Yes) return;

            string target = WslTarget;
            Task.Run(() =>
            {
                string msg;
                if (!hasScript)
                {
                    msg = "Sem script de parada configurado.";
                }
                else if (SystemStatus.IsWslRunning())
                {
                    int? code = RunHidden("wsl.exe", $"{target}-u root -- {script} stop", FluigStopTimeoutMs);
                    msg = code switch
                    {
                        null => "O script do Fluig não terminou em 2 min e foi interrompido.",
                        0 => "Serviços do Fluig parados.",
                        _ => $"O script do Fluig terminou com código {code}."
                    };
                }
                else
                {
                    msg = "O WSL já estava desligado.";
                }

                RunHidden("wsl.exe", "--shutdown", 30000);
                return msg + " WSL desligado.";
            }).ContinueWith(t =>
            {
                string text = t.IsCompletedSuccessfully ? t.Result : "Falha ao desligar o WSL.";
                _tray?.ShowBalloonTip(5000, "WSL", text, System.Windows.Forms.ToolTipIcon.Info);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Retorna o código de saída, ou null se estourou o tempo (o processo é encerrado).
        private static int? RunHidden(string file, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args) { CreateNoWindow = true, UseShellExecute = false };
                using var p = Process.Start(psi);
                if (p == null) return -1;
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(true); } catch { }
                    return null;
                }
                return p.ExitCode;
            }
            catch { return -1; }
        }

        private void BuildTray()
        {
            var menu = new System.Windows.Forms.ContextMenuStrip();

            _lockItem = new System.Windows.Forms.ToolStripMenuItem("Travar posição (mouse atravessa)")
            {
                Checked = _settings.Locked,
                CheckOnClick = true
            };
            _lockItem.CheckedChanged += (_, _) =>
            {
                _settings.Locked = _lockItem.Checked;
                _settings.Save();
                _window?.ApplyLock();
            };

            _startupItem = new System.Windows.Forms.ToolStripMenuItem("Iniciar com o Windows")
            {
                Checked = IsStartupEnabled(),
                CheckOnClick = true
            };
            _startupItem.CheckedChanged += (_, _) => SetStartup(_startupItem.Checked);

            var resetItem = new System.Windows.Forms.ToolStripMenuItem("Redefinir posição");
            resetItem.Click += (_, _) =>
            {
                _settings.Left = null;
                _settings.Top = null;
                _settings.Save();
                if (_window != null)
                {
                    var wa = System.Windows.SystemParameters.WorkArea;
                    _window.Left = wa.Right - _window.ActualWidth - 24;
                    _window.Top = wa.Top + 24;
                }
            };

            var exitItem = new System.Windows.Forms.ToolStripMenuItem("Sair");
            exitItem.Click += (_, _) => Shutdown();

            var logItem = new System.Windows.Forms.ToolStripMenuItem("Abrir log de picos");
            logItem.Click += (_, _) => OpenPeakLog();

            var fluigLogItem = new System.Windows.Forms.ToolStripMenuItem("Ver log do Fluig")
            {
                Enabled = _settings.FluigEnabled
            };
            fluigLogItem.Click += (_, _) => OpenFluigLog();

            var wslItem = new System.Windows.Forms.ToolStripMenuItem(
                string.IsNullOrWhiteSpace(_settings.FluigServiceScript) ? "Desligar WSL" : "Parar Fluig e desligar WSL");
            wslItem.Click += (_, _) => ShutdownWsl();

            menu.Items.Add(_lockItem);
            menu.Items.Add(resetItem);
            menu.Items.Add(_startupItem);
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            var backupItem = new System.Windows.Forms.ToolStripMenuItem("Rodar backup agora")
            {
                Enabled = !string.IsNullOrWhiteSpace(_settings.BackupStatusPath)
            };
            backupItem.Click += (_, _) => RunBackupNow();

            menu.Items.Add(logItem);
            menu.Items.Add(backupItem);
            menu.Items.Add(fluigLogItem);
            menu.Items.Add(wslItem);
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "SystemMonitorWidget",
                ContextMenuStrip = menu,
                Visible = true
            };
        }

        // Desenha a temperatura como número dentro do ícone da bandeja.
        private void UpdateTray(Reading r)
        {
            if (_tray == null) return;

            string label = r.CpuTempC.HasValue ? r.CpuTempC.Value.ToString("0") : "--";
            var color = !r.CpuTempC.HasValue ? Color.Gray
                : r.CpuTempC.Value < 70 ? Color.LimeGreen
                : r.CpuTempC.Value < 85 ? Color.Gold
                : Color.OrangeRed;

            using var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using var font = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(color);
                var size = g.MeasureString(label, font);
                g.DrawString(label, font, brush, (32 - size.Width) / 2, (32 - size.Height) / 2);
            }

            IntPtr h = bmp.GetHicon();
            var old = _tray.Icon;
            _tray.Icon = Icon.FromHandle(h);
            if (old != null && old != SystemIcons.Application) old.Dispose();
            NativeMethods.DestroyIcon(h);

            string temp = r.CpuTempC.HasValue ? $"{r.CpuTempC.Value:0} °C" : "n/d";
            string cpu = r.CpuLoadPct.HasValue ? $"{r.CpuLoadPct.Value:0}%" : "n/d";
            string mem = r.MemLoadPct.HasValue ? $"{r.MemLoadPct.Value:0}%" : "n/d";
            string text = $"CPU {temp} | Uso {cpu} | RAM {mem}";
            _tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        // Como o app exige administrador, o início automático usa o Agendador de Tarefas
        // (Run do registro não consegue iniciar apps elevados sem o prompt do UAC).
        private static bool IsStartupEnabled() => RunSchtasks($"/Query /TN \"{TaskName}\"") == 0;

        private static void SetStartup(bool enable)
        {
            if (enable)
            {
                string exe = Environment.ProcessPath ?? "";
                RunSchtasks($"/Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\"\" /SC ONLOGON /RL HIGHEST /F");
            }
            else
            {
                RunSchtasks($"/Delete /TN \"{TaskName}\" /F");
            }
        }

        private static int RunSchtasks(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi)!;
                p.WaitForExit(5000);
                return p.ExitCode;
            }
            catch { return -1; }
        }

        protected override void OnExit(System.Windows.ExitEventArgs e)
        {
            _timer?.Stop();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            _reader?.Dispose();
            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}
