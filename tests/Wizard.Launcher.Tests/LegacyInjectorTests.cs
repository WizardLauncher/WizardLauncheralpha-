// layer: test | responsibility: LegacyInjector — поле-инжекция живых сборок, безопасный PatchAll, Entry в потоке
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using Wizard.Launcher;

namespace Wizard.Launcher.Tests;

// Общая коллекция с CheatLoaderTests: подставные сборки Robust.* в AppDomain одни на оба класса.
[Collection("AssemblyInjection")]
public sealed class LegacyInjectorTests
{
    private enum EntryKind { Complete, Throw, Hang }

    private readonly List<string> _log = [];
    private readonly Action<string> _sink;

    public LegacyInjectorTests() => _sink = _log.Add;

    // Приватные методы LegacyInjector — осознанный контракт юнит-тестов: InjectAssemblyFields
    // не предназначен для наружного API, но Marsey-механика обязана быть закреплена тестами.
    private static object InvokePrivate(string method, params object?[] args)
    {
        var found = typeof(LegacyInjector).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static);
        Assert.True(found is not null, $"Приватный метод {method} не найден в LegacyInjector.");
        return found!.Invoke(null, args)!;
    }

    // Подставная «живая» сборка с игровым именем: настоящий Robust/Content в юнит-тестах не нужен —
    // метод работает по именам полей и типу Assembly. Run-only сборка видна в AppDomain
    // как обычная RuntimeAssembly, поэтому скан по имени её находит.
    private static (Assembly Asm, Type Marker) FakeLiveAssembly(string name)
    {
        // Идемпотентно: CheatLoaderTests (общая коллекция) мог уже создать подставную сборку
        // с этим именем — дубликат сломал бы Single() ниже и скан инжектора.
        var existing = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == name);
        if (existing?.GetType("Marker") is { } existingMarker)
            return (existing, existingMarker);

        var builder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
        var module = builder.DefineDynamicModule("m");
        var marker = module.DefineType("Marker", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed).CreateType()!;
        return (builder, marker);
    }

    // Чит-сборка в Marsey-стиле: статические поля типа Assembly с игровыми именами.
    private static Type CheatType(params string[] fields)
    {
        var builder = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("MarseyFake." + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
        var module = builder.DefineDynamicModule("m");
        var type = module.DefineType("MarseyCheat", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        foreach (var field in fields)
            type.DefineField(field, typeof(Assembly), FieldAttributes.Public | FieldAttributes.Static);
        return type.CreateType()!;
    }

    [Fact]
    public void FieldInjection_SetsStaticFields()
    {
        FakeLiveAssembly("Robust.Client");
        FakeLiveAssembly("Content.Client");
        var cheat = CheatType("RobustClient", "ContentClient");

        var ok = (bool)InvokePrivate("InjectAssemblyFields", typeof(object).Assembly, new[] { cheat }, "marsey", _sink);

        Assert.True(ok);
        // Инжектится та же копия, которую видит AppDomain: вторая копия сломала бы читу приведения типов.
        var robust = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "Robust.Client");
        var content = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "Content.Client");
        Assert.Same(robust, cheat.GetField("RobustClient")!.GetValue(null));
        Assert.Same(content, cheat.GetField("ContentClient")!.GetValue(null));
        Assert.Contains(_log, l => l.Contains("legacy marsey: field injection RobustClient="));
        Assert.Contains(_log, l => l.Contains("legacy marsey: field injection ContentClient="));
        Assert.DoesNotContain(_log, l => l.Contains("no assembly fields"));
    }

    [Fact]
    public void FieldInjection_NoFields_ReturnsFalse()
    {
        // Поле не из Marsey-четвёрки: инжектор его не ищет, загрузка не ломается.
        var cheat = CheatType("SomethingElse");

        var ok = (bool)InvokePrivate("InjectAssemblyFields", typeof(object).Assembly, new[] { cheat }, "marsey", _sink);

        Assert.False(ok);
        Assert.Contains(_log, l => l.Contains("legacy marsey: no assembly fields"));
        Assert.Null(cheat.GetField("SomethingElse")!.GetValue(null));
    }

    [Fact]
    public void FieldInjection_LoadsFromReferences()
    {
        // Клиент ссылается на Robust.Shared: метод обязан найти сборку по референсам clientAssembly,
        // когда AppDomain-скан её не видит, и загрузить через Assembly.Load. В юнит-тесте run-only
        // сборку нельзя скрыть от GetAssemblies, поэтому контракт закрепляем так: в поле чита
        // попадает ровно та сборка, на которую ссылается клиент, той же копией, что и в процессе.
        var (_, marker) = FakeLiveAssembly("Robust.Shared");
        var clientBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("FakeClient"), AssemblyBuilderAccess.Run);
        var clientModule = clientBuilder.DefineDynamicModule("m");
        var clientType = clientModule.DefineType("FakeClient", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        clientType.DefineField("Shared", marker, FieldAttributes.Public | FieldAttributes.Static);
        clientType.CreateType();
        Assert.Contains(((Assembly)clientBuilder).GetReferencedAssemblies(), r => r.Name == "Robust.Shared");

        var cheat = CheatType("RobustShared");

        var ok = (bool)InvokePrivate("InjectAssemblyFields", clientBuilder, new[] { cheat }, "marsey", _sink);

        Assert.True(ok);
        var injected = (Assembly)cheat.GetField("RobustShared")!.GetValue(null)!;
        Assert.Equal("Robust.Shared", injected.GetName().Name);
        Assert.Contains(AppDomain.CurrentDomain.GetAssemblies(), a => ReferenceEquals(a, injected));
        Assert.Contains(_log, l => l.Contains("legacy marsey: field injection RobustShared="));
    }

    // Фейковый 0Harmony: HarmonyLib.Harmony с PatchAll, который кидает «цель патча не найдена» —
    // так настоящий Harmony отвечает на билде, где целевого типа нет.
    private static Assembly FakeHarmonyAssembly()
    {
        var builder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("FakeHarmony"), AssemblyBuilderAccess.Run);
        var module = builder.DefineDynamicModule("m");
        var harmony = module.DefineType("HarmonyLib.Harmony", TypeAttributes.Public);
        var id = harmony.DefineField("_id", typeof(string), FieldAttributes.Private);
        var ctor = harmony.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(string)]);
        var il = ctor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, id);
        il.Emit(OpCodes.Ret);
        var patchAll = harmony.DefineMethod("PatchAll", MethodAttributes.Public, typeof(void), [typeof(Assembly)]);
        var pil = patchAll.GetILGenerator();
        pil.Emit(OpCodes.Ldstr, "No target method found for patch class MissingPatch");
        pil.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
        pil.Emit(OpCodes.Throw);
        harmony.CreateType();
        return builder;
    }

    // Чит с [HarmonyPatch]: имя атрибута в Harmony-стиле, без суффикса Attribute.
    private static (Assembly Asm, Type Type) PatchCheatAssembly()
    {
        var builder = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("MarseyPatch." + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
        var module = builder.DefineDynamicModule("m");
        var attribute = module.DefineType("HarmonyPatch", TypeAttributes.Public, typeof(Attribute));
        attribute.DefineDefaultConstructor(MethodAttributes.Public);
        var attributeType = attribute.CreateType()!;
        var type = module.DefineType("PatchyCheat", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        type.SetCustomAttribute(new CustomAttributeBuilder(attributeType.GetConstructor(Type.EmptyTypes)!, []));
        var created = type.CreateType()!;
        return (builder, created);
    }

    // Чит с Bootstrap.Attach: обычный выход (Ran=true), NullReferenceException или вечный сон.
    private static (Assembly Asm, Type Type) EntryCheatAssembly(EntryKind kind)
    {
        var builder = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("MarseyEntry." + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
        var module = builder.DefineDynamicModule("m");
        var type = module.DefineType("Bootstrap", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        FieldBuilder? ran = null;
        if (kind == EntryKind.Complete)
            ran = type.DefineField("Ran", typeof(bool), FieldAttributes.Public | FieldAttributes.Static);
        var attach = type.DefineMethod("Attach", MethodAttributes.Public | MethodAttributes.Static, typeof(void), Type.EmptyTypes);
        var il = attach.GetILGenerator();
        switch (kind)
        {
            case EntryKind.Complete:
                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Stsfld, ran!);
                il.Emit(OpCodes.Ret);
                break;
            case EntryKind.Throw:
                il.Emit(OpCodes.Newobj, typeof(NullReferenceException).GetConstructor(Type.EmptyTypes)!);
                il.Emit(OpCodes.Throw);
                break;
            default:
                il.Emit(OpCodes.Ldc_I4_M1); // Timeout.Infinite
                il.Emit(OpCodes.Call, typeof(Thread).GetMethod(nameof(Thread.Sleep), [typeof(int)])!);
                il.Emit(OpCodes.Ret);
                break;
        }
        var created = type.CreateType()!;
        return (builder, created);
    }

    [Fact]
    public void PatchAll_MissingTarget_DoesNotThrow()
    {
        FakeHarmonyAssembly();
        var (cheatAsm, patchy) = PatchCheatAssembly();

        // Отсутствующая цель патча — норма на чужих билдах: лог и no-op, окно не падает.
        var ok = LegacyInjector.TryInject(typeof(object).Assembly, cheatAsm, [patchy], "marsey", _sink);

        Assert.False(ok);
        Assert.Contains(_log, l => l.Contains("legacy marsey: Harmony target missing — skipped"));
        Assert.DoesNotContain(_log, l => l.Contains("PatchAll failed"));
    }

    [Fact]
    public void Entry_Throws_IsLoggedNotFatal()
    {
        var (cheatAsm, bootstrap) = EntryCheatAssembly(EntryKind.Throw);

        var ok = LegacyInjector.TryInject(typeof(object).Assembly, cheatAsm, [bootstrap], "marsey", _sink);

        // Поток запущен — DLL не «без точки входа»; NRE внутри Entry не убивает процесс.
        Assert.True(ok);
        Assert.Contains(_log, l => l.Contains("legacy marsey: entry error"));
        Assert.DoesNotContain(_log, l => l.Contains("entry thread completed"));
    }

    [Fact]
    public void Entry_Completes_IsLogged()
    {
        var (cheatAsm, bootstrap) = EntryCheatAssembly(EntryKind.Complete);

        var ok = LegacyInjector.TryInject(typeof(object).Assembly, cheatAsm, [bootstrap], "marsey", _sink);

        Assert.True(ok);
        Assert.True((bool)bootstrap.GetField("Ran")!.GetValue(null)!);
        Assert.Contains(_log, l => l.Contains("legacy marsey: entry thread completed"));
    }

    [Fact]
    public void Entry_Hangs_TimesOutAndReturns()
    {
        var (cheatAsm, bootstrap) = EntryCheatAssembly(EntryKind.Hang);
        var timeoutField = typeof(LegacyInjector).GetField("EntryJoinTimeout", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.True(timeoutField is not null, "Поле EntryJoinTimeout не найдено в LegacyInjector.");
        var original = (TimeSpan)timeoutField!.GetValue(null)!;
        timeoutField.SetValue(null, TimeSpan.FromMilliseconds(200));
        try
        {
            var watch = Stopwatch.StartNew();

            var ok = LegacyInjector.TryInject(typeof(object).Assembly, cheatAsm, [bootstrap], "marsey", _sink);

            watch.Stop();
            Assert.True(ok);
            Assert.Contains(_log, l => l.Contains("legacy marsey: entry timeout"));
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"TryInject блокировался {watch.Elapsed}");
        }
        finally
        {
            timeoutField.SetValue(null, original);
        }
    }
}
