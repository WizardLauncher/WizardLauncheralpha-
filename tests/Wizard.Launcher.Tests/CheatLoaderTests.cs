// layer: test | responsibility: cheat loader id resolution and injection
using System.Reflection;
using System.Reflection.Emit;
using Wizard.Launcher;

namespace Wizard.Launcher.Tests;

// Общая коллекция с LegacyInjectorTests: классы делят подставные сборки Robust.* в AppDomain,
// параллельное создание дубликатов имён сломало бы Single() в тестах инжектора.
[Collection("AssemblyInjection")]
public sealed class CheatLoaderTests : IDisposable
{
    private readonly string _dir;
    private readonly List<string> _log = [];
    private readonly CheatCatalog _catalog;

    public CheatLoaderTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "wizard-cheatload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _catalog = new CheatCatalog(_dir, Path.Combine(_dir, "patcher.json"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { }
        // Загруженная сборка держит файл открытым до конца процесса — папка может остаться.
        catch (UnauthorizedAccessException) { }
    }

    private static string HelloDll => Path.Combine(AppContext.BaseDirectory, "HelloPlugin.dll");
    private static string ForeignDll => Path.Combine(AppContext.BaseDirectory, "ForeignInitCheat.dll");
    private static string NoEntryDll => Path.Combine(AppContext.BaseDirectory, "NoEntryCheat.dll");
    private static string MarseyDll => Path.Combine(AppContext.BaseDirectory, "MarseySample.dll");
    private static string SafeDll => Path.Combine(AppContext.BaseDirectory, "SafeGameClient.dll");
    private static string EntryNreDll => Path.Combine(AppContext.BaseDirectory, "EntryNreCheat.dll");

    private string Place(string source, string name)
    {
        var target = Path.Combine(_dir, name);
        File.Copy(source, target, overwrite: true);
        return target;
    }

    private CheatLoadResult Load(params string[] names) =>
        CheatLoader.Load(_catalog, names, Guid.Empty, "tester", typeof(CheatLoader).Assembly, _log.Add);

    // Подставные «живые» сборки Robust.*: настоящих в юнит-процессе нет, поле-инжекция работает
    // по именам — скан AppDomain видит run-only сборки как обычные RuntimeAssembly.
    // Идемпотентно: LegacyInjectorTests переиспользует те же сборки (общая коллекция).
    private static void FakeRobustAssemblies()
    {
        foreach (var name in new[] { "Robust.Client", "Robust.Shared" })
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name))
                continue;
            var builder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
            var module = builder.DefineDynamicModule("m");
            module.DefineType("Marker", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed).CreateType();
        }
    }

    // Копия MarseySample, загруженная именно этим Load: каждый тест кладёт DLL в свой temp-каталог,
    // поэтому Location однозначно идентифицирует нужную копию среди нескольких ALC.
    private static Assembly LoadedMarseyAssembly(string placedPath)
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "MarseySample"
                && string.Equals(a.Location, placedPath, StringComparison.OrdinalIgnoreCase));
        Assert.True(asm is not null, $"MarseySample не загружен из {placedPath}");
        return asm!;
    }

    [Fact]
    public void Load_GoodPlugin_LoadsAndLogs()
    {
        Place(HelloDll, "hello.dll");

        var result = Load("hello");

        Assert.Empty(result.Mounts);
        Assert.Equal(1, result.Loaded);
        Assert.Equal(0, result.Skipped);
        Assert.Equal("ok", result.Integrity);
        Assert.Null(result.Reason);
        Assert.Contains(_log, l => l.Contains("hello.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    [Fact]
    public void Load_BrokenFile_IsLoggedAndSkipped()
    {
        Place(HelloDll, "good.dll");
        File.WriteAllBytes(Path.Combine(_dir, "broken.dll"), [1, 2, 3, 4, 5]);

        var result = Load("broken", "good");

        Assert.Equal(1, result.Loaded);
        Assert.Equal(1, result.Skipped);
        Assert.Equal("changed", result.Integrity);
        Assert.Contains("ошибка загрузки", result.Reason);
        Assert.Contains(_log, l => l.Contains("broken.dll")
            && (l.Contains("error") || l.Contains("не .NET")));
        Assert.Contains(_log, l => l.Contains("good.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    [Fact]
    public void Load_MissingFile_IsLogged()
    {
        var result = Load("ghost");

        Assert.Equal("changed", result.Integrity);
        Assert.Contains("нет файла", result.Reason);
        Assert.Contains(_log, l => l.Contains("ghost") && l.Contains("нет файла"));
    }

    [Fact]
    public void Load_EmptyList_IsFine()
    {
        var result = Load();
        Assert.Empty(result.Mounts);
        Assert.Equal(0, result.Loaded);
        Assert.Equal("skipped", result.Integrity);
    }

    // Env несёт id, а файл может называться как угодно: имя из сайдкара важнее имени файла.
    [Fact]
    public void Loader_resolves_id_when_file_name_differs()
    {
        Place(HelloDll, "foreign.dll");
        File.WriteAllText(
            Path.Combine(_dir, "foreign.dll.cheat.json"),
            """{ "id": "hello", "name": "Hello" }""");

        Load("hello");

        Assert.Contains(_log, l => l.Contains("foreign.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // Резолвер не выходит из папки читов: ни относительный, ни абсолютный путь не считаются id.
    // Два случая проверяем по отдельности — иначе непонятно, какая ветка сломалась.
    [Fact]
    public void Loader_rejects_relative_path_id()
    {
        var parent = Directory.GetParent(_dir)!.FullName;
        var evil = Path.Combine(parent, "evil-" + Guid.NewGuid().ToString("N") + ".dll");
        File.Copy(HelloDll, evil, overwrite: true);

        Load("..\\" + Path.GetFileName(evil));

        Assert.DoesNotContain(_log, l => l.Contains("loaded"));
        Assert.Contains(_log, l => l.StartsWith("cheat ..\\") && l.Contains("нет файла"));
        try { File.Delete(evil); } catch (IOException) { }
    }

    [Fact]
    public void Loader_rejects_absolute_path_id()
    {
        var parent = Directory.GetParent(_dir)!.FullName;
        var evil = Path.Combine(parent, "evil-abs-" + Guid.NewGuid().ToString("N") + ".dll");
        File.Copy(HelloDll, evil, overwrite: true);

        Load(evil);

        Assert.DoesNotContain(_log, l => l.Contains("loaded"));
        Assert.Contains(_log, l => l.StartsWith("cheat ") && l.EndsWith(".dll: нет файла"));
        try { File.Delete(evil); } catch (IOException) { }
    }

    // Конец в конец: чит не просто «числится загруженным», а реально отработал свой Load.
    [Fact]
    public void Cheat_with_sidecar_id_actually_loads()
    {
        Place(HelloDll, "renamed.dll");
        File.WriteAllText(
            Path.Combine(_dir, "renamed.dll.cheat.json"),
            """{ "id": "wiz-hello", "name": "Hello" }""");

        Load("wiz-hello");

        Assert.Contains(_log, l => l.StartsWith("hello: plugin loaded") && l.Contains("tester"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    private void Pin(params string[] ids)
    {
        var settings = _catalog.Load();
        foreach (var id in ids)
            settings = _catalog.Pin(settings, id);
        _catalog.Save(settings);
    }

    // Хеш больше не гейт: изменённый файл всё равно грузится, отличие видно только в логе.
    [Fact]
    public void Loader_loads_mismatched_hash()
    {
        var path = Place(HelloDll, "alpha.dll");
        Pin("alpha");
        File.AppendAllText(path, "tampered");

        var result = Load("alpha");

        Assert.Equal(1, result.Loaded);
        Assert.Equal("ok", result.Integrity);
        Assert.Contains(_log, l => l.Contains("alpha.dll") && l.Contains("hash changed — loading anyway"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    [Fact]
    public void Loader_loads_matching_hash()
    {
        Place(HelloDll, "alpha.dll");
        Pin("alpha");

        var result = Load("alpha");

        Assert.Equal(1, result.Loaded);
        Assert.Contains(_log, l => l.Contains("alpha.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // Чужой DLL без IWizardPlugin: ModuleInitializer отрабатывает при GetTypes.
    [Fact]
    public void Loader_loads_foreign_dll_without_contract()
    {
        Place(ForeignDll, "foreign-init.dll");
        Pin("foreign-init");

        var result = Load("foreign-init");

        Assert.Equal(1, result.Loaded);
        Assert.Equal(0, result.Skipped);
        Assert.Equal("ok", result.Integrity);
        Assert.Contains(_log, l => l.Contains("foreign-init.dll")
            && (l.Contains("контракта нет") || l.Contains("ModuleInitializer")));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // .NET DLL без контракта, Attach и ModuleInitializer — это не инжект, а мёртвый груз.
    [Fact]
    public void Loader_rejects_foreign_dll_with_no_entrypoint()
    {
        Place(NoEntryDll, "no-entry.dll");
        Pin("no-entry");

        var result = Load("no-entry");

        Assert.Equal(0, result.Loaded);
        Assert.True(result.Skipped >= 1);
        Assert.Contains(_log, l => l.Contains("no-entry.dll")
            && (l.Contains("нет точки входа") || l.Contains("error")));
    }

    // CypherClient (1).dll на Desktop — GameClient-модуль: только очередь InitMod, без ALC-загрузки.
    [Fact]
    public void Loader_queues_cypher_gameclient_module()
    {
        var cypher = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "dll", "CypherClient (1).dll");
        if (!File.Exists(cypher))
            return;

        Assert.True(ContentModuleSideload.IsGameClientModule(cypher));
        Place(cypher, "CypherClient.dll");
        Pin("cypherclient");

        var before = ContentModuleSideload.QueuedCount;
        var result = Load("cypherclient");

        Assert.Equal(1, result.Loaded);
        Assert.Equal(0, result.Skipped);
        Assert.True(ContentModuleSideload.QueuedCount > before);
        Assert.Contains(_log, l => l.Contains("CypherClient.dll") && l.Contains("GameClient"));
    }

    [Fact]
    public void Loader_rejects_native_or_corrupt_as_not_dotnet()
    {
        File.WriteAllBytes(Path.Combine(_dir, "native.dll"), [0x4D, 0x5A, 0x00, 0x00, 0x01, 0x02, 0x03, 0x04]);
        Pin("native");

        var result = Load("native");

        Assert.Equal(0, result.Loaded);
        Assert.True(result.Skipped >= 1);
        Assert.Contains(_log, l => l.Contains("native.dll")
            && (l.Contains("не .NET") || l.Contains("error")));
    }

    // Файл без пина грузится так же, как закреплённый: выбор пользователя — закон.
    [Fact]
    public void Loader_loads_unpinned_file()
    {
        Place(HelloDll, "alpha.dll");
        Pin("alpha");
        Place(HelloDll, "beta.dll");

        var result = Load("beta");

        Assert.Equal(1, result.Loaded);
        Assert.Equal("ok", result.Integrity);
        Assert.Contains(_log, l => l.Contains("beta.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    [Fact]
    public void Loader_failure_of_one_cheat_does_not_stop_others()
    {
        // Битый (не .NET) файл рядом с рабочим: отказ виден, рабочий всё равно грузится.
        File.WriteAllBytes(Path.Combine(_dir, "broken.dll"), [0x4D, 0x5A, 0x00, 0x00, 0x01, 0x02, 0x03, 0x04]);
        Place(HelloDll, "good.dll");
        Pin("broken", "good");

        var result = Load("broken", "good");

        Assert.Equal(1, result.Loaded);
        Assert.Contains(_log, l => l.Contains("broken.dll") && l.Contains("не .NET"));
        Assert.Contains(_log, l => l.Contains("good.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // Исчезнувший файл виден в прогрессе так же, как любой другой отказ.
    [Fact]
    public void Loader_missing_file_reaches_progress()
    {
        Place(HelloDll, "alpha.dll");
        Pin("alpha");
        File.Delete(Path.Combine(_dir, "alpha.dll"));

        Load("alpha");

        Assert.Contains(_log, l => l.Contains("alpha") && l.Contains("нет файла"));
    }

    // Профиль отбрасывает чит ещё до загрузчика — отказ обязан дойти до маркера, а не исчезнуть.
    [Fact]
    public void Dropped_by_planner_counts_as_a_refusal()
    {
        Place(HelloDll, "alpha.dll");
        Pin("alpha");

        var result = CheatLoader.Load(_catalog, ["alpha"], Guid.Empty, "tester",
            typeof(CheatLoader).Assembly, _log.Add, ["ghost:нет файла"]);

        Assert.Equal("changed", result.Integrity);
        Assert.Equal(1, result.Skipped);
        Assert.Contains("нет файла", result.Reason);
        Assert.Contains(_log, l => l.Contains("ghost") && l.Contains("нет файла"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // Папку читов подменили файлом: и загрузка, и сборка плана деградируют, а не бросают.
    [Fact]
    public void Load_and_plan_survive_folder_replaced_by_file()
    {
        Directory.Delete(_dir, recursive: true);
        File.WriteAllText(_dir, "not a folder");

        var result = Load("alpha");

        Assert.Empty(result.Mounts);
        Assert.Contains(_log, l => l.Contains("alpha") && l.Contains("error"));

        var profile = new Profile
        {
            Id = Guid.NewGuid(),
            Type = ProfileTypes.Guest,
            Username = "Folder",
            Hwid = Hwid.Generate(),
            Cheats = ["alpha"]
        };
        var plan = LaunchPlan.Build(profile, new GameServerInfo { AuthMode = "Disabled" },
            "ss14://alpha.example", DateTimeOffset.UtcNow, _catalog);

        Assert.Equal("", plan.Environment["WIZARD_CHEATS"]);
    }

    // Битый patcher.json не переписываем, но чит от этого больше не теряется: файл грузится.
    [Fact]
    public void Loader_corrupt_settings_still_loads_and_keeps_file()
    {
        var path = Place(HelloDll, "alpha.dll");
        Pin("alpha");
        File.AppendAllText(path, "tampered");
        var settingsPath = Path.Combine(_dir, "patcher.json");
        File.WriteAllText(settingsPath, "{ not json");

        var result = Load("alpha");

        Assert.Equal(1, result.Loaded);
        Assert.Contains(_log, l => l.Contains("alpha.dll") && l.Contains("loaded"));
        Assert.Equal("{ not json", File.ReadAllText(settingsPath));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // Marsey-путь end-to-end: живые Robust-сборки в полях, Entry отработал без NRE.
    [Fact]
    public void MarseySample_loads_fields_and_entry()
    {
        FakeRobustAssemblies();
        var path = Place(MarseyDll, "marsey.dll");

        var result = Load("marsey");

        Assert.Equal(1, result.Loaded);
        Assert.Equal(0, result.Skipped);
        var entry = LoadedMarseyAssembly(path).GetType("MarseySample.MarseyEntry")!;
        Assert.True((bool)entry.GetField("EntryRan")!.GetValue(null)!);
        var robustClient = (Assembly?)entry.GetField("RobustClient")!.GetValue(null);
        var robustShared = (Assembly?)entry.GetField("RobustShared")!.GetValue(null);
        Assert.NotNull(robustClient);
        Assert.NotNull(robustShared);
        Assert.Equal("Robust.Client", robustClient!.GetName().Name);
        Assert.Equal("Robust.Shared", robustShared!.GetName().Name);
        Assert.Contains(_log, l => l.Contains("field injection RobustClient"));
        Assert.Contains(_log, l => l.Contains("entry thread completed"));
    }

    // Контракт 02-1: Content.* до Main в процессе нет — поле остаётся null, лог «left null»,
    // исключения нет. Content.Shared никем в suite не подставляется — проверка строгая;
    // Content.Client мог подставить LegacyInjectorTests (общая коллекция) — проверяем согласованность.
    [Fact]
    public void MarseySample_content_fields_left_null_before_Main()
    {
        FakeRobustAssemblies();
        var path = Place(MarseyDll, "marsey-content.dll");

        var result = Load("marsey-content");

        Assert.Equal(1, result.Loaded);
        var entry = LoadedMarseyAssembly(path).GetType("MarseySample.MarseyEntry")!;
        Assert.Null(entry.GetField("ContentShared")!.GetValue(null));
        Assert.Contains(_log, l => l.Contains("field ContentShared left null — Content.Shared not loaded"));
        var contentClient = entry.GetField("ContentClient")!.GetValue(null);
        if (contentClient is null)
            Assert.Contains(_log, l => l.Contains("field ContentClient left null"));
        else
            Assert.Contains(_log, l => l.Contains("field injection ContentClient="));
        Assert.DoesNotContain(_log, l => l.Contains("field injection error"));
        Assert.True((bool)entry.GetField("EntryRan")!.GetValue(null)!);
    }

    // PE-скан без загрузки: EntryPoint : GameClient распознаётся, обычный плагин — нет.
    [Fact]
    public void SafeGameClient_recognized_by_PE_scan()
    {
        Assert.True(ContentModuleSideload.IsGameClientModule(SafeDll));
        Assert.False(ContentModuleSideload.IsGameClientModule(HelloDll));
    }

    // GameClient-модуль не грузится в ALC читов: только очередь InitMod, загрузка отмечена Loaded.
    [Fact]
    public void SafeGameClient_is_queued()
    {
        var before = ContentModuleSideload.QueuedCount;
        Place(SafeDll, "safe.dll");

        var result = Load("safe");

        Assert.Equal(1, result.Loaded);
        Assert.Equal(0, result.Skipped);
        Assert.True(ContentModuleSideload.QueuedCount > before);
        Assert.Contains(_log, l => l.Contains("safe.dll") && l.Contains("GameClient"));
    }

    // Фейковый ModLoader с InitMod(Assembly): приватный Sideload обязан найти метод,
    // загрузить модуль и не бросить; движок затем зовёт PreInit/Init у EntryPoint.
    private sealed class FakeModLoader
    {
        public List<Assembly> Mods { get; } = [];
        public void InitMod(Assembly assembly) => Mods.Add(assembly);
    }

    [Fact]
    public void SafeGameClient_InitMod_via_fake_ModLoader()
    {
        var path = Place(SafeDll, "safe-initmod.dll");

        // Очередь глобальная и общая на класс (факты идут последовательно): изолируем её
        // под замком, чтобы Sideload обработал только наш безопасный файл.
        var gate = typeof(ContentModuleSideload)
            .GetField("Gate", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var queued = (System.Collections.IList)typeof(ContentModuleSideload)
            .GetField("Queued", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        lock (gate) { queued.Clear(); }
        ContentModuleSideload.Queue(path);
        ContentModuleSideload.InstallHarmonyResolver(_log.Add);

        var sideload = typeof(ContentModuleSideload)
            .GetMethod("Sideload", BindingFlags.NonPublic | BindingFlags.Static)!;
        var loader = new FakeModLoader();
        sideload.Invoke(null, [loader]);

        var mod = Assert.Single(loader.Mods, a => a.GetName().Name == "SafeGameClient");
        Assert.Contains(_log, l => l.Contains("safe-initmod.dll") && l.Contains("InitMod ok (SafeGameClient)"));
        Assert.DoesNotContain(_log, l => l.Contains("InitMod error"));
        Assert.DoesNotContain(_log, l => l.Contains("InitMod не найден"));

        // Модуль реально инициализируется: PreInit/Init доходят до EntryPoint без исключений.
        var entryPoint = mod.GetType("SafeGameClient.EntryPoint")!;
        var instance = Activator.CreateInstance(entryPoint)!;
        entryPoint.GetMethod("PreInit")!.Invoke(instance, null);
        entryPoint.GetMethod("Init")!.Invoke(instance, null);
        Assert.True((bool)entryPoint.GetField("PreInitCalled")!.GetValue(null)!);
        Assert.True((bool)entryPoint.GetField("InitCalled")!.GetValue(null)!);
    }

    // Entry с NRE логируется, соседний чит грузится: исключение ловится в потоке Entry (02-1).
    [Fact]
    public void Entry_NRE_is_logged_and_survived()
    {
        Place(EntryNreDll, "bad.dll");
        Place(HelloDll, "good.dll");

        var result = Load("bad", "good");

        // Поток Entry запущен — DLL считается загруженной; NRE внутри не роняет ни процесс, ни соседа.
        Assert.Equal(2, result.Loaded);
        Assert.Equal(0, result.Skipped);
        Assert.Contains(_log, l => l.Contains("bad.dll") && l.Contains("entry error"));
        Assert.Contains(_log, l => l.Contains("good.dll") && l.Contains("loaded"));
        CheatLoader.ShutdownAll(_log.Add);
    }

    // Подставной HarmonyLib.Harmony: PatchAll кидает «цель не найдена», как настоящий Harmony
    // на билде без целевого типа. Реальный 0Harmony в тестовый процесс не грузим: он перехватил бы
    // подставной Harmony из LegacyInjectorTests (PatchAll берёт первый HarmonyLib.Harmony в AppDomain).
    private static void FakeHarmony()
    {
        var builder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("FakeHarmony"), AssemblyBuilderAccess.Run);
        var module = builder.DefineDynamicModule("m");
        var harmony = module.DefineType("HarmonyLib.Harmony", TypeAttributes.Public);
        var ctor = harmony.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(string)]);
        ctor.GetILGenerator().Emit(OpCodes.Ret);
        var patchAll = harmony.DefineMethod("PatchAll", MethodAttributes.Public, typeof(void), [typeof(Assembly)]);
        var il = patchAll.GetILGenerator();
        il.Emit(OpCodes.Ldstr, "No target method found for patch class DummyPatch");
        il.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
        il.Emit(OpCodes.Throw);
        harmony.CreateType();
    }

    // DummyPatch целится в отсутствующий Robust.Client.GameController: пропуск с логом, не авария.
    [Fact]
    public void PatchAll_missing_target_is_logged()
    {
        FakeRobustAssemblies();
        FakeHarmony();
        Place(MarseyDll, "marsey-patch.dll");

        var result = Load("marsey-patch");

        Assert.Equal(1, result.Loaded);
        Assert.Contains(_log, l => l.Contains("marsey-patch.dll") && l.Contains("Harmony target missing — skipped"));
        Assert.DoesNotContain(_log, l => l.Contains("PatchAll failed"));
        Assert.Contains(_log, l => l.Contains("entry thread completed"));
    }

    // Режим из профиля (02-3): marsey логируется и MarseySample грузится полем-инжекцией и Entry.
    [Fact]
    public void Marsey_mode_is_logged_and_loads_sample()
    {
        FakeRobustAssemblies();
        var path = Place(MarseyDll, "marsey-mode.dll");
        var prev = Environment.GetEnvironmentVariable("WIZARD_CHEAT_MODE");
        Environment.SetEnvironmentVariable("WIZARD_CHEAT_MODE", "marsey");
        try
        {
            var result = Load("marsey-mode");

            Assert.Equal(1, result.Loaded);
            Assert.Equal(0, result.Skipped);
            Assert.Contains(_log, l => l.Contains("cheats: mode=marsey"));
            var entry = LoadedMarseyAssembly(path).GetType("MarseySample.MarseyEntry")!;
            Assert.True((bool)entry.GetField("EntryRan")!.GetValue(null)!);
            Assert.NotNull(entry.GetField("RobustClient")!.GetValue(null));
            Assert.Contains(_log, l => l.Contains("field injection RobustClient"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WIZARD_CHEAT_MODE", prev);
        }
    }

    // Порядок фолбэков в marsey: LegacyInjector ходит ПЕРЕД ModuleInitializer — строка
    // «no assembly fields» появляется только когда инжектор прошёлся по DLL первым
    // (в NextGen ModuleInitializer замыкает загрузку раньше инжектора). Провал инжектора
    // не смертелен: тот же чит догружается ModuleInitializer-фолбэком.
    [Fact]
    public void Marsey_mode_tries_legacy_before_module_initializer()
    {
        Place(ForeignDll, "foreign-mode.dll");
        var prev = Environment.GetEnvironmentVariable("WIZARD_CHEAT_MODE");
        Environment.SetEnvironmentVariable("WIZARD_CHEAT_MODE", "marsey");
        try
        {
            var result = Load("foreign-mode");

            Assert.Equal(1, result.Loaded);
            Assert.Contains(_log, l => l.Contains("cheats: mode=marsey"));
            Assert.Contains(_log, l => l.Contains("legacy foreign-mode.dll: no assembly fields"));
            Assert.Contains(_log, l => l.Contains("foreign-mode.dll") && l.Contains("ModuleInitializer"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WIZARD_CHEAT_MODE", prev);
        }
    }

    // Наш контракт не зависит от режима: HelloPlugin в marsey всё равно грузится через
    // IWizardPlugin раньше любого фолбэка, инжектор его не трогает.
    [Fact]
    public void Marsey_mode_keeps_our_contract_first()
    {
        Place(HelloDll, "hello-mode.dll");
        var prev = Environment.GetEnvironmentVariable("WIZARD_CHEAT_MODE");
        Environment.SetEnvironmentVariable("WIZARD_CHEAT_MODE", "marsey");
        try
        {
            var result = Load("hello-mode");

            Assert.Equal(1, result.Loaded);
            Assert.Contains(_log, l => l.Contains("hello-mode.dll") && l.Contains("loaded ("));
            Assert.DoesNotContain(_log, l => l.Contains("legacy hello-mode.dll"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WIZARD_CHEAT_MODE", prev);
        }
        CheatLoader.ShutdownAll(_log.Add);
    }
}
