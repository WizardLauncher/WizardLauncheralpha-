// layer: game | responsibility: legacy MarseyLoader-style injector — field injection, safe Harmony PatchAll, threaded Bootstrap entry
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Threading;

namespace Wizard.Launcher;

/// <summary>
/// Альтернативный («старый») инжектор в духе MarseyLoader: живые сборки игры кладутся в статические
/// поля чита (AssemblyFieldHandler Musya), его Harmony-патчи применяются через PatchAll, затем
/// вызывается статическая точка входа (Bootstrap.Attach / Load / Init / Start). GameClient-модули
/// (CypherClient) уходят в <see cref="ContentModuleSideload"/> — тот же InitMod-путь, что у Marsey Subverse.
/// </summary>
public static class LegacyInjector
{
    private static readonly string[] EntryTypeNames = ["Bootstrap", "EntryPoint", "Loader", "Plugin"];
    private static readonly string[] EntryMethodNames = ["Attach", "Load", "Init", "Initialize", "Start", "Main"];

    // Чит в Marsey-стиле ждёт живые сборки игры в статических полях: имя поля фиксировано,
    // тип — Assembly. Чужих имён не инжектим и ничего не грузим с диска (T-02-04).
    private static readonly (string Field, string AssemblyName)[] AssemblyFieldTargets =
    [
        ("RobustClient", "Robust.Client"),
        ("RobustShared", "Robust.Shared"),
        ("ContentClient", "Content.Client"),
        ("ContentShared", "Content.Shared"),
    ];

    /// <summary>Понадобится ли 0Harmony: ссылка в PE или файл рядом с DLL.</summary>
    public static bool NeedsHarmony(string path)
    {
        try
        {
            if (ContentModuleSideload.IsGameClientModule(path))
                return true;

            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)
                && (File.Exists(Path.Combine(dir, "0Harmony.dll"))
                    || File.Exists(Path.Combine(dir, "HarmonyLib.dll"))))
                return true;

            return References(path, "0Harmony") || References(path, "HarmonyLib");
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Попытка инжекта уже загруженной сборки. До патчей — поле-инжекция живых сборок (Marsey-стиль):
    /// встало хотя бы одно поле — считаем сборку Marsey-читом и не требуем успеха PatchAll.
    /// false — у DLL нет ни полей-инъекции, ни Harmony-патчей, ни точки входа: её не за что держать в процессе.
    /// </summary>
    public static bool TryInject(Assembly clientAssembly, Assembly assembly, Type[] types, string label, Action<string> log)
    {
        var injected = false;
        try
        {
            injected = InjectAssemblyFields(clientAssembly, types, label, log);
        }
        catch (Exception ex)
        {
            log($"legacy {label}: field injection error: {Short(ex)}");
        }

        var patched = 0;
        try
        {
            patched = PatchAll(assembly, types, label, log);
        }
        catch (Exception ex)
        {
            log($"legacy {label}: Harmony не применился: {Short(ex)}");
        }

        var entry = false;
        try
        {
            entry = InvokeEntry(types, log, label);
        }
        catch (Exception ex)
        {
            log($"legacy {label}: entry error: {Short(ex)}");
        }

        if (patched == 0 && !entry && !injected)
            return false;

        log($"legacy {label}: старый инжектор — Harmony {patched}, entry {(entry ? "запущен" : "нет")}{(injected ? ", поля живых сборок" : "")}");
        return true;
    }

    /// <summary>
    /// Поле-инжекция по образцу Musya (AssemblyFieldHandler): в статические поля чита с именами
    /// RobustClient/RobustShared/ContentClient/ContentShared кладутся живые сборки игры.
    /// Сборки берутся отражением над уже загруженным процессом — свой резолвер не дублируем.
    /// </summary>
    private static bool InjectAssemblyFields(Assembly clientAssembly, Type[] types, string label, Action<string> log)
    {
        var live = new Dictionary<string, (Assembly? Asm, string Name)>(StringComparer.Ordinal);
        foreach (var (field, name) in AssemblyFieldTargets)
            live[field] = (FindLiveAssembly(name, clientAssembly), name);

        var found = 0;
        var set = 0;
        foreach (var type in types)
        {
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(Assembly) || !live.TryGetValue(field.Name, out var target))
                    continue;

                found++;
                if (target.Asm is null)
                {
                    // Контент грузится движком позже Main — честно пишем, что поля не будет.
                    log($"legacy {label}: field {field.Name} left null — {target.Name} not loaded");
                    continue;
                }

                try
                {
                    field.SetValue(null, target.Asm); // SetValue: RobustClient/RobustShared/ContentClient/ContentShared ← живая сборка
                }
                catch (Exception ex)
                {
                    log($"legacy {label}: field injection failed {field.Name}: {Short(ex)}");
                    continue;
                }

                log($"legacy {label}: field injection {field.Name}={target.Asm.FullName}");
                set++;
            }
        }

        if (found == 0)
            log($"legacy {label}: no assembly fields");
        return set > 0;
    }

    /// <summary>Живая сборка по имени: сперва уже загруженные в процесс, затем референсы клиента.</summary>
    private static Assembly? FindLiveAssembly(string name, Assembly clientAssembly)
    {
        // 1) Уже в процессе: та же копия, что у движка, иначе у чита сломаются приведения типов
        //    (GameplayState из второй копии не GameplayStateBase).
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => string.Equals(a.GetName().Name, name, StringComparison.Ordinal));
        if (loaded is not null)
            return loaded;

        // 2) Ещё не загружена (Robust.Shared до Main): ищем среди референсов клиента и грузим —
        //    Assembly.Load подхватывает резолвер движка, установленный лаунчером.
        try
        {
            var reference = clientAssembly.GetReferencedAssemblies()
                .FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.Ordinal));
            if (reference is not null)
                return Assembly.Load(reference);
        }
        catch
        {
            // Нет и там — поле останется null, загрузка чита не должна падать.
        }

        return null;
    }

    private static int PatchAll(Assembly assembly, Type[] types, string label, Action<string> log)
    {
        var harmonyType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("HarmonyLib.Harmony"))
            .FirstOrDefault(t => t is not null);
        if (harmonyType is null)
            return 0;

        var patchCount = types.Count(t => t.GetCustomAttributes(inherit: false)
            .Any(a => a.GetType().Name is "HarmonyPatch" or "HarmonyPatchAll"));
        if (patchCount == 0)
            return 0;

        var harmony = Activator.CreateInstance(harmonyType, "wizard.legacy");
        var patchAll = harmonyType.GetMethod("PatchAll", [typeof(Assembly)])
                       ?? harmonyType.GetMethod("PatchAll", Type.EmptyTypes);
        if (patchAll is null)
            return 0;

        try
        {
            patchAll.Invoke(harmony, patchAll.GetParameters().Length == 0 ? null : [assembly]);
        }
        catch (Exception ex)
        {
            // Чужие патчи на чужих билдах часто не находят цель — не повод ронять окно (T-02-02):
            // логируем и живём дальше, как Marsey с выключенным ThrowOnFail.
            if (IsMissingTarget(ex))
                log($"legacy {label}: Harmony target missing — skipped ({Short(ex)})");
            else
                log($"legacy {label}: PatchAll failed — skipped ({Short(ex)})");
            return 0;
        }

        log($"legacy {label}: PatchAll ok ({patchCount} типов с [HarmonyPatch])");
        return patchCount;
    }

    // Harmony так сообщает об отсутствующих целях: TargetMethod / No method / No type / Found no /
    // Cannot find — в любом регистре и с любыми пробелами. Это no-op, а не авария.
    private static bool IsMissingTarget(Exception ex)
    {
        var text = ex.ToString().Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
        return text.Contains("targetmethod") || text.Contains("nomethod") || text.Contains("notype")
            || text.Contains("foundno") || text.Contains("cannotfind");
    }

    // Entry чужого чита может висеть (message loop) или кидать — даём ему разумный таймаут:
    // исключение ловится в потоке, зависание не блокирует запуск игры (T-02-02).
    private static TimeSpan EntryJoinTimeout = TimeSpan.FromSeconds(15);

    private static bool InvokeEntry(Type[] types, Action<string> log, string label)
    {
        var method = FindEntryMethod(types);
        if (method is null)
            return false;

        // Отдельный фоновый поток: Entry не должен иметь возможность убить или заморозить окно.
        var entry = new Thread(() =>
        {
            try
            {
                method.Invoke(null, null);
                log($"legacy {label}: entry thread completed ({method.DeclaringType?.Name}.{method.Name})");
            }
            catch (Exception ex)
            {
                log($"legacy {label}: entry error: {Short(ex)}");
            }
        })
        { IsBackground = true, Name = "wizard-legacy-entry" };

        entry.Start();
        if (!entry.Join(EntryJoinTimeout))
            log($"legacy {label}: entry timeout ({method.DeclaringType?.Name}.{method.Name}) — поток оставлен в фоне");

        // Поток запущен: у DLL есть точка входа; упала она или зависла — это уже не «нет точки входа».
        return true;
    }

    private static MethodInfo? FindEntryMethod(Type[] types)
    {
        foreach (var typeName in EntryTypeNames)
        {
            foreach (var type in types.Where(t => string.Equals(t.Name, typeName, StringComparison.Ordinal)))
            {
                foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!EntryMethodNames.Contains(method.Name, StringComparer.Ordinal)
                        || method.GetParameters().Length != 0)
                        continue;

                    return method;
                }
            }
        }

        return null;
    }

    private static bool References(string path, string name)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
                return false;

            var reader = pe.GetMetadataReader();
            foreach (var handle in reader.AssemblyReferences)
            {
                var reference = reader.GetAssemblyReference(handle);
                if (string.Equals(reader.GetString(reference.Name), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch
        {
            // Не PE или файл занят — считаем, что ссылки нет.
        }

        return false;
    }

    private static string Short(Exception ex)
    {
        var message = ex.GetBaseException().Message;
        return message.Length > 240 ? message[..240] : message;
    }
}
