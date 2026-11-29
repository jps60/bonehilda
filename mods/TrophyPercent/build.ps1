param(
    [string]$Dotnet = 'dotnet',
    [string]$GameManaged = 'G:/SteamLibrary/steamapps/common/Valheim/valheim_Data/Managed',
    [string]$BepInExCore = "$env:APPDATA/r2modmanPlus-local/Valheim/profiles/Default/BepInEx/core"
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
& $Dotnet run --project "$PSScriptRoot/tests/Tracking.Checks.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tracking regression checks failed.' }
& $Dotnet build "$PSScriptRoot/TrophyPercent.csproj" -c Release "-p:GameManaged=$GameManaged" "-p:BepInExCore=$BepInExCore" -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$dll = "$PSScriptRoot/bin/Release/netstandard2.1/TrophyPercent.dll"
$version = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString(3)
if ($version -ne '1.6.1') { throw 'Unexpected assembly version.' }
& $Dotnet run --project "$root/tools/CompatibilityCheck" -c Release -- $dll $GameManaged $BepInExCore
if ($LASTEXITCODE -ne 0) { throw 'Installed-game API audit failed.' }
$stage = Join-Path $root ('dist/trophypercent-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force "$stage/BepInEx/plugins/TrophyPercent" | Out-Null
Copy-Item -LiteralPath $dll -Destination "$stage/BepInEx/plugins/TrophyPercent/TrophyPercent.dll"
Copy-Item -LiteralPath "$PSScriptRoot/README.md", "$PSScriptRoot/CHANGELOG.md" -Destination $stage
$manifest = @{ name='TrophyPercent'; author='Swiftfingers'; version_number=$version; website_url='https://github.com/jps60/bonehilda/tree/experiment/animation-drafts/mods/TrophyPercent'; description='Standalone trophy kill tracking and honest drop counters, with optional dynamic MinimalStatusEffects placement.'; dependencies=@('denikson-BepInExPack_Valheim-5.4.2360') }
$manifest | ConvertTo-Json | Set-Content "$stage/manifest.json" -Encoding UTF8
# Use an original workspace icon, converted to a simple mod-manager PNG separately.
Copy-Item -LiteralPath "$PSScriptRoot/icon.png" -Destination $stage
$zip = "$root/dist/TrophyPercent-$version.zip"
Compress-Archive -Path "$stage/*" -DestinationPath $zip -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $dlls = @($archive.Entries | Where-Object FullName -like '*.dll')
    if ($dlls.Count -ne 1 -or $dlls[0].Name -ne 'TrophyPercent.dll') { throw 'Archive contains unexpected libraries.' }
} finally { $archive.Dispose() }
Write-Output "Checked package: $zip"
