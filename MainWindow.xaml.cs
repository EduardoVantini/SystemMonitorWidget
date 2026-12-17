using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SystemMonitorWidget
{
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

        private static Brush TempColor(double t) =>
            t < 70 ? Brushes.LightGreen : t < 85 ? Brushes.Gold : Brushes.OrangeRed;

        private static Brush LoadColor(double p) =>
            p < 70 ? Brushes.DeepSkyBlue : p < 90 ? Brushes.Gold : Brushes.OrangeRed;
    }

}
