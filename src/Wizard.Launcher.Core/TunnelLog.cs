// layer: proxy | responsibility: per-tunnel stderr tail (memory) and the relay.log sink
namespace Wizard.Launcher;

// Хвост лога одного туннеля: последние N строк держим в памяти, чтобы приложить
// их к ошибке старта/проверки//info. Файл relay.log пишется всегда — он переживает сессию.
public sealed class TunnelLogBuffer
{
    public const int DefaultLimit = 50;
    private readonly Queue<string> _lines = new();
    private readonly object _gate = new();

    public int Limit { get; init; } = DefaultLimit;

    public void Add(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;
        var clean = SecretMask.Line(line.Trim());
        lock (_gate)
        {
            _lines.Enqueue(clean);
            while (_lines.Count > Limit)
                _lines.Dequeue();
        }
    }

    public bool IsEmpty
    {
        get
        {
            lock (_gate)
                return _lines.Count == 0;
        }
    }

    public IReadOnlyList<string> Lines(int max = DefaultLimit)
    {
        lock (_gate)
        {
            if (_lines.Count == 0)
                return [];
            var skip = Math.Max(0, _lines.Count - Math.Max(1, max));
            return _lines.Skip(skip).ToArray();
        }
    }

    public string Text(int max = DefaultLimit) => string.Join("\n", Lines(max));

    // Короткий хвост для Message: одна строка, чтобы не растянуть тост/карточку.
    // Строку «sing-box готов» не считаем причиной, если есть настоящие ошибки.
    public string Short(int maxLines = 5, int maxChars = 300)
    {
        var all = Lines(maxLines * 4).ToList();
        var meaningful = all.Where(line => !line.Contains("готов", StringComparison.Ordinal)).ToList();
        if (meaningful.Count == 0)
            return "";
        var text = string.Join(" · ", meaningful.TakeLast(maxLines));
        return text.Length <= maxChars ? text : text[^maxChars..];
    }
}

// Один файл relay.log на все туннели; строки помечены профилем и портом.
internal static class TunnelLogFile
{
    public const string FileName = "relay.log";

    // Тестовый шов: не писать в реальный %LOCALAPPDATA%.
    internal static string? DirectoryOverride;

    public static string PathFor(string dataDirectory)
    {
        var root = DirectoryOverride;
        if (!string.IsNullOrWhiteSpace(root))
            return Path.Combine(root, FileName);
        return Path.Combine(dataDirectory, "logs", FileName);
    }

    public static void Append(string dataDirectory, Guid profileId, int port, string line)
    {
        try
        {
            var path = PathFor(dataDirectory);
            LogFile.Append(path,
                $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [profile:{profileId:N} port:{port}] {SecretMask.Line(line)}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Диагностика не должна ронять туннель.
        }
    }

    // Последние строки конкретного профиля: их отдаёт /v1/profiles/{id}/log.
    public static IReadOnlyList<string> ReadFor(string dataDirectory, Guid profileId, int max = 50)
    {
        try
        {
            var path = PathFor(dataDirectory);
            if (!File.Exists(path))
                return [];
            var marker = $"profile:{profileId:N}";
            var lines = new Queue<string>();
            foreach (var line in File.ReadLines(path))
            {
                if (!line.Contains(marker, StringComparison.OrdinalIgnoreCase))
                    continue;
                lines.Enqueue(line);
                while (lines.Count > max)
                    lines.Dequeue();
            }

            return lines.ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }
}

// Добавляет хвост лога туннеля к ApiException (и отдаёт полный хвост отдельным полем Detail).
internal static class TunnelErrors
{
    public static ApiException Wrap(Exception ex, TunnelLogBuffer? buffer, string prefix)
    {
        var tail = buffer is null || buffer.IsEmpty ? null : buffer.Short();
        var detail = buffer is null || buffer.IsEmpty ? null : buffer.Text();
        var human = Humanize(ex);
        var message = human == ex.Message
            ? (ex as ApiException)?.Message ?? human
            : $"{prefix}: {human}";
        if (!string.IsNullOrWhiteSpace(tail))
            message += " · " + tail;

        var status = ex is ApiException known ? known.Status : 502;
        var code = ex is ApiException knownCode ? knownCode.Code : "tunnel_failed";
        return new ApiException(status, code, Shorten(message)) { Detail = detail };
    }

    // Сырые обёртки .NET («An error occurred while establishing a connection to the proxy tunnel»)
    // превращаем в человеческую причину; точную строку sing-box добавляем хвостом.
    private static string Humanize(Exception ex)
    {
        var text = Flatten(ex);
        if (text.Contains("proxy tunnel", StringComparison.OrdinalIgnoreCase)
            || text.Contains("establishing a connection to the proxy", StringComparison.OrdinalIgnoreCase))
            return "туннель не пропустил трафик — нода недоступна или конфиг неверен";
        if (text.Contains("error occurred while sending", StringComparison.OrdinalIgnoreCase)
            || text.Contains("ошибка при отправке", StringComparison.OrdinalIgnoreCase))
            return "нода не отвечает";
        return ex.Message;
    }

    private static string Flatten(Exception ex)
    {
        var parts = new List<string>();
        for (Exception? cur = ex; cur != null; cur = cur.InnerException)
            parts.Add(cur.Message);
        return string.Join(" ", parts);
    }

    // sing-box пишет причину в stderr асинхронно: даём ему короткий шанс, если пока только «готов».
    public static async Task<ApiException> WrapAsync(Exception ex, TunnelLogBuffer? buffer, string prefix,
        CancellationToken ct)
    {
        if (buffer is { IsEmpty: false })
        {
            var hasError = buffer.Lines().Any(line =>
                line.Contains("ERROR", StringComparison.OrdinalIgnoreCase)
                || line.Contains("FATAL", StringComparison.OrdinalIgnoreCase));
            if (!hasError)
            {
                try
                {
                    await Task.Delay(250, ct);
                }
                catch (OperationCanceledException)
                {
                    // Клиент ушёл — хвост отдадим какой есть.
                }
            }
        }

        return Wrap(ex, buffer, prefix);
    }

    private static string Shorten(string text) => text.Length <= 700 ? text : text[..700] + "…";
}
