// layer: game | responsibility: safe GameClient entry point — Cerberus/Cypher-style module for sideload tests
namespace SafeGameClient;

/// <summary>
/// Безопасный GameClient-модуль в стиле Cerberus/Cypher: грузится не через ALC читов,
/// а через очередь InitMod (ContentModuleSideload), движок зовёт PreInit/Init после TryLoadModules.
/// </summary>
public class EntryPoint : GameClient
{
    public static bool PreInitCalled;
    public static bool InitCalled;

    public override void PreInit() => PreInitCalled = true;
    public override void Init() => InitCalled = true;
}
