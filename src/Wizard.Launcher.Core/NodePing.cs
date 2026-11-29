// layer: proxy | responsibility: TCP RTT to the VPN node, separate from the exit check time
using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace Wizard.Launcher;

// Пинг ноды: TCP-connect до server:port. Для Reality/TLS TCP-хендшейк — нижняя граница RTT,
// до первого байта TLS разница мала, а лишний TLS-хендшейк в проверку не нужен.
internal static class NodePing
{
    private const int Attempts = 3;
    private static readonly TimeSpan PerAttempt = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(120);

    // Достаёт адрес ноды из уже собранного sing-box outbound (endpoint для WireGuard).
    public static bool TryEndpoint(JsonObject outbound, out string host, out int port)
    {
        host = "";
        port = 0;
        var type = outbound["type"]?.GetValue<string>();
        if (string.Equals(type, "wireguard", StringComparison.OrdinalIgnoreCase))
        {
            if (outbound["peers"] is JsonArray peers && peers.Count > 0 && peers[0] is JsonObject peer)
            {
                host = peer["address"]?.GetValue<string>() ?? "";
                port = ReadInt(peer["port"]);
                return host.Length > 0 && port > 0;
            }

            return false;
        }

        host = outbound["server"]?.GetValue<string>() ?? "";
        port = ReadInt(outbound["server_port"]);
        return host.Length > 0 && port > 0;
    }

    // Медиана трёх попыток: одна потеря не превращает живой узел в «—».
    public static async Task<int?> MeasureAsync(string host, int port, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(host) || port is <= 0 or > 65535)
            return null;

        var samples = new List<double>();
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            if (ct.IsCancellationRequested)
                break;
            using var tcp = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(PerAttempt);
            var watch = Stopwatch.StartNew();
            try
            {
                await tcp.ConnectAsync(host, port, cts.Token);
                watch.Stop();
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException
                or ArgumentException)
            {
                // Попытка не удалась — остальные могут попасть.
            }

            if (attempt < Attempts && !ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(Gap, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        if (samples.Count == 0)
            return null;
        samples.Sort();
        // Округляем вверх до 1: 0 ms в UI выглядит как «не измерено».
        return Math.Max(1, (int)Math.Round(samples[samples.Count / 2]));
    }

    private static int ReadInt(JsonNode? node)
    {
        if (node is not JsonValue value)
            return 0;
        if (value.TryGetValue<int>(out var number))
            return number;
        return value.TryGetValue<string>(out var text) && int.TryParse(text, out var parsed) ? parsed : 0;
    }
}
