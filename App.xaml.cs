using System;
using System.Diagnostics;
using System.Drawing;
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

        private void OnStartup(object sender, System.Windows.StartupEventArgs e)
        {
            _mutex = new System.Threading.Mutex(true, "SystemMonitorWidget_SingleInstance", out bool isNew);
            if (!isNew) { Shutdown(); return; }

            _settings = Settings.Load();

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

            menu.Items.Add(_lockItem);
            menu.Items.Add(resetItem);
            menu.Items.Add(_startupItem);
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
