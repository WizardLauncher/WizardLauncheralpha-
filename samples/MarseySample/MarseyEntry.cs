// layer: game | responsibility: sample Marsey-style cheat — assembly fields + Entry, used by loader tests
using System.Reflection;

namespace MarseySample;

/// <summary>
/// Тестовый чит в стиле Marsey (Musya AssemblyFieldHandler): живые сборки игры приходят
/// в статические поля до PatchAll, затем вызывается Entry. Поля Content* до Main остаются
/// null с логом «left null» — зафиксированный контракт 02-1, а не ошибка загрузки.
/// </summary>
public static class MarseyEntry
{
    public static Assembly? RobustClient;
    public static Assembly? RobustShared;
    public static Assembly? ContentClient;
    public static Assembly? ContentShared;

    public static bool EntryRan;

    public static void Entry()
    {
        EntryRan = true;
        AssertFieldsNotNull();
    }

    // Robust-ветка обязана работать на подставных сборках. Content.* движок грузит позже Main,
    // поэтому их null здесь допустим и не считается падением Entry.
    private static void AssertFieldsNotNull()
    {
        if (RobustClient is null || RobustShared is null)
            throw new InvalidOperationException("RobustClient/RobustShared не инжектированы");
    }
}

/// <summary>
/// Адаптер точки входа: инжектор 02-1 ищет Bootstrap/EntryPoint/Loader/Plugin с методом
/// Attach/Load/Init/Initialize/Start/Main. MarseyEntry.Entry() вызывается через Bootstrap.Attach —
/// контракт инжектора не меняется, сэмпл остаётся совместимым с обоими именами входа.
/// </summary>
public static class Bootstrap
{
    public static void Attach() => MarseyEntry.Entry();
}
