// layer: game | responsibility: loads cheats and plugins into isolated contexts; also holds CheatPaths
using System.Reflection;
using System.Runtime.Loader;
using Wizard.PluginApi;

namespace Wizard.Launcher;

/// <summary>Пути патчера: папка читов и файл выбора.</summary>
public static class CheatPaths
{
    public static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WizardLauncher");

    /// <summary>
    /// Папка читов. Портативная сборка держит её рядом с exe: пользователь кидает DLL туда,
    /// куда смотрит, а не в скрытый %LOCALAPPDATA%. Иначе — папка профиля пользователя.
    /// </summary>
    public static string Folder => FolderFor(Root);

    public static string FolderFor(string dataDirectory)
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "cheats");
        if (Directory.Exists(beside) && IsUserRoot(dataDirectory))
            return beside;
        return Path.Combine(dataDirectory, "cheats");
    }

    private static bool IsUserRoot(string directory) =>
        string.Equals(
            Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    public static string Settings => Path.Combine(Root, "patcher.json");

    public static CheatCatalog Catalog() => new(Folder, Settings);
}

/// <summary>
/// Загрузка читов в процесс клиента (до Main). Один файл — один контекст, один плохой файл
/// не мешает остальным и не роняет игру.
/// </summary>
/// <summary>
/// Итог загрузки читов: маунты контента, число реально загруженных читов и отказы.
/// Маунты и число читов — разные вещи: один чит может не примонтировать ничего.
/// </summary>
public sealed record CheatLoadResult(
    List<string> Mounts,
    int Loaded,
    int Skipped = 0,
    string? Reason = null,
    string Integrity = "unknown");

public static class CheatLoader
{
    private static readonly List<IWizardPlugin> Loaded = [];
    private static readonly object Gate = new();

    /// <summary>Загрузка по id из каталога читов. Id резолвится в файл, а не считается именем файла.</summary>
    public static CheatLoadResult Load(
        CheatCatalog catalog,
        IEnumerable<string> ids,
        Guid profileId,
        string profileName,
        Assembly clientAssembly,
        Action<string> log,
        IEnumerable<string>? droppedByPlanner = null)
    {
        var paths = new List<string>();
        var requested = 0;
        // Причина → сколько раз: отказ виден в маркере, а не только в логе.
        var problems = new Dictionary<string, int>(StringComparer.Ordinal);

        void Problem(string reason) =>
            problems[reason] = problems.GetValueOrDefault(reason) + 1;

        // Профиль отбросил чит ещё до нас (нет файла, не закреплён, изменён): это тоже отказ,
        // иначе окно молча теряет выбранное.
        foreach (var item in droppedByPlanner ?? [])
        {
            var cut = item.LastIndexOf(':');
            var why = cut > 0 ? item[(cut + 1)..] : "пропущен";
            requested++;
            Problem(why);
            log($"cheat {item}: {why}");
        }

        // Ничто на пути запуска не бросает: битая папка читов или нечитаемые настройки
        // деградируют до пропуска с записью в лог, а не до exit code 3.
        CheatSettings settings;
        try
        {
            settings = catalog.Load();
        }
        catch (Exception ex) when (IsLaunchFailure(ex))
        {
            log($"cheats: настройки не читаются: {Short(ex)}");
            settings = new CheatSettings(null, []);
        }

        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
                continue;

            requested++;
            try
            {
                var path = catalog.Resolve(id);
                if (path is null || !File.Exists(path))
                {
                    log($"cheat {id}: нет файла");
                    Problem("нет файла");
                    continue;
                }

                // Эталон больше не гейт: любой файл из папки грузится, даже если его
                // перезалили после закрепления. Хеш остаётся для показа в UI и в логе.
                if (settings.Pins is not null && settings.Pins.TryGetValue(id, out var pin)
                    && !string.Equals(CheatCatalog.HashOf(path), pin, StringComparison.OrdinalIgnoreCase))
                {
                    log($"cheat {Path.GetFileName(path)}: hash changed — loading anyway");
                }

                paths.Add(path);
            }
            catch (Exception ex) when (IsLaunchFailure(ex))
            {
                // Файл исчез между сканом и хешем, папку подменили файлом, файл занят — только этот чит.
                log($"cheat {id}: error: {Short(ex)}");
                Problem("ошибка");
            }
        }

        var mounts = LoadFiles(paths, profileId, profileName, clientAssembly, log, out var loaded, out var errors);
        if (errors.Count > 0)
            problems["ошибка загрузки"] = errors.Count;

        // ok — только когда грузился хоть один чит и ни один выбранный не пропущен.
        var skipped = problems.Values.Sum();
        var integrity = requested == 0 ? "skipped" : skipped == 0 ? "ok" : "changed";
        var reason = skipped == 0
            ? null
            : $"пропущено {skipped}: {string.Join(", ", problems.Select(pair => $"{pair.Key} ({pair.Value})"))}";
        return new CheatLoadResult(mounts, loaded, skipped, reason, integrity);
    }

    /// <summary>Загрузка по явным путям (используется и старым каталогом плагинов).</summary>
    public static List<string> LoadFiles(
        IEnumerable<string> paths,
        Guid profileId,
        string profileName,
        Assembly clientAssembly,
        Action<string> log) =>
        LoadFiles(paths, profileId, profileName, clientAssembly, log, out _, out _);

    /// <summary>То же, но с числом реально загруженных читов и именами тех, кто не загрузился.</summary>
    public static List<string> LoadFiles(
        IEnumerable<string> paths,
        Guid profileId,
        string profileName,
        Assembly clientAssembly,
        Action<string> log,
        out int loaded,
        out List<string> errors)
    {
        var mounts = new List<string>();
        loaded = 0;
        errors = [];

        // Режим из профиля (02-3): Marsey двигает LegacyInjector на первое место среди
        // фолбэков, NextGen сохраняет прежний порядок. Мусор в env — это NextGen (T-02-10).
        var mode = CheatModes.Normalize(Environment.GetEnvironmentVariable("WIZARD_CHEAT_MODE"));
        var legacyFirst = mode == CheatModes.Marsey;
        log($"cheats: mode={mode}");

        foreach (var path in paths)
        {
            var fileName = Path.GetFileName(path);
            try
            {
                // CypherClient и аналоги: EntryPoint : GameClient → InitMod после TryLoadModules.
                if (ContentModuleSideload.IsGameClientModule(path))
                {
                    ContentModuleSideload.Queue(path);
                    log($"cheat {fileName}: GameClient-модуль — в очередь InitMod");
                    loaded++;
                    continue;
                }

                var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
                var context = new CheatContext(dir);
                var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(path));

                // GetTypes() заодно прогоняет ModuleInitializer — один из путей для чужих DLL.
                var (types, typeLoadErrors) = SafeTypes(assembly);
                if (typeLoadErrors.Length > 0)
                    log($"cheat {fileName}: частичная загрузка типов: {string.Join("; ", typeLoadErrors)}");

                var contractType = types.FirstOrDefault(t =>
                    t is { IsClass: true, IsAbstract: false } && typeof(IWizardPlugin).IsAssignableFrom(t));

                if (contractType is not null)
                {
                    if (Activator.CreateInstance(contractType) is not IWizardPlugin cheat)
                        throw new MissingMethodException($"{contractType.FullName} не реализует IWizardPlugin");

                    var collected = new List<string>();
                    var ctx = new CheatContextImpl(
                        profileId,
                        profileName,
                        clientAssembly,
                        zip => { if (File.Exists(zip)) collected.Add(zip); else log($"cheat {fileName}: нет маунта {zip}"); },
                        log);

                    cheat.Load(ctx);

                    // Кэшируем только после успешного Load: иначе Shutdown прилетит полузапущенному читу.
                    lock (Gate)
                        Loaded.Add(cheat);

                    mounts.AddRange(collected);
                    log($"cheat {fileName}: loaded ({cheat.Id} {cheat.Version})");
                    loaded++;
                    continue;
                }

                // Marsey-режим: чужой чит собран под Musya — живые сборки в полях и PatchAll
                // он ждёт ДО Bootstrap и ModuleInitializer, поэтому инжектор ходит первым.
                // Провал не смертелен: дальше те же фолбэки, что и в NextGen.
                if (legacyFirst && LegacyInjector.TryInject(clientAssembly, assembly, types, fileName, log))
                {
                    loaded++;
                    continue;
                }

                // Фолбэк для чужих DLL: статический Attach/Load/Init(IPluginContext), сначала Bootstrap.
                var bootstrap = FindContextEntrypoint(types);
                if (bootstrap is not null)
                {
                    bootstrap.Invoke(null, [
                        new CheatContextImpl(profileId, profileName, clientAssembly, _ => { }, log)
                    ]);
                    log($"cheat {fileName}: loaded ({bootstrap.DeclaringType?.Name}.{bootstrap.Name})");
                    loaded++;
                    continue;
                }

                // ModuleInitializer уже мог отработать в GetTypes — тогда это реальный инжект.
                var moduleInits = CountModuleInitializers(types);
                if (moduleInits > 0)
                {
                    log($"cheat {fileName}: loaded, контракта нет — ModuleInitializer ({moduleInits})");
                    loaded++;
                    continue;
                }

                // NextGen-режим: прежний порядок — старый инжектор (MarseyLoader) последним
                // фолбэком. Поле-инжекция живых сборок + Harmony PatchAll + Bootstrap-точка входа:
                // так грузятся чужие DLL без нашего контракта и без ModuleInitializer.
                // (В Marsey он уже был первым — повторно не зовём.)
                if (!legacyFirst && LegacyInjector.TryInject(clientAssembly, assembly, types, fileName, log))
                {
                    loaded++;
                    continue;
                }

                // Сборка встала в процесс, но вызывать нечего: Melon/BepIn/натив без точки входа.
                log($"cheat {fileName}: нет точки входа (нужен IWizardPlugin, Bootstrap.Attach или ModuleInitializer)");
                errors.Add(fileName);
            }
            catch (BadImageFormatException ex)
            {
                log($"cheat {fileName}: не .NET DLL — пропуск ({Short(ex)})");
                errors.Add(fileName);
            }
            catch (Exception ex)
            {
                // Один плохой чит не должен ронять игру.
                log($"cheat {fileName}: error: {Short(ex)}");
                errors.Add(fileName);
            }
        }

        return mounts;
    }

    /// <summary>
    /// Есть ли среди выбранных читов такой, что тянет 0Harmony (или является GameClient-модулем).
    /// Нужно до загрузки: GameController.cctor убивает окно, как только 0Harmony попадает в процесс.
    /// </summary>
    public static bool AnyNeedsHarmony(CheatCatalog catalog, IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
                continue;

            try
            {
                var path = catalog.Resolve(id);
                if (path is not null && File.Exists(path) && LegacyInjector.NeedsHarmony(path))
                    return true;
            }
            catch (Exception ex) when (IsLaunchFailure(ex))
            {
                // Нечитаемый файл просто не участвует в решении.
            }
        }

        return false;
    }

    /// <summary>Снять всё загруженное. Вызывается на выходе, до остановки процесса.</summary>
    public static void ShutdownAll(Action<string> log)
    {
        List<IWizardPlugin> snapshot;
        lock (Gate)
        {
            snapshot = [.. Loaded];
            Loaded.Clear();
        }

        foreach (var cheat in snapshot)
        {
            try
            {
                cheat.Shutdown();
            }
            catch (Exception ex)
            {
                log($"cheat {cheat.Id}: shutdown error: {Short(ex)}");
            }
        }
    }

    private static (Type[] Types, string[] LoaderErrors) SafeTypes(Assembly assembly)
    {
        try
        {
            return (assembly.GetTypes(), []);
        }
        catch (ReflectionTypeLoadException ex)
        {
            var types = ex.Types.Where(t => t is not null).Cast<Type>().ToArray();
            var errors = ex.LoaderExceptions
                .Where(e => e is not null)
                .Select(e => Short(e!))
                .Distinct(StringComparer.Ordinal)
                .Take(5)
                .ToArray();
            return (types, errors);
        }
    }

    private static int CountModuleInitializers(Type[] types)
    {
        var n = 0;
        foreach (var type in types)
        {
            foreach (var method in type.GetMethods(
                         BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                foreach (var attr in method.GetCustomAttributes(inherit: false))
                {
                    if (attr.GetType().Name == "ModuleInitializerAttribute")
                        n++;
                }
            }
        }

        return n;
    }

    private static int CountContextEntrypoints(Type[] types) =>
        types.Sum(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Count(IsContextEntrypoint));

    private static MethodInfo? FindContextEntrypoint(Type[] types) =>
        types
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(IsContextEntrypoint)
                .Select(m => (Method: m, Score: EntrypointScore(t, m))))
            .OrderByDescending(x => x.Score)
            .Select(x => x.Method)
            .FirstOrDefault();

    private static bool IsContextEntrypoint(MethodInfo method) =>
        method.GetParameters() is [var p]
        && p.ParameterType == typeof(IPluginContext)
        && method.Name is "Attach" or "Load" or "Init" or "Initialize" or "Start";

    private static int EntrypointScore(Type type, MethodInfo method)
    {
        var score = method.Name switch
        {
            "Attach" => 40,
            "Load" => 30,
            "Initialize" => 20,
            "Init" => 15,
            "Start" => 10,
            _ => 0
        };
        if (type.Name == "Bootstrap")
            score += 100;
        return score;
    }

    private static string Short(Exception ex)
    {
        var message = ex.Message;
        return message.Length > 200 ? message[..200] : message;
    }

    // Ошибки окружения, которые на пути запуска обязаны деградировать, а не ронять окно.
    private static bool IsLaunchFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or System.Security.SecurityException;

    // Изолированный контекст: сначала папка чита, потом папка лаунчера (там Wizard.PluginApi.dll).
    private sealed class CheatContext : AssemblyLoadContext
    {
        private readonly string _dir;

        public CheatContext(string dir)
            : base($"wizard-cheat-{Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar))}-{Guid.NewGuid():N}", isCollectible: false)
        {
            _dir = dir;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Контракт должен быть один на процесс, иначе приведение к IWizardPlugin не сработает.
            if (assemblyName.Name == typeof(IWizardPlugin).Assembly.GetName().Name)
                return null;

            // MonoMod тоже обязан быть один: детур, поставленный из чужой копии,
            // не видит типы движка (ILGeneratorProxy из другой сборки).
            if (assemblyName.Name?.StartsWith("MonoMod", StringComparison.Ordinal) == true)
                return null;

            // 0Harmony обязан быть один: резолвер лаунчера грузит его в Default,
            // иначе патчи из копии в этом ALC не видят типы движка.
            if (assemblyName.Name is "0Harmony" or "HarmonyLib")
                return null;

            // Content.* живёт в ALC ModLoader, Robust.* — в Default (или тоже через ModLoader).
            // Вторая копия через LoadFromAssemblyPath ломает `is`/`as` (GameplayState vs GameplayStateBase).
            if (assemblyName.Name is { } shared
                && (shared.StartsWith("Content.", StringComparison.Ordinal)
                    || shared.StartsWith("Robust.", StringComparison.Ordinal)))
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (string.Equals(asm.GetName().Name, shared, StringComparison.Ordinal))
                        return asm;
                }

                // Ещё не загружено (до Main) — не тащим с диска в этот ALC.
                return null;
            }

            if (!string.IsNullOrEmpty(assemblyName.Name))
            {
                var inCheat = Path.Combine(_dir, assemblyName.Name + ".dll");
                if (File.Exists(inCheat))
                    return LoadFromAssemblyPath(Path.GetFullPath(inCheat));

                // Чужие паки иногда кладут сателлиты с другим регистром имени файла.
                try
                {
                    foreach (var file in Directory.EnumerateFiles(_dir, "*.dll"))
                    {
                        if (string.Equals(Path.GetFileNameWithoutExtension(file), assemblyName.Name,
                                StringComparison.OrdinalIgnoreCase))
                            return LoadFromAssemblyPath(Path.GetFullPath(file));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Папка чита недоступна — пусть дальше решит Default.
                }

                var inLauncher = Path.Combine(AppContext.BaseDirectory, assemblyName.Name + ".dll");
                if (File.Exists(inLauncher))
                    return LoadFromAssemblyPath(Path.GetFullPath(inLauncher));
            }

            return null;
        }
    }

    private sealed class CheatContextImpl : IPluginContext
    {
        private readonly Action<string> _addMount;

        public CheatContextImpl(Guid profileId, string profileName, Assembly clientAssembly, Action<string> addMount, Action<string> log)
        {
            ProfileId = profileId;
            ProfileName = profileName;
            ClientAssembly = clientAssembly;
            _addMount = addMount;
            Log = log;
        }

        public Guid ProfileId { get; }
        public string ProfileName { get; }
        public Assembly ClientAssembly { get; }
        public Action<string> Log { get; }

        public void AddContentMount(string zipPath) => _addMount(zipPath);
    }
}
