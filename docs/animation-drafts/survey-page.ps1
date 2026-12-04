param(
    [Parameter(Mandatory=$true)][string]$SurveyCsv,
    [string]$OutputPath = ''
)
# Builds dust-survey.html from the private stand dusting survey
# (tests/StandDustSurvey.cs): each family's tip-zone match coefficient for every
# hammer piece and stand item at each staged height, with the posture gate.
$ErrorActionPreference='Stop'
if (-not $OutputPath) { $OutputPath = Join-Path $PSScriptRoot 'dust-survey.html' }
$families = 'flicks','broad','rim','wipe','overhead'
$rows = foreach ($r in Import-Csv -LiteralPath $SurveyCsv) {
    if ($r.band -eq 'none') { continue }
    $scores = foreach ($f in $families) { [math]::Round([double]$r.$f, 2) }
    $allowed = foreach ($f in $families) { [int]($r."${f}Allowed" -eq '1') }
    ,@($r.group, $r.label, $r.prefab, $r.category, $r.currentKind, [double]$r.stagedHeight, $r.band, $r.mount, $r.shape,
       ('{0:F2} x {1:F2} x {2:F2}' -f [double]$r.sizeX, [double]$r.sizeY, [double]$r.sizeZ), $r.chosen, $scores, $allowed)
}
$json = ConvertTo-Json -InputObject @($rows) -Compress -Depth 4
$html = @'
<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Dusting Match Survey</title><style>
:root{--bg:#f6f4ef;--fg:#1f2328;--muted:#5b6470;--panel:#fff;--line:#d9d4ca;--good:#2f7d4a;--mid:#b07a12;--poor:#b3412f;--chip:#ece7dc}
@media (prefers-color-scheme:dark){:root:not([data-theme="light"]){--bg:#15191d;--fg:#e6e6e6;--muted:#a3abb5;--panel:#1d242b;--line:#33404b;--good:#58b97a;--mid:#d9a441;--poor:#e0705e;--chip:#26303a}}
:root[data-theme="dark"]{--bg:#15191d;--fg:#e6e6e6;--muted:#a3abb5;--panel:#1d242b;--line:#33404b;--good:#58b97a;--mid:#d9a441;--poor:#e0705e;--chip:#26303a}
*{box-sizing:border-box}body{font:14px/1.45 system-ui,sans-serif;background:var(--bg);color:var(--fg);margin:0 auto;padding:16px;max-width:1200px}
h1{font-size:20px;margin:0 0 4px}h2{font-size:16px;margin:24px 0 8px}p{color:var(--muted);margin:4px 0 12px;max-width:820px}
.controls{display:flex;flex-wrap:wrap;gap:8px;margin:12px 0}select,input{font:inherit;padding:6px 8px;background:var(--panel);color:var(--fg);border:1px solid var(--line);border-radius:6px}
input[type=search]{flex:1 1 220px}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:10px}
.card{background:var(--panel);border:1px solid var(--line);border-radius:8px;padding:10px 12px}.card b{font-size:15px}.card .n{font-size:22px;font-variant-numeric:tabular-nums}
.card small{color:var(--muted);display:block}.wrap{overflow-x:auto;border:1px solid var(--line);border-radius:8px;background:var(--panel)}
table{border-collapse:collapse;width:100%;font-variant-numeric:tabular-nums}th,td{padding:5px 8px;border-bottom:1px solid var(--line);text-align:left;white-space:nowrap}
th{position:sticky;top:0;background:var(--panel);cursor:pointer;font-weight:600}td.s{text-align:right}
.g{color:var(--good)}.m{color:var(--mid)}.p{color:var(--poor)}.x{color:var(--muted);text-decoration:line-through;opacity:.6}.c{font-weight:700;text-decoration:underline}
.chip{background:var(--chip);border-radius:4px;padding:1px 6px;font-size:12px}.muted{color:var(--muted)}#more{margin:10px 0}button{font:inherit;padding:6px 12px;border-radius:6px;border:1px solid var(--line);background:var(--panel);color:var(--fg);cursor:pointer}
</style></head><body>
<h1>Stand dusting: which displays each stroke fits</h1>
<p>For each stroke family, the zone the feather tip sweeps while touching is laid on the display's reachable window and scored by how much of it rides real surface (1 = the fan stays on the surface throughout, 0 = all air), times how little the stroke had to shrink to fit. Every hammer piece outside walls, floors and roofs, and every item an item stand accepts, was staged at several heights. <span class="x">Struck</span> scores are strokes her posture does not perform cleanly there; the <span class="c">underlined</span> one is what she would pick for this seed.</p>
<div class="cards" id="cards"></div>
<h2>All displays</h2>
<div class="controls">
<input type="search" id="q" placeholder="Search name, prefab or type">
<select id="group"><option value="">All groups</option><option>piece</option><option>wall stand</option><option>floor stand</option></select>
<select id="height"><option value="">All heights</option></select>
<select id="fam"><option value="">Sort by best allowed</option></select>
<select id="kind"><option value="">Eligible and not</option><option value="yes">Dusted today</option><option value="no">Not dusted today</option></select>
</div>
<div class="wrap"><table><thead><tr><th>Display</th><th>Group</th><th>Type</th><th>Staged</th><th>Band</th><th>Shape</th><th>Size (m)</th><th class="fh">flicks</th><th class="fh">broad</th><th class="fh">rim</th><th class="fh">wipe</th><th class="fh">overhead</th></tr></thead><tbody id="rows"></tbody></table></div>
<div id="more"></div>
<script>
const F=['flicks','broad','rim','wipe','overhead'],D=__DATA__;
const cls=v=>v>=.6?'g':v>=.45?'m':'p',best=r=>Math.max(...r[11].map((v,i)=>r[12][i]?v:-1));
const heights=[...new Set(D.map(r=>r[5]))].sort((a,b)=>a-b);
for(const h of heights){const o=document.createElement('option');o.value=h;o.textContent=h.toFixed(2)+' m';height.append(o)}
for(const f of F){const o=document.createElement('option');o.value=f;o.textContent='Sort by '+f;fam.append(o)}
const cards=document.getElementById('cards');
for(const [i,f] of F.entries()){const ok=D.filter(r=>r[12][i]),good=ok.filter(r=>r[11][i]>=.6);
 const names=[...new Set(good.filter(r=>r[0]=='piece'&&!r[4]).sort((a,b)=>b[11][i]-a[11][i]).map(r=>r[1]))].slice(0,5).join(', ');
 cards.insertAdjacentHTML('beforeend',`<div class="card"><b>${f}</b><div class="n">${good.length} <span class="muted" style="font-size:13px">of ${ok.length} allowed placements fit</span></div><small>${names?'New pieces it fits: '+names:''}</small></div>`)}
let shown=200;
function draw(){const q=document.getElementById('q').value.toLowerCase(),g=group.value,h=height.value,f=F.indexOf(fam.value),k=kind.value;
 let rows=D.filter(r=>(!q||(r[1]+' '+r[2]+' '+r[3]).toLowerCase().includes(q))&&(!g||r[0]==g)&&(!h||r[5]==h)&&(!k||(k=='yes')==!!r[4]));
 rows.sort((a,b)=>f>=0?((b[12][f]?b[11][f]:-1)-(a[12][f]?a[11][f]:-1)):best(b)-best(a));
 const esc=s=>String(s).replace(/[&<>]/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;'}[c]));
 document.getElementById('rows').innerHTML=rows.slice(0,shown).map(r=>`<tr><td>${esc(r[1])} <span class="muted">${esc(r[2])}</span>${r[4]?' <span class="chip">'+esc(r[4])+'</span>':''}</td><td>${r[0]}</td><td>${esc(r[3])}</td><td class="s">${r[5].toFixed(2)}</td><td>${r[6]}</td><td>${r[8]}</td><td class="s">${r[9]}</td>`+
  r[11].map((v,i)=>`<td class="s ${r[12][i]?cls(v):'x'}${r[12][i]&&F[i]==r[10]?' c':''}">${v.toFixed(2)}</td>`).join('')+'</tr>').join('');
 document.getElementById('more').innerHTML=rows.length>shown?`<button onclick="shown+=400;draw()">Show more (${rows.length-shown} hidden)</button>`:`<span class="muted">${rows.length} placements</span>`}
for(const id of ['q','group','height','fam','kind'])document.getElementById(id).addEventListener('input',()=>{shown=200;draw()});
draw();
</script></body></html>
'@
$html = $html.Replace('__DATA__', $json)
[IO.File]::WriteAllText($OutputPath, $html, (New-Object Text.UTF8Encoding($false)))
Write-Output ("Wrote {0} placements to {1}" -f @($rows).Count, $OutputPath)
