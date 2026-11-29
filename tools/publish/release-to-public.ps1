# layer: tool | responsibility: tag + GitHub Release on WizardLauncher/WizardLauncheralpha- from a published zip
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$ZipPath = "",
    [string]$Title = "",
    [string]$ProductRepo = "WizardLauncher/WizardLauncheralpha-",
    [switch]$Draft,
    [switch]$Prerelease
)

$ErrorActionPreference = "Stop"
$repo = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$artifacts = Join-Path $repo "artifacts"
if (-not $ZipPath) {
    $ZipPath = Join-Path $artifacts ("WizardLauncher-$Version-win-x64.zip")
}
if (-not (Test-Path -LiteralPath $ZipPath)) {
    throw "Zip not found: $ZipPath — run publish.ps1 -Version $Version first."
}

$tag = if ($Version.StartsWith("v")) { $Version } else { "v$Version" }
if (-not $Title) { $Title = "Wizard Launcher $Version — portable win-x64" }

# Re-scan the unzipped folder if it still exists beside the zip
$folder = Join-Path $artifacts ("WizardLauncher-$Version-win-x64")
if (Test-Path $folder) {
    & (Join-Path $PSScriptRoot "secrets-scan.ps1") -Root $folder
}

$notes = @"
## Wizard Launcher $Version (portable win-x64)

Портативная сборка: распаковать архив целиком и запустить ``WizardLauncher.exe``. Ничего ставить не нужно, .NET-рантайм уже внутри.

### Что нового в 2.0.0 beta
- Актуальная ветка лаунчера: новый GUI, мультиаккаунт, локальные серверы, патчер, VPN/HWID.
- **Патчер без проверок:** любой DLL в ``cheats\`` рядом с exe (или в ``%LOCALAPPDATA%\WizardLauncher\cheats\``), выбранный в меню, запускается. Старый инжектор (MarseyLoader-стиль) и ``GameClient``-модули поддерживаются.
- Локальные серверы: слим-паки подтягиваются из AppData/соседних папок (``Resources`` + ``client.zip``), поэтому заход работает и с новым UI.
- Проверка обновлений смотрит этот репозиторий.

### Что внутри
- ``WizardLauncher.exe`` + self-contained .NET runtime
- ``wwwroot`` UI, ``music``, локальные серверы (slim)
- Читы в zip **не входят** — отдельным ассетом и в ``%LOCALAPPDATA%\WizardLauncher\cheats``

### Запуск
1. Распаковать zip
2. Запустить ``WizardLauncher.exe``
3. Нужен [WebView2 Evergreen](https://developer.microsoft.com/microsoft-edge/webview2/); для VPN — ``sing-box.exe`` рядом с exe (опционально)

Исходники: ``$ProductRepo``
"@

$ghArgs = @(
    "release", "create", $tag,
    $ZipPath,
    "--repo", $ProductRepo,
    "--title", $Title,
    "--notes", $notes
)
if ($Draft) { $ghArgs += "--draft" }
if ($Prerelease) { $ghArgs += "--prerelease" }

Write-Host "gh $($ghArgs -join ' ')"
& gh @ghArgs
if ($LASTEXITCODE -ne 0) {
    throw "gh release create failed with exit $LASTEXITCODE"
}
Write-Host "Published $tag to $ProductRepo"
