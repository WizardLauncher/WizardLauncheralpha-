// layer: game | responsibility: sideload GameClient content modules (e.g. CypherClient) via InitMod
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using MonoMod.RuntimeDetour;

namespace Wizard.Launcher;

/// <summary>
/// Чужие DLL вида <c>EntryPoint : GameClient</c> (CypherClient) нельзя грузить через ALC читов:
/// им нужен <c>BaseModLoader.InitMod</c> после <c>TryLoadModules</c>, как у Marsey Subverse.
/// </summary>
public static class ContentModuleSideload
{
    private static readonly object Gate = new();
    private static readonly List<string> Queued = [];
    private static readonly List<Hook> Hooks = [];
    private static Action<string>? _log;
    private static bool _resolvingInstalled;
    private static bool _cctorMuted;

    private delegate bool TryLoadModulesOrig(object self, object? paths);
    private delegate bool TryLoadModulesHook(TryLoadModulesOrig orig, object self, object? paths);

    /// <summary>PE без загрузки: есть ли тип с базой GameClient.</summary>
    public static bool IsGameClientModule(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
                return false;

            var reader = pe.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(handle);
                if (type.BaseType.IsNil)
                    continue;
                if (BaseTypeName(reader, type.BaseType) == "GameClient")
                    return true;
            }
        }
        catch (Exception)
        {
            return false;
        }

        return false;
    }

    public static void Queue(string path)
    {
        var full = Path.GetFullPath(path);
        lock (Gate)
        {
            if (!Queued.Contains(full, StringComparer.OrdinalIgnoreCase))
                Queued.Add(full);
        }
    }

    public static int QueuedCount
    {
        get { lock (Gate) return Queued.Count; }
    }

    /// <summary>
    /// Ставит postfix на ModLoader.TryLoadModules. Вызывать после HWID-патча, до Main.
    /// </summary>
    public static void Install(Assembly clientAssembly, Action<string> log)
    {
        lock (Gate)
        {
            _log = log;
            EnsureHarmonyResolver();

            // GameController.cctor убивает процесс при сборке с именем 0Harmony.
            // Cypher и старые Harmony-читы тянут 0Harmony — глушим cctor до Main,
            // иначе окно падает. Мьют идемпотентен: LoaderHost может поставить его
            // ещё до загрузки читов, когда чит ссылается на Harmony.
            MuteGameControllerLocked(clientAssembly, log);

            if (Queued.Count == 0)
                return;

            foreach (var hook in Hooks)
            {
                // Мьют cctor не снимаем: он нужен на весь процесс.
                if (hook == _cctorHook)
                    continue;
                try { hook.Dispose(); } catch { /* ignore */ }
            }

            Hooks.RemoveAll(hook => hook != _cctorHook);

            // TryLoadModules живёт на ModLoader; InitMod — на BaseModLoader.
            var tryLoadType = FindType(clientAssembly, "Robust.Shared.ContentPack.ModLoader");
            var tryLoad = tryLoadType?.GetMethod(
                "TryLoadModules",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (tryLoad is null)
            {
                log("content-module: TryLoadModules не найден.");
                return;
            }

            try
            {
                var hook = new Hook(tryLoad, new TryLoadModulesHook(OnTryLoadModules));
                Hooks.Add(hook);
                log($"content-module: хук TryLoadModules, в очереди {Queued.Count}.");
            }
            catch (Exception ex)
            {
                log($"content-module: не удалось хукнуть TryLoadModules: {ex.Message}");
            }
        }
    }

    private delegate void CctorOrig();
    private delegate void CctorHook(CctorOrig orig);

    private static Hook? _cctorHook;

    /// <summary>
    /// Заглушить GameController.cctor до загрузки читов. Нужно, когда включённый чит
    /// ссылается на 0Harmony: сам факт загрузки такой сборки роняет окно через cctor.
    /// </summary>
    public static void MuteGameController(Assembly clientAssembly, Action<string> log)
    {
        lock (Gate)
        {
            _log = log;
            MuteGameControllerLocked(clientAssembly, log);
        }
    }

    private static bool MuteGameControllerLocked(Assembly clientAssembly, Action<string> log)
    {
        if (_cctorMuted)
            return true;
        if (!TryMuteGameControllerCctor(clientAssembly, log))
        {
            log("content-module: не удалось заглушить GameController.cctor — Cypher может уронить окно.");
            return false;
        }

        _cctorMuted = true;
        return true;
    }

    private static bool TryMuteGameControllerCctor(Assembly clientAssembly, Action<string> log)
    {
        try
        {
            var gc = FindType(clientAssembly, "Robust.Client.GameController");
            var cctor = gc?.TypeInitializer;
            if (cctor is null)
                return false;

            // Prefix: не вызываем orig — анти-Harmony цикл не стартует. Остальной init GameController
            // идёт в instance ctor / Initialize; Marsey так же глушит весь static ctor.
            var hook = new Hook(cctor, new CctorHook(_ => { }));
            Hooks.Add(hook);
            _cctorHook = hook;
            log("content-module: GameController.cctor заглушен (нужен для 0Harmony/Cypher).");
            return true;
        }
        catch (Exception ex)
        {
            log($"content-module: mute GameController.cctor failed: {ex.Message}");
            return false;
        }
    }

    private static bool OnTryLoadModules(TryLoadModulesOrig orig, object self, object? paths)
    {
        var ok = orig(self, paths);
        try
        {
            Sideload(self);
        }
        catch (Exception ex)
        {
            _log?.Invoke($"content-module: sideload error: {Trim(ex)}");
        }

        return ok;
    }

    private static void Sideload(object modLoaderInstance)
    {
        List<string> paths;
        lock (Gate)
            paths = [.. Queued];

        if (paths.Count == 0)
            return;

        var initMod = modLoaderInstance.GetType().GetMethod(
                          "InitMod",
                          BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                          binder: null,
                          types: [typeof(Assembly)],
                          modifiers: null)
                      ?? modLoaderInstance.GetType().BaseType?.GetMethod(
                          "InitMod",
                          BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                          binder: null,
                          types: [typeof(Assembly)],
                          modifiers: null);

        if (initMod is null)
        {
            _log?.Invoke("content-module: InitMod не найден на экземпляре ModLoader.");
            return;
        }

        foreach (var path in paths)
        {
            var file = Path.GetFileName(path);
            try
            {
                if (!File.Exists(path))
                {
                    _log?.Invoke($"content-module {file}: нет файла");
                    continue;
                }

                // Как Marsey Subverse: LoadFrom в Default, затем InitMod — движок зовёт PreInit/Init.
                var assembly = Assembly.LoadFrom(path);
                initMod.Invoke(modLoaderInstance, [assembly]);
                _log?.Invoke($"content-module {file}: InitMod ok ({assembly.GetName().Name})");
            }
            catch (Exception ex)
            {
                _log?.Invoke($"content-module {file}: InitMod error: {Trim(ex)}");
            }
        }
    }

    /// <summary>Резолвер 0Harmony из папки читов. Нужен до загрузки Harmony-читов.</summary>
    public static void InstallHarmonyResolver(Action<string> log)
    {
        lock (Gate)
            _log = log;
        EnsureHarmonyResolver();
    }

    private static void EnsureHarmonyResolver()
    {
        if (_resolvingInstalled)
            return;
        _resolvingInstalled = true;

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var name = new AssemblyName(args.Name).Name;
            if (!string.Equals(name, "0Harmony", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "HarmonyLib", StringComparison.OrdinalIgnoreCase))
                return null;

            foreach (var candidate in HarmonyCandidates())
            {
                if (!File.Exists(candidate))
                    continue;
                try
                {
                    _log?.Invoke($"content-module: 0Harmony ← {candidate}");
                    return Assembly.LoadFrom(candidate);
                }
                catch
                {
                    // try next
                }
            }

            return null;
        };
    }

    private static IEnumerable<string> HarmonyCandidates()
    {
        lock (Gate)
        {
            foreach (var path in Queued)
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    yield return Path.Combine(dir, "0Harmony.dll");
                    yield return Path.Combine(dir, "HarmonyLib.dll");
                }
            }
        }

        // Только папка читов — никогда рядом с exe (GameController убивает процесс).
        yield return Path.Combine(CheatPaths.Folder, "0Harmony.dll");
    }

    private static Type? FindType(Assembly client, string name) =>
        client.GetType(name)
        ?? AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType(name))
            .FirstOrDefault(t => t is not null)
        ?? Type.GetType(name);

    private static string? BaseTypeName(MetadataReader reader, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeReference => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)handle).Name),
        HandleKind.TypeDefinition => reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)handle).Name),
        _ => null
    };

    private static string Trim(Exception ex)
    {
        var message = ex.GetBaseException().Message;
        return message.Length > 240 ? message[..240] : message;
    }
}
