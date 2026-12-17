using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace SystemMonitorWidget
{
    public record Reading(
        double? CpuTempC,
        double? CpuLoadPct,
        double? CpuClockMHz,
        double? MemLoadPct,
        double? MemUsedGB,
        double? MemTotalGB);

    public sealed class HardwareReader : IDisposable
    {
        private readonly Computer _computer;

        public HardwareReader()
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsMemoryEnabled = true
            };
            _computer.Open();
        }

        public Reading Read()
        {
            var sensors = new List<ISensor>();
            foreach (var hw in _computer.Hardware)
                Collect(hw, sensors);

            // Temperatura: prioriza o pacote da CPU; senão, a maior entre os núcleos.
            double? temp = null;
            var temps = sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue).ToList();
            var pkg = temps.FirstOrDefault(s => s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
                                             || s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
                                             || s.Name.Contains("Tdie", StringComparison.OrdinalIgnoreCase));
            if (pkg != null) temp = pkg.Value;
            else if (temps.Count > 0) temp = temps.Max(s => s.Value);

            double? load = sensors.FirstOrDefault(s => s.SensorType == SensorType.Load
                && s.Name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase))?.Value;

            var clocks = sensors.Where(s => s.SensorType == SensorType.Clock
                && s.Name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase)
                && s.Value.HasValue).ToList();
            double? clock = clocks.Count > 0 ? clocks.Average(s => s.Value!.Value) : null;

            double? memLoad = sensors.FirstOrDefault(s => s.SensorType == SensorType.Load
                && s.Hardware.HardwareType == HardwareType.Memory
                && s.Name.Equals("Memory", StringComparison.OrdinalIgnoreCase))?.Value;
            double? used = sensors.FirstOrDefault(s => s.SensorType == SensorType.Data
                && s.Hardware.HardwareType == HardwareType.Memory
                && s.Name.Equals("Memory Used", StringComparison.OrdinalIgnoreCase))?.Value;
            double? avail = sensors.FirstOrDefault(s => s.SensorType == SensorType.Data
                && s.Hardware.HardwareType == HardwareType.Memory
                && s.Name.Equals("Memory Available", StringComparison.OrdinalIgnoreCase))?.Value;
            double? total = (used.HasValue && avail.HasValue) ? used + avail : null;

            return new Reading(temp, load, clock, memLoad, used, total);
        }

        private static void Collect(IHardware hw, List<ISensor> acc)
        {
            hw.Update();
            acc.AddRange(hw.Sensors);
            foreach (var sub in hw.SubHardware)
                Collect(sub, acc);
        }

        public void Dispose() => _computer.Close();
    }
}
