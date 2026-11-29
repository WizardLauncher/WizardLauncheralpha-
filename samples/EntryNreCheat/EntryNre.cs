// layer: game | responsibility: sample cheat whose entry throws NRE — crash-survival loader tests
namespace EntryNreCheat;

/// <summary>
/// Чит с точкой входа, бросающей NullReferenceException: инжектор 02-1 ловит исключение
/// в потоке Entry и логирует «entry error», остальные читы продолжают грузиться.
/// </summary>
public static class Bootstrap
{
    public static void Attach() => throw new NullReferenceException("EntryNreCheat: падение внутри Entry");
}
