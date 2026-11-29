<!-- layer: doc | responsibility: project readme -->
# Wizard Launcher

Custom launcher for Space Station 14 (SS14). C# / .NET WinForms host with an embedded web UI (`wwwroot/`).

**This is the 2.0.0 beta source repository.** Portable builds are published as GitHub Releases here by the owner.

## What it does

1. **Hubs & servers in one place** — search/filter across hubs in `wwwroot/app.js`.
2. **Multi-account** — parallel windows; per-profile HWID, token, and egress (SOCKS5 / VPN link / direct).
3. **Patcher** — loads cheats and HWID hooks into the client **before** game `Main`:
   - built-in plugin contract (`IWizardPlugin`, see `docs/plugin-api.md`);
   - legacy injector (MarseyLoader-style): foreign DLLs with `[HarmonyPatch]` classes get `PatchAll`, static `Bootstrap`/`EntryPoint` entry points are invoked, `GameClient`-style modules (Cypher and alike) go through the engine `InitMod` path. Drop any DLL into `cheats/` and select it.
   - integrity pins are informational — any DLL dropped into the folder and selected in the menu is launched.
4. **Modular UI** — UI blocks are separate modules (`init` / `render` / `destroy`) so forks can swap pieces.

## Quick start (developer)

Needs .NET 10+ and Windows (tests target `net10.0-windows`).

```powershell
dotnet build src/Wizard.Launcher.App
dotnet run --project src/Wizard.Launcher.App
dotnet test
```

### Cheats

Cheat DLLs (`Wizard.Cheats.Melee`, `Scan`, `Radar`) live in a separate solution — `Wizard.Cheats.slnx` — because they compile against an external SS14 client bin. Point `WIZARD_CLIENT_BIN` to the directory containing `Content.Client.dll`/`Robust.*.dll` (e.g. Goob-Station or vanilla SS14 `bin/Content.Client`), then run:

```powershell
$env:WIZARD_CLIENT_BIN = "C:\Path\To\SS14\bin\Content.Client"
pwsh -NoProfile -File tools/cheats/build-cheats.ps1
```

This builds `Wizard.Cheats.slnx` and copies the three shipped cheat DLLs plus their sidecars into `%LOCALAPPDATA%\WizardLauncher\cheats\`.

## Contribute

Allowed: view code, clone, build, test locally, download releases, open **issues** and **draft PRs from a fork**.

Not allowed: push to upstream, merge, create/edit releases or tags, change production artifacts.

1. Get **Read** on this repo (personal invite).
2. Fork → branch on your fork → open a **draft PR** (or an issue).
3. Owner reviews and merges. Branch protection / required approval is owner-side; nothing merges without owner sign-off.

Do not wipe or delete files marked as **debug tools** under `tools/poc/` unless a PR explicitly replaces them.

## Portable zip (owner only)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/publish/publish.ps1 -Version 2.0.0-beta
```

Checklist: [`docs/release.md`](docs/release.md). Always run `tools/publish/secrets-scan.ps1` before shipping.

## Plugins

Plugins load into the client before `Main`. Install under `%LOCALAPPDATA%\WizardLauncher\plugins\<id>\` (`plugin.json` + DLL implementing `IWizardPlugin`). Sample: `samples/HelloPlugin`. Log: `%LOCALAPPDATA%\WizardLauncher\logs\patcher.log`.

## Docs map

| Topic | Doc |
|-------|-----|
| Launcher tech docs (EN / RU) | [`docs/launcher-en.md`](docs/launcher-en.md) · [`docs/launcher-ru.md`](docs/launcher-ru.md) |
| Patcher tech docs (EN / RU) | [`docs/patcher-en.md`](docs/patcher-en.md) · [`docs/patcher-ru.md`](docs/patcher-ru.md) |
| Patcher / HWID / VPN bypass | [`docs/howto-patcher-hwid-vpn.md`](docs/howto-patcher-hwid-vpn.md) |
| Add / remove docs | same howto file, § Docs |
| Plugin API | [`docs/plugin-api.md`](docs/plugin-api.md) |

---

# Wizard Launcher (RU)

Кастомный лаунчер Space Station 14. Хост WinForms + веб-UI в `wwwroot/`.

**Это репозиторий исходников 2.0.0 beta.** Портативные сборки публикует владелец в GitHub Releases.

## Быстрый старт

```powershell
dotnet build src/Wizard.Launcher.App
dotnet run --project src/Wizard.Launcher.App
dotnet test
```

### Читы

Чит-DLL (`Wizard.Cheats.Melee`, `Scan`, `Radar`) находятся в отдельном солюшене `Wizard.Cheats.slnx`, потому что компилируются против внешнего клиентского бина SS14. Задайте `WIZARD_CLIENT_BIN` — каталог с `Content.Client.dll`/`Robust.*.dll` (например, `bin/Content.Client` Goob-Station или ванильного SS14), затем:

```powershell
$env:WIZARD_CLIENT_BIN = "C:\Path\To\SS14\bin\Content.Client"
pwsh -NoProfile -File tools/cheats/build-cheats.ps1
```

Скрипт собирает `Wizard.Cheats.slnx` и копирует три чит-DLL + sidecar в `%LOCALAPPDATA%\WizardLauncher\cheats\`.

## Как предлагать изменения

Только **Read**: клон, сборка, тесты, issues и **draft PR из форка**. Без пуша в upstream, без merge, без релизов и тегов — мержит только владелец после ревью. Не удаляй debug-инструменты в `tools/poc/` без явной замены в PR.

Подробности по патчеру, VPN и HWID: [`docs/howto-patcher-hwid-vpn.md`](docs/howto-patcher-hwid-vpn.md).
