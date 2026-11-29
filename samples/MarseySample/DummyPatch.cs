// layer: game | responsibility: sample Harmony-style patch on a missing target — safe PatchAll no-op
namespace MarseySample;

/// <summary>
/// Заглушка атрибута HarmonyPatch: имя класса совпадает с настоящим HarmonyLib.HarmonyPatch
/// (без суффикса Attribute) — LegacyInjector считает патчи по простому имени атрибута.
/// Реальная зависимость Lib.Harmony сэмплу не нужна: цель патча в юнит-процессе отсутствует,
/// а no-op проверяется подставным HarmonyLib.Harmony в тесте (см. CheatLoaderTests).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HarmonyPatch : Attribute
{
    public HarmonyPatch(string typeName) => TypeName = typeName;

    public string TypeName { get; }
}

/// <summary>
/// Патч на отсутствующий в юнит-процессе тип: PatchAll обязан залогировать пропуск
/// («target missing») и не бросить исключение — безопасный PatchAll из 02-1.
/// </summary>
[HarmonyPatch("Robust.Client.GameController")]
public static class DummyPatch
{
    public static bool Prefix() => true;
}
