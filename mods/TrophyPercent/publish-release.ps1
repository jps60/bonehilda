param([string]$Version = '1.6.2')
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $root
try {
    if (git diff --name-only HEAD -- mods/TrophyPercent tools/CompatibilityCheck) { throw 'Commit the release source first.' }
    $head = (git rev-parse HEAD).Trim()
    $branch = (git branch --show-current).Trim()
    $remote = (git ls-remote origin "refs/heads/$branch") -split '\s+'
    if ($remote[0] -ne $head) { throw 'Push the source before publishing.' }
    $zip = "$root/dist/TrophyPercent-$Version.zip"
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    $credentials = @{}
    $result = "protocol=https`nhost=github.com`n`n" | git -c credential.interactive=never credential fill 2>$null
    foreach ($line in $result) { if ($line -match '^([^=]+)=(.*)$') { $credentials[$matches[1]] = $matches[2] } }
    if (-not $credentials.password) { throw 'GitHub credential unavailable.' }
    $headers = @{ Authorization=('Bearer ' + $credentials.password); Accept='application/vnd.github+json'; 'User-Agent'='TrophyPercent-release' }
    $api = 'https://api.github.com/repos/jps60/bonehilda'
    $tag = "trophypercent-v$Version"
    $body = @{ tag_name=$tag; target_commitish=$head; name="TrophyPercent $Version"; body=([IO.File]::ReadAllText("$PSScriptRoot/CHANGELOG.md") + "`n`nStandalone replacement. In-game validation pending; current Valheim session was preserved.`n`nSHA-256: $hash"); draft=$true; prerelease=$true } | ConvertTo-Json
    $release = Invoke-RestMethod -Method Post -Uri "$api/releases" -Headers $headers -ContentType 'application/json' -Body $body
    $upload = ($release.upload_url -replace '\{.*$','') + '?name=' + [Uri]::EscapeDataString([IO.Path]::GetFileName($zip))
    $asset = Invoke-RestMethod -Method Post -Uri $upload -Headers $headers -ContentType 'application/zip' -InFile $zip
    if ($asset.digest -and $asset.digest -ne ('sha256:' + $hash.ToLowerInvariant())) { throw 'Upload hash mismatch.' }
    $release = Invoke-RestMethod -Method Patch -Uri "$api/releases/$($release.id)" -Headers $headers -ContentType 'application/json' -Body '{"draft":false,"make_latest":"false"}'
    $public = Invoke-RestMethod -Uri "$api/releases/tags/$tag" -Headers @{ 'User-Agent'='TrophyPercent-public-verification' }
    $download = @($public.assets | Where-Object name -eq ([IO.Path]::GetFileName($zip)))[0].browser_download_url
    if ($public.draft -or -not $download) { throw 'Release is not public.' }
    $verified = "$root/.tools/release-verification/TrophyPercent-$Version.zip"
    Invoke-WebRequest -UseBasicParsing -Uri $download -OutFile $verified
    if ((Get-FileHash -LiteralPath $verified).Hash -ne $hash) { throw 'Public download mismatch.' }
    Write-Output "Published and SHA-256 verified: $($release.html_url)"
} finally {
    if ($credentials) { $credentials.Clear() }
    Remove-Variable result,headers -ErrorAction SilentlyContinue
    Pop-Location
}
