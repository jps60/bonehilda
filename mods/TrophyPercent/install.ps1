param([string]$ProfilePath = "$env:APPDATA/r2modmanPlus-local/Valheim/profiles/Default")
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$profile = [IO.Path]::GetFullPath($ProfilePath)
$yamlPath = Join-Path $profile 'mods.yml'
$yaml = [IO.File]::ReadAllText($yamlPath)
$matches = @([regex]::Matches($yaml, '(?ms)^- manifestVersion: [^\r\n]*\r?\n.*?(?=^- manifestVersion:|\z)') | Where-Object { $_.Value -match '(?m)^  displayName: TrophyPercent\r?$' })
if ($matches.Count -ne 1) { throw 'Expected one existing TrophyPercent entry.' }
$entry = $matches[0]
if ($entry.Value -notmatch '(?m)^  enabled: true\r?$') { throw 'TrophyPercent is disabled in this profile.' }
$name = [regex]::Match($entry.Value, '(?m)^  name: ([^\r\n]+)').Groups[1].Value.Trim()
$plugins = [IO.Path]::GetFullPath((Join-Path $profile 'BepInEx/plugins'))
$folder = [IO.Path]::GetFullPath((Join-Path $plugins $name))
if (-not $folder.StartsWith($plugins + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid plugin path.' }
$dlls = @(Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter TrophyPercent.dll)
if ($dlls.Count -ne 1) { throw 'Expected exactly one installed TrophyPercent DLL.' }
$target = $dlls[0].FullName
if (-not $target.StartsWith($folder + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Plugin folder mismatch.' }
$backup = Join-Path $root ('.tools/backups/trophypercent-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Force $backup | Out-Null
Copy-Item -LiteralPath $yamlPath -Destination $backup
Copy-Item -LiteralPath $folder -Destination "$backup/package" -Recurse
$cfg = Join-Path $profile 'BepInEx/config/Combifightet.TrophyPercent.cfg'
if (Test-Path -LiteralPath $cfg) { Copy-Item -LiteralPath $cfg -Destination $backup }
$package = Get-ChildItem "$root/dist" -Directory -Filter 'trophypercent-*' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $package) { throw 'Run build.ps1 first.' }
$source = Join-Path $package.FullName 'BepInEx/plugins/TrophyPercent/TrophyPercent.dll'
if ([Reflection.AssemblyName]::GetAssemblyName($source).Version.ToString(3) -ne '1.6.1') { throw 'Wrong build version.' }
$updated = [regex]::Replace($entry.Value, '(?m)^  authorName:[^\r\n]*', '  authorName: Swiftfingers')
$updated = [regex]::Replace($updated, '(?ms)^  description:.*?(?=^  gameVersion:)', "  description: Standalone trophy kill tracking with optional dynamic MinimalStatusEffects placement.`r`n")
$updated = [regex]::Replace($updated, '(?m)^    minor: \d+', '    minor: 6')
$updated = [regex]::Replace($updated, '(?m)^    patch: \d+', '    patch: 1')
$updatedYaml = $yaml.Substring(0,$entry.Index) + $updated + $yaml.Substring($entry.Index + $entry.Length)
if ([IO.File]::ReadAllText($yamlPath) -ne $yaml) { throw 'Profile changed during installation.' }
Copy-Item -LiteralPath $source -Destination "$target.update"
# Retain the memory-mapped original outside BepInEx so the current game can continue.
Move-Item -LiteralPath $target -Destination "$backup/loaded-TrophyPercent.dll"
try { Move-Item -LiteralPath "$target.update" -Destination $target }
catch { Move-Item -LiteralPath "$backup/loaded-TrophyPercent.dll" -Destination $target; throw }
foreach ($file in @('manifest.json','README.md','CHANGELOG.md','icon.png')) {
    Copy-Item -LiteralPath (Join-Path $package.FullName $file) -Destination $folder -Force
}
[IO.File]::WriteAllText($yamlPath,$updatedYaml,(New-Object Text.UTF8Encoding($false)))
if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $source).Hash) { throw 'Installed DLL checksum mismatch.' }
Write-Output "Installed TrophyPercent 1.6.1 in $profile. Original backed up to $backup. Restart Valheim to load it."
