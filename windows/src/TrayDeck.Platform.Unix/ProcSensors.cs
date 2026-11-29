using TrayDeck.Core.Telemetry;

namespace TrayDeck.Platform.Unix;

/// <summary>Real Linux sensors from /proc (CPU, memory, network). Reports UNSUPPORTED when /proc is absent.</summary>
public sealed class ProcSensors : ISensorProvider
{
    public string Name => "procfs";
    public int IntervalMs => 1000;
    private (long idle, long total)? _cpu;
    private readonly CounterRate _rates = new();
    public Task<IReadOnlyList<SensorInfo>> DiscoverAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<SensorInfo>>(
    [
        new("cpu.usage.total", Name, "CPU", "CPU 전체 사용률", "percent", "%"),
        new("mem.load", Name, "RAM", "메모리 사용률", "percent", "%"),
        new("mem.used", Name, "RAM", "사용 메모리", "bytes", "B"),
        new("mem.total", Name, "RAM", "전체 메모리", "bytes", "B"),
        new("net.total.rx", Name, "네트워크", "수신 합계", "throughput", "B/s"),
        new("net.total.tx", Name, "네트워크", "송신 합계", "throughput", "B/s"),
        new("sys.uptime", Name, "시스템", "업타임", "duration", "s"),
    ]);

    public Task<IReadOnlyList<SensorReading>> ReadBatchAsync(CancellationToken ct)
    {
        var list = new List<SensorReading>();
        if (!File.Exists("/proc/stat")) return Task.FromResult<IReadOnlyList<SensorReading>>([new("cpu.usage.total", null, SensorStatus.UNSUPPORTED)]);
        var f = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(long.Parse).ToArray();
        long idle = f[3] + f[4], total = f.Sum();
        if (_cpu is { } p && total > p.total) list.Add(new("cpu.usage.total", 100.0 * (1 - (idle - p.idle) / (double)(total - p.total)), SensorStatus.OK));
        _cpu = (idle, total);
        var mem = File.ReadLines("/proc/meminfo").Select(l => l.Split(':')).ToDictionary(a => a[0], a => long.Parse(a[1].Trim().Split(' ')[0]) * 1024);
        long mt = mem["MemTotal"], ma = mem["MemAvailable"];
        list.Add(new("mem.total", mt, SensorStatus.OK)); list.Add(new("mem.used", mt - ma, SensorStatus.OK)); list.Add(new("mem.load", 100.0 * (mt - ma) / mt, SensorStatus.OK));
        long rx = 0, tx = 0;
        foreach (var l in File.ReadLines("/proc/net/dev").Skip(2))
        {
            var parts = l.Split(':'); if (parts[0].Trim() == "lo") continue;
            var n = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToArray();
            rx += n[0]; tx += n[8];
        }
        if (_rates.Rate("rx", rx) is { } r1) list.Add(new("net.total.rx", r1, SensorStatus.OK));
        if (_rates.Rate("tx", tx) is { } r2) list.Add(new("net.total.tx", r2, SensorStatus.OK));
        list.Add(new("sys.uptime", double.Parse(File.ReadAllText("/proc/uptime").Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture), SensorStatus.OK));
        return Task.FromResult<IReadOnlyList<SensorReading>>(list);
    }
    public ProviderHealth Health() => new(Name, File.Exists("/proc/stat"), null, 7, 0);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
