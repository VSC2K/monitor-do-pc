using System;
using System.Linq;
using LibreHardwareMonitor.Hardware;

internal sealed class RyzenTemperature : IDisposable
{
    private readonly Computer computer = new Computer { IsCpuEnabled = true };
    private IHardware cpu;

    public void Open()
    {
        computer.Open();
        cpu = computer.Hardware.FirstOrDefault(hardware =>
            hardware.HardwareType == HardwareType.Cpu &&
            hardware.Name.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    public double? Read(out string sensorName)
    {
        sensorName = null;
        if (cpu == null) return null;
        cpu.Update();
        foreach (string name in new[] { "Core (Tctl/Tdie)", "Core (Tdie)", "Package", "Core (Tctl)" })
        {
            var sensor = cpu.Sensors.FirstOrDefault(candidate =>
                candidate.SensorType == SensorType.Temperature && candidate.Name == name);
            if (sensor == null || !sensor.Value.HasValue) continue;
            float temperature = sensor.Value.Value;
            if (!(temperature > 0 && temperature < 130)) continue;
            sensorName = name;
            return temperature;
        }
        return null;
    }

    public void Dispose()
    {
        computer.Close();
    }
}
