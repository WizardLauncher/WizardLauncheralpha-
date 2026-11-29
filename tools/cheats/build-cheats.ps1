# layer: tool | responsibility: build all cheat DLLs against an external SS14 client bin and copy them into the cheats folder
param(
    [string]$ClientBin = $env:WIZARD_CLIENT_BIN,
    [string]$Configuration = "Release",
    [string]$CheatsDir = "$env:LOCALAPPDATA\WizardLauncher\cheats"
)

$ErrorActionPreference = "Stop"
$ClientBin = $ClientBin.Trim()

if ([string]::IsNullOrWhiteSpace($ClientBin) -or !(Test-Path (Join-Path $ClientBin "Content.Client.dll"))) {
    throw "Не задан клиентский bin SS14. Укажите путь к каталогу с Content.Client.dll/Robust.*.dll через параметр -ClientBin или переменную окружения WIZARD_CLIENT_BIN."
}

$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$sln = Join-Path $root "Wizard.Cheats.slnx"

Write-Host "Building Wizard.Cheats.slnx ($Configuration) against $ClientBin"
dotnet build $sln -c $Configuration -p:ClientBin=$ClientBin
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

New-Item -ItemType Directory -Force -Path $CheatsDir | Out-Null

$cheats = @(
    @{ ProjectDir = "src\Wizard.Cheats.Melee";  DllName = "Wizard.Cheats.Melee.dll" },
    @{ ProjectDir = "src\Wizard.Cheats.Scan";   DllName = "Wizard.Cheats.Scan.dll" },
    @{ ProjectDir = "src\Wizard.Cheats.Radar";  DllName = "Wizard.Cheats.Radar.dll" }
)

foreach ($cheat in $cheats) {
    $outDir = Join-Path $root "$($cheat.ProjectDir)\bin\$Configuration\net10.0"
    $dllSrc = Join-Path $outDir $cheat.DllName
    $jsonSrc = Join-Path $root "$($cheat.ProjectDir)\$($cheat.DllName).cheat.json"
    $dllDst = Join-Path $CheatsDir $cheat.DllName
    $jsonDst = Join-Path $CheatsDir "$($cheat.DllName).cheat.json"

    Copy-Item -Force $dllSrc $dllDst
    Copy-Item -Force $jsonSrc $jsonDst

    $hash = (Get-FileHash -Algorithm SHA256 $dllDst).Hash.ToLowerInvariant()
    Write-Host "Copied:"
    Write-Host "  $dllDst"
    Write-Host "  $jsonDst"
    Write-Host "SHA-256: $hash"
}

Write-Host "Re-pin in the Patcher tab."
