using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

internal static class MonitorPc
{
    private static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly string LogFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"CPUID\HWMonitor\logs");
    private static byte[] snapshot;
    private static bool gpuReady;
    private static IntPtr gpu;
    private static string cpuName, gpuName;
    private static long previousIdle, previousTotal;
    private static string logPath;
    private static int packageColumn = -1;
#if RYZEN_SENSOR
    private static RyzenTemperature ryzen;
#endif

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus memory);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlInit_v2();
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlShutdown();
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization usage);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out GpuMemory memory);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temperature);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint capacity);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Size, Load;
        public ulong Total, Available, PageTotal, PageAvailable, VirtualTotal, VirtualAvailable, Extended;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GpuMemory { public ulong Total, Free, Used; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, WorkArea; public uint Flags; }

    [STAThread]
    private static int Main(string[] args)
    {
        bool probe = args.Contains("--probe");
        bool localhost = args.Contains("--local");
        string configuredLogs = Environment.GetEnvironmentVariable("HWMONITOR_LOG_DIR");
        if (!String.IsNullOrWhiteSpace(configuredLogs)) cpuLogs = configuredLogs;
        Console.OutputEncoding = Encoding.UTF8;
        try { gpuReady = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out gpu) == 0; }
        catch (DllNotFoundException) {}
        catch (EntryPointNotFoundException) {}

        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                string name = key == null ? null : key.GetValue("ProcessorNameString") as string;
                cpuName = name == null ? null : name.Trim();
            }
            if (gpuReady)
            {
                var name = new StringBuilder(96);
                if (nvmlDeviceGetName(gpu, name, (uint)name.Capacity) == 0) gpuName = name.ToString();
            }
#if RYZEN_SENSOR
            OpenRyzen();
#endif
            ReadCpu();
            if (probe)
            {
                Thread.Sleep(1000);
                Sample();
                Console.WriteLine(Encoding.UTF8.GetString(snapshot));
                using (var process = Process.GetCurrentProcess())
                    Console.Error.WriteLine("RAM do coletor: {0:F1} MiB", process.WorkingSet64 / 1048576.0);
                return 0;
            }
            return Serve(localhost);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
        finally
        {
#if RYZEN_SENSOR
            if (ryzen != null) ryzen.Dispose();
#endif
            if (gpuReady) nvmlShutdown();
        }
    }

    private static string cpuLogs = LogFolder;

    private static int Serve(bool localhost)
    {
        byte[] page = File.ReadAllBytes(Path.Combine(Folder, @"dist\index.html"));
        var listener = new TcpListener(localhost ? IPAddress.Loopback : IPAddress.Any, 8765);
        try
        {
            var addresses = NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                .Select(adapter => adapter.GetIPProperties())
                .Where(properties => properties.GatewayAddresses.Any(gateway =>
                    gateway.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !gateway.Address.Equals(IPAddress.Any)))
                .SelectMany(properties => properties.UnicastAddresses)
                .Select(unicast => unicast.Address)
                .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                .Distinct().ToArray();
            listener.Start();
            Console.WriteLine("http://127.0.0.1:8765/");
            if (!localhost)
                foreach (var ip in addresses) Console.WriteLine("http://" + ip + ":8765/");
            Console.WriteLine("Ctrl+C para encerrar.");
            var sampleThread = new Thread(() =>
            {
                while (true)
                {
                    Sample();
                    Thread.Sleep(1000);
                }
            });
            sampleThread.IsBackground = true;
            sampleThread.Start();
            var slots = new SemaphoreSlim(8);
            while (true)
            {
                var client = listener.AcceptTcpClient();
                if (!slots.Wait(0)) { client.Dispose(); continue; }
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Respond(client, page); }
                    finally { slots.Release(); }
                });
            }
        }
        finally { listener.Stop(); }
    }

    private static void Respond(TcpClient client, byte[] page)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = client.SendTimeout = 2000;
                var stream = client.GetStream();
                var request = new byte[8192];
                int length = 0, headerEnd = -1;
                Stopwatch elapsed = Stopwatch.StartNew();
                while (length < request.Length && elapsed.ElapsedMilliseconds < 2500)
                {
                    int count = stream.Read(request, length, request.Length - length);
                    if (count == 0) return;
                    int begin = Math.Max(0, length - 3);
                    length += count;
                    for (int i = begin; i + 3 < length; i++)
                        if (request[i] == 13 && request[i+1] == 10 &&
                            request[i+2] == 13 && request[i+3] == 10) { headerEnd = i; break; }
                    if (headerEnd >= 0) break;
                }
                if (headerEnd < 0) return;
                int lineEnd = Array.IndexOf(request, (byte)13, 0, headerEnd + 1);
                if (lineEnd < 0) return;
                string[] line = Encoding.ASCII.GetString(request, 0, lineEnd).Split(' ');
                if (line.Length != 3) return;
                string status = "200 OK";
                string type = "text/plain";
                byte[] body = new byte[0];
                if (line[0] != "GET") status = "405 Method Not Allowed";
                else if (line[1] == "/") { type = "text/html"; body = page; }
                else if (line[1] == "/api/metrics")
                {
                    type = "application/json";
                    body = Volatile.Read(ref snapshot);
                    if (body == null) { status = "503 Service Unavailable"; body = new byte[0]; }
                }
                else status = "404 Not Found";
                var header = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type +
                    "; charset=utf-8\r\nContent-Length: " + body.Length +
                    "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
                stream.Write(header, 0, header.Length);
                stream.Write(body, 0, body.Length);
            }
            catch (IOException) {}
            catch (SocketException) {}
        }
    }

    private static double? ReadCpu()
    {
        long idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) return null;
        long total = kernel + user;
        long elapsed = total - previousTotal;
        double? load = previousTotal != 0 && elapsed > 0
            ? (double?)Math.Max(0, Math.Min(100, 100.0 * (1 - (double)(idle - previousIdle) / elapsed)))
            : null;
        previousIdle = idle;
        previousTotal = total;
        return load;
    }

    private static void Sample()
    {
        var ram = new MemoryStatus { Size = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        bool ramOk = GlobalMemoryStatusEx(ref ram);
        Utilization use = new Utilization();
        GpuMemory memory = new GpuMemory();
        uint temperature = 0;
        bool gpuUse = gpuReady && nvmlDeviceGetUtilizationRates(gpu, out use) == 0;
        bool gpuMemory = gpuReady && nvmlDeviceGetMemoryInfo(gpu, out memory) == 0 && memory.Total > 0;
        bool gpuTemp = gpuReady && nvmlDeviceGetTemperature(gpu, 0, out temperature) == 0;
        string sensorName;
        double? cpuTemp = ReadCpuTemperature(out sensorName);
        var data = "{\"cpu\":" + Number(ReadCpu()) +
            ",\"cpuName\":" + JsonText(cpuName) +
            ",\"gpuName\":" + JsonText(gpuName) +
            ",\"cpuTemp\":" + Number(cpuTemp) +
            ",\"cpuTempSensor\":" + JsonText(sensorName) +
            ",\"gpu\":" + Number(gpuUse ? (double?)use.Gpu : null) +
            ",\"gpuTemp\":" + Number(gpuTemp ? (double?)temperature : null) +
            ",\"ram\":" + Number(ramOk && ram.Total > 0 ? (double?)(100.0 * (ram.Total - ram.Available) / ram.Total) : null) +
            ",\"ramUsed\":" + Number(ramOk ? (double?)((ram.Total - ram.Available) / 1073741824.0) : null) +
            ",\"ramTotal\":" + Number(ramOk ? (double?)(ram.Total / 1073741824.0) : null) +
            ",\"vram\":" + Number(gpuMemory ? (double?)(100.0 * memory.Used / memory.Total) : null) +
            ",\"vramUsed\":" + Number(gpuMemory ? (double?)(memory.Used / 1073741824.0) : null) +
            ",\"vramTotal\":" + Number(gpuMemory ? (double?)(memory.Total / 1073741824.0) : null) +
            ",\"game\":" + JsonText(ForegroundGame()) + "}";
        Volatile.Write(ref snapshot, Encoding.UTF8.GetBytes(data));
    }

    private static string Number(double? value)
    {
        return value.HasValue ? value.Value.ToString("0.###", CultureInfo.InvariantCulture) : "null";
    }

    private static string JsonText(string value)
    {
        if (String.IsNullOrEmpty(value)) return "null";
        var result = new StringBuilder(value.Length + 2).Append('"');
        foreach (char ch in value)
        {
            if (ch < 32) result.Append("\\u").Append(((int)ch).ToString("x4"));
            else
            {
                if (ch == '"' || ch == '\\') result.Append('\\');
                result.Append(ch);
            }
        }
        return result.Append('"').ToString();
    }

    private static double? ReadPackage()
    {
        try
        {
            if (!Directory.Exists(cpuLogs)) return null;
            var latest = new DirectoryInfo(cpuLogs).EnumerateFiles("*.csv")
                .OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault();
            if (latest == null || DateTime.UtcNow - latest.LastWriteTimeUtc > TimeSpan.FromSeconds(12)) return null;

            using (var stream = new FileStream(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (logPath != latest.FullName || packageColumn < 0)
                {
                    using (var reader = new StreamReader(stream, Encoding.GetEncoding(1252), true, 1024, true))
                    {
                        string[] devices = CsvHeader(reader.ReadLine());
                        string[] sensors = CsvHeader(reader.ReadLine());
                        logPath = latest.FullName;
                        packageColumn = Enumerable.Range(0, Math.Min(devices.Length, sensors.Length))
                            .Where(i => devices[i].IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                sensors[i].StartsWith("Package Temperature", StringComparison.OrdinalIgnoreCase))
                            .DefaultIfEmpty(-1).First();
                    }
                }
                if (packageColumn < 0) return null;

                stream.Position = Math.Max(0, stream.Length - 16384);
                using (var reader = new StreamReader(stream, Encoding.GetEncoding(1252)))
                {
                    string tail = reader.ReadToEnd();
                    int end = tail.LastIndexOf('\n');
                    if (end < 1) return null;
                    int start = tail.LastIndexOf('\n', end - 1);
                    string[] cells = tail.Substring(start + 1, end - start - 1).TrimEnd('\r').Split(',');
                    double value;
                    if (packageColumn < cells.Length &&
                        Double.TryParse(cells[packageColumn], NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                        value > 0 && value < 130) return value;
                }
            }
        }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
        return null;
    }

#if RYZEN_SENSOR
    private static void OpenRyzen()
    {
        try
        {
            ryzen = new RyzenTemperature();
            ryzen.Open();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Sensor do Ryzen: " + error.GetBaseException().Message);
            if (ryzen != null) ryzen.Dispose();
            ryzen = null;
        }
    }
#endif

    private static double? ReadCpuTemperature(out string sensorName)
    {
#if RYZEN_SENSOR
        if (ryzen != null)
        {
            try
            {
                double? direct = ryzen.Read(out sensorName);
                if (direct.HasValue) return direct;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Sensor do Ryzen: " + error.GetBaseException().Message);
                ryzen.Dispose();
                ryzen = null;
            }
        }
#endif
        double? logged = ReadPackage();
        sensorName = logged.HasValue ? "Package" : null;
        return logged;
    }

    private static string[] CsvHeader(string line)
    {
        if (line == null) return new string[0];
        return System.Text.RegularExpressions.Regex.Matches(line, "(?:^|,)(?:\"((?:[^\"]|\"\")*)\"|([^,]*))")
            .Cast<System.Text.RegularExpressions.Match>()
            .Select(match => match.Groups[1].Success ? match.Groups[1].Value.Replace("\"\"", "\"") : match.Groups[2].Value)
            .ToArray();
    }

    private static string ForegroundGame()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero) return null;
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        var title = new StringBuilder(256);
        if (GetWindowText(window, title, title.Capacity) == 0) return null;
        try
        {
            using (var process = Process.GetProcessById((int)pid))
            {
                string name = process.ProcessName;
                if (new[] { "explorer", "steam", "steamwebhelper", "EpicGamesLauncher", "RiotClientServices",
                    "chrome", "msedge", "firefox", "brave", "opera", "Discord", "Code", "ApplicationFrameHost",
                    "WindowsTerminal", "Taskmgr", "HWMonitor", "Codex" }
                    .Contains(name, StringComparer.OrdinalIgnoreCase)) return null;

                string path = "";
                try { path = process.MainModule.FileName; }
                catch (System.ComponentModel.Win32Exception) {}
                if (path.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf(@"\Epic Games\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf(@"\Riot Games\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf(@"\XboxGames\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    IsFullscreen(window)) return title.ToString().Trim();
            }
        }
        catch (ArgumentException) {}
        catch (InvalidOperationException) {}
        catch (System.ComponentModel.Win32Exception) {}
        return null;
    }

    private static bool IsFullscreen(IntPtr window)
    {
        Rect rect;
        var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        return GetWindowRect(window, out rect) && GetMonitorInfo(MonitorFromWindow(window, 2), ref info) &&
            Math.Abs(rect.Left - info.Monitor.Left) <= 2 && Math.Abs(rect.Top - info.Monitor.Top) <= 2 &&
            Math.Abs(rect.Right - info.Monitor.Right) <= 2 && Math.Abs(rect.Bottom - info.Monitor.Bottom) <= 2;
    }
}
