# Create a portable HTML comparison from the files reported by Preview.ps1.
param([string]$After='out/F12-after', [string]$Before='out/F12-before', [string]$Output='out/F12-review.html')
$ErrorActionPreference='Stop'
function Get-PreviewData([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        return 'data:image/png;base64,'+[Convert]::ToBase64String([IO.File]::ReadAllBytes($Path))
    }
}
$pages = foreach ($line in (Get-Content -LiteralPath (Join-Path $After 'layout.txt') -Encoding utf8)) {
    $file = ($line -split '\.png',2)[0]+'.png'
    $current = Get-PreviewData (Join-Path $After $file)
    if (!$current) { throw "Missing $file" }
    $old = Get-PreviewData (Join-Path $Before $file)
    $full = if ($line.Contains('scroll ')) { Get-PreviewData (Join-Path $After "full/$file") }
    [ordered]@{name=[IO.Path]::GetFileNameWithoutExtension($file);after=$current;before=$old;full=$full}
}
$template=@'
<!doctype html><html lang="zh-CN"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>F12 汉化工作台 · 界面对照</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#0e131b;color:#e8eef6;font:14px/1.6 "Microsoft YaHei UI",sans-serif;display:grid;grid-template-columns:238px minmax(0,1fr);height:100vh}
aside{background:#171e29;padding:18px;display:flex;flex-direction:column;gap:12px}h1{font-size:18px;margin:0}p{margin:0;color:#a7b7ca;font-size:13px}
aside,main{min-height:0}nav{overflow:auto;scrollbar-width:thin;scrollbar-color:#394658 transparent}
button,input{color:inherit;font:inherit;border:1px solid #394759;background:#243143;border-radius:6px;padding:6px 12px;cursor:pointer}
input{width:100%;cursor:text}button:hover{background:#344861}button:disabled{opacity:.38;cursor:default}button[aria-pressed=true]{color:#16191c;background:#ffb36e;border-color:#ffb36e}
nav button{display:block;text-align:left;border:0;width:100%;background:none;color:#c4d1e1;padding:7px 9px}
main{display:flex;flex-direction:column}header{padding:15px 22px;border-bottom:1px solid #313d4e;display:flex;gap:7px;align-items:center;flex-wrap:wrap}strong{margin-right:auto;font-size:17px}
section{overflow:auto;padding:15px;display:flex;gap:18px;justify-content:center;align-items:start}figure{margin:0;text-align:center;min-width:0}figcaption{margin-bottom:8px;font-size:13px;color:#a8b9cc}figure:last-child figcaption{color:#ffb36e}
img{max-width:100%;max-height:calc(100vh - 140px);border-radius:8px;cursor:zoom-in}section.zoom{display:block}section.zoom img{max-height:none;cursor:zoom-out}section.zoom figure{margin-bottom:24px}
@media(max-width:760px){body{grid-template-columns:1fr;grid-template-rows:180px 1fr}aside{padding:8px;gap:4px}aside p{display:none}header{padding:8px}strong{width:100%}section{display:block}img{max-height:none}}
</style>
<aside><h1>F12 汉化工作台</h1><p id="stats"></p><input placeholder="筛选页面或序号" id="search" aria-label="筛选页面"><nav></nav>
<p>用 ← → 翻页，点击图片放大。<br>离线执行 C# 绘制方法，使用示例数据和模拟控件。字体、滚动与游戏内可能有差异。长图使用加高视口。</p></aside>
<main><header><strong></strong><button id="prev">←</button><button id="next">→</button><button id="after">新版</button><button id="compare">前后对比</button><button id="full">长图</button></header><section></section></main>
<script>
const pages=__DATA__, $=q=>document.querySelector(q), nav=$('nav'), area=$('section');
let index=pages.findIndex(p=>p.name.startsWith('05-')),mode='compare',list=[];
$('#stats').textContent=pages.length+' 个状态 · '+pages.filter(p=>p.before).length+' 组对比';
function display(i){
 index=Math.max(0,i);const p=pages[index],view=mode==='compare'&&p.before?'compare':mode==='full'&&p.full?'full':'after';
 for(const id of ['compare','after','full'])$('#'+id).setAttribute('aria-pressed',view===id);
 $('#compare').disabled=!p.before;$('#full').disabled=!p.full;
 $('strong').textContent=p.name.replace('-', '   ·   ');area.replaceChildren();area.classList.toggle('zoom',view==='full');
 function add(src,label){
 const f=document.createElement('figure'),cap=document.createElement('figcaption'),img=new Image();
 cap.textContent=label;img.alt=p.name+' '+label;img.src=src;img.onclick=()=>area.classList.toggle('zoom');f.append(cap,img);area.append(f);
 }
 if(view==='compare')add(p.before,'调整前');
 add(view==='full'?p.full:p.after,view==='full'?'新版 · 加高视口':'调整后');
 for(const b of nav.children)b.setAttribute('aria-pressed',+b.value===index);
 const active=nav.querySelector('[aria-pressed=true]');if(active)active.scrollIntoView({block:'nearest'});
 area.scrollTop=0;
}
function filter(){
 const q=$('#search').value.trim().toLowerCase();list=[];nav.replaceChildren();
 pages.forEach((p,i)=>{if(!p.name.toLowerCase().includes(q))return;
 list.push(i);const b=document.createElement('button');b.value=i;b.textContent=p.name.replace('-','   ');b.onclick=()=>display(i);nav.append(b)});
 if(list.length)display(list.includes(index)?index:list[0]);else nav.textContent='没有匹配的页面';
}
function move(delta){if(list.length)display(list[(list.indexOf(index)+delta+list.length)%list.length])}
$('#search').oninput=filter;$('#prev').onclick=()=>move(-1);$('#next').onclick=()=>move(1);
for(const id of ['after','compare','full'])$('#'+id).onclick=()=>{mode=id;display(index)};
document.onkeydown=e=>{if(e.target.tagName!=='INPUT' && ['ArrowLeft','ArrowRight'].includes(e.key))move(e.key==='ArrowLeft'?-1:1)};
filter();
</script></html>
'@
$json=ConvertTo-Json -InputObject @($pages) -Compress -Depth 3
[IO.File]::WriteAllText([IO.Path]::GetFullPath($Output),$template.Replace('__DATA__',$json.Replace('<','\u003c')))
Write-Output "Gallery: $Output ($($pages.Count) scenes)"
