param(
    [Parameter(Mandatory=$true)][string]$InputDirectory,
    [Parameter(Mandatory=$true)][string]$FfmpegPath,
    [string]$OutputDirectory = ''
)
# Encodes the private stand/decoration dusting capture (tests/StandDustCapture.cs)
# into silent MP4s, copies plan/measurement text and rebuilds dust-review.html.
$ErrorActionPreference='Stop'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot 'captures' }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
# The fully refined reference clip leads; the rest follow alphabetically.
$clips = @(Get-ChildItem -LiteralPath $InputDirectory -Filter 'dust-*-000.png' | ForEach-Object { $_.Name -replace '-000\.png$','' } |
    Sort-Object @{ Expression = { $_ -ne 'dust-table-stand-sword' } }, @{ Expression = { $_ } })
if (-not $clips) { throw 'No dust capture frames found.' }
$plans = @{}
foreach ($line in [IO.File]::ReadAllLines((Join-Path $InputDirectory 'dust-plans.txt'))) {
    $split = $line.IndexOf(': '); if ($split -gt 0) { $plans['dust-' + $line.Substring(0,$split)] = $line.Substring($split + 2) }
}
$media = [ordered]@{}
foreach ($clip in $clips) {
    $outputPath = Join-Path $OutputDirectory "$clip.mp4"
    & $FfmpegPath -hide_banner -loglevel error -y -framerate 30 -i (Join-Path $InputDirectory "$clip-%03d.png") -an -c:v libx264 -crf 23 -pix_fmt yuv420p -movflags +faststart $outputPath
    if ($LASTEXITCODE -ne 0) { throw "Failed to encode $clip" }
    $media[$clip] = @{ video = [Convert]::ToBase64String([IO.File]::ReadAllBytes($outputPath)); plan = [string]$plans[$clip] }
}
$json = $media | ConvertTo-Json -Compress
$html = @'
<!doctype html><html><head><meta charset="utf-8"><title>Stand Dusting Review</title><meta name="viewport" content="width=device-width,initial-scale=1"><style>
:root{--bg:#f6f4ef;--fg:#1f2328;--muted:#5b6470;--panel:#fff;--line:#d9d4ca}
@media (prefers-color-scheme:dark){:root{--bg:#15191d;--fg:#e6e6e6;--muted:#a3abb5;--panel:#1d242b;--line:#33404b}}
body{font:14px/1.45 system-ui,sans-serif;background:var(--bg);color:var(--fg);margin:0;padding:16px;max-width:1000px}
h1{font-size:20px;margin:0 0 6px}select{font:inherit;padding:6px;background:var(--panel);color:var(--fg);border:1px solid var(--line);border-radius:6px;max-width:100%}
video{display:block;width:100%;background:#1b242b;margin-top:10px;border-radius:6px}code{display:block;white-space:pre-wrap;background:var(--panel);border:1px solid var(--line);border-radius:6px;padding:8px;margin-top:10px;font-size:12px}
p,small{color:var(--muted)}</style></head><body><h1>Bonehilda: stand and decoration dusting review</h1>
<select id="clip"></select><video id="video" controls loop muted playsinline></video><code id="plan"></code>
<p>Left: profile from her right. Middle: front three-quarter. Right: close top-down view of the display. Native Valheim skeleton, outfit, feather duster, placed pieces and displayed items, posed by the production draft code, one engine frame per video frame at 30 fps.</p>
<small>Muted private-world capture. Idle stance on a stationary stage; this is not an approach, navigation or multiplayer test. Displays use real equipment; the path is snapped to the visible mesh with a 1.8 cm feather clearance.</small>
<script>
const clips=__MEDIA__,pick=document.getElementById('clip'),video=document.getElementById('video');
for(const id of Object.keys(clips)){const o=document.createElement('option');o.value=id;o.textContent=id.replace(/^dust-/,'').replaceAll('-',' ');pick.append(o)}
function choose(){video.src='data:video/mp4;base64,'+clips[pick.value].video;document.getElementById('plan').textContent=clips[pick.value].plan||'';video.play().catch(()=>{})}
pick.onchange=choose;choose();
</script></body></html>
'@
$html = $html.Replace('__MEDIA__', $json)
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'dust-review.html'), $html, (New-Object Text.UTF8Encoding($false)))
Copy-Item -LiteralPath (Join-Path $InputDirectory 'dust-measurements.csv'), (Join-Path $InputDirectory 'dust-plans.txt') -Destination $OutputDirectory -Force
Write-Output ("Encoded {0} dusting clips and dust-review.html." -f $clips.Count)
