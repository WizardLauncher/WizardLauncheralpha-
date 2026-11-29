// layer: game | responsibility: local GameClient stub so the sample PE carries the base-type name
namespace SafeGameClient;

/// <summary>
/// Локальный stub базового типа Robust.Shared.ContentPack.GameClient: движок в сэмпл не тащим,
/// а ContentModuleSideload.IsGameClientModule смотрит только на имя базы в PE-метаданных.
/// В настоящей игре EntryPoint наследуется от движкового GameClient с теми же PreInit/Init.
/// </summary>
public abstract class GameClient
{
    public virtual void PreInit() { }
    public virtual void Init() { }
}
