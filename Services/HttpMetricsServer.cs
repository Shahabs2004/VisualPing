using System.Net;
using System.Text;

namespace VisualPing.Services;

public sealed class HttpMetricsServer : IDisposable
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private Func<string>? _metricsProvider;
    private Func<string>? _chartsProvider;
    private int _port;

    public bool IsRunning => _listener is not null && _listener.IsListening;

    public void Start(int port, Func<string> metricsProvider, Func<string> chartsProvider)
    {
        Stop();
        if (port < 1 || port > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        _metricsProvider = metricsProvider;
        _chartsProvider = chartsProvider;
        _port = port;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
        _cts = null;
        _loop = null;
    }

    private async Task LoopAsync(CancellationToken token)
    {
        var listener = _listener;
        if (listener is null) return;
        while (!token.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext? ctx = null;
            try
            {
                ctx = await listener.GetContextAsync().WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                if (token.IsCancellationRequested) break;
                continue;
            }

            _ = Task.Run(() => Handle(ctx), token);
        }
    }

    private void Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            if (path == "/health")
            {
                var bytes = Encoding.UTF8.GetBytes("ok");
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/plain";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            else if (path == "/metrics")
            {
                var text = _metricsProvider?.Invoke() ?? string.Empty;
                var bytes = Encoding.UTF8.GetBytes(text);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/plain; version=0.0.4";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            else if (path == "/api/charts")
            {
                var text = _chartsProvider?.Invoke() ?? "[]";
                var bytes = Encoding.UTF8.GetBytes(text);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            else
            {
                var bytes = Encoding.UTF8.GetBytes(DashboardHtml);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
        }
        catch
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes("error");
                ctx.Response.StatusCode = 500;
                ctx.Response.ContentType = "text/plain";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            catch { }
        }
        finally
        {
            try { ctx.Response.Close(); } catch { }
        }
    }

    public void Dispose() => Stop();

    private const string DashboardHtml = @"<!DOCTYPE html>
<html><head><meta charset='utf-8'><title>VisualPing</title>
<style>
body{font-family:Segoe UI,Arial,sans-serif;background:#0f172a;color:#e2e8f0;margin:16px}
h1{font-size:20px;margin:0 0 12px}
.bar{display:flex;gap:8px;align-items:center;margin:0 0 12px}
.bar button{background:#1e293b;color:#cbd5e1;border:1px solid #334155;border-radius:6px;padding:5px 10px;font-size:12px;cursor:pointer}
.bar button.active{background:#334155;color:#ffffff;border-color:#60a5fa}
.card{background:#1e293b;border:1px solid #334155;border-radius:8px;padding:12px;margin:0 0 12px}
.row{display:flex;gap:12px;flex-wrap:wrap}
canvas{background:#0f172a;border-radius:4px;display:block}
.title{font-weight:600;font-size:14px;margin-bottom:2px}
.meta{font-size:12px;color:#94a3b8;margin:4px 0 6px}
.legend{display:flex;gap:10px;flex-wrap:wrap;font-size:11px;color:#cbd5e1;margin-top:6px}
.chip{display:flex;align-items:center;gap:4px}
.sw{width:9px;height:9px;border-radius:2px}
.hidden{display:none}
</style></head><body>
<h1>VisualPing live dashboard</h1>
<div id='groups' class='bar'></div>
<div id='tabs' class='bar'></div>
<div class='bar'>
<span class='meta'>Show:</span>
<button id='bHeat'>Heatmap</button>
<button id='bSpike'>Spike</button>
<button id='bBars'>Bars</button>
<button id='bBoth'>Both</button>
</div>
<div id='charts' class='row'></div>
<script>
var mode=localStorage.getItem('vp-mode')||'both';
if(mode==='line'){mode='spike';}
var selectedTab=localStorage.getItem('vp-tab')||'All';
var selectedGroup=localStorage.getItem('vp-group')||'All';
var allGroups=[];
var visibleTabs=[];
var cards=new Map();
var signature='';

function applyMode(){
  document.getElementById('bHeat').className=(mode==='heat'?'active':'');
  document.getElementById('bSpike').className=(mode==='spike'?'active':'');
  document.getElementById('bBars').className=(mode==='bars'?'active':'');
  document.getElementById('bBoth').className=(mode==='both'?'active':'');
  cards.forEach(function(card){
    card.heat.className=(mode==='spike'||mode==='bars')?'hidden':'';
    card.spike.className=(mode==='heat'||mode==='bars')?'hidden':'';
    card.bars.className=(mode==='heat'||mode==='spike')?'hidden':'';
    var tabVisible=(selectedGroup==='All'||card.tabGroup===selectedGroup)&&(selectedTab==='All'||card.tabKey===selectedTab);
    card.root.style.display=tabVisible?'':'none';
  });
}

function setMode(next){
  mode=next;
  localStorage.setItem('vp-mode',next);
  applyMode();
}

function setTab(next){
  selectedTab=next;
  localStorage.setItem('vp-tab',next);
  renderTabs();
  applyMode();
}

function tabsForGroup(){
  return allTabs.filter(function(t){return selectedGroup==='All'||t.group===selectedGroup;});
}

function setGroup(next){
  selectedGroup=next;
  localStorage.setItem('vp-group',next);
  if(selectedTab!=='All'&&!tabsForGroup().some(function(t){return t.key===selectedTab;})){
    selectedTab='All';
    localStorage.setItem('vp-tab','All');
  }
  renderGroups();
  renderTabs();
  applyMode();
}

function renderGroups(){
  var el=document.getElementById('groups');
  el.textContent='';
  var all=document.createElement('button');
  all.textContent='All groups';
  all.className=(selectedGroup==='All'?'active':'');
  all.onclick=function(){setGroup('All');};
  el.appendChild(all);
  allGroups.forEach(function(g){
    var b=document.createElement('button');
    b.textContent=g;
    b.className=(selectedGroup===g?'active':'');
    b.onclick=function(){setGroup(g);};
    el.appendChild(b);
  });
}

function renderTabs(){
  var el=document.getElementById('tabs');
  el.textContent='';
  var tabs=tabsForGroup();
  var all=document.createElement('button');
  all.textContent='All tabs';
  all.className=(selectedTab==='All'?'active':'');
  all.onclick=function(){setTab('All');};
  el.appendChild(all);
  tabs.forEach(function(t){
    var b=document.createElement('button');
    b.textContent=t.label;
    b.className=(selectedTab===t.key?'active':'');
    b.onclick=function(){setTab(t.key);};
    el.appendChild(b);
  });
}

function tabKey(c){return (c.group||'')+'|'+(c.name||'');}

function keyOf(c){return (c.tabGroup||'')+'|'+(c.group||'')+'|'+c.target+'|'+c.name+'|'+c.probe;}

function makeCard(c){
  const root=document.createElement('div');root.className='card';
  const title=document.createElement('div');title.className='title';root.appendChild(title);
  const meta=document.createElement('div');meta.className='meta';root.appendChild(meta);
  const heat=document.createElement('canvas');heat.width=420;heat.height=160;root.appendChild(heat);
  const spike=document.createElement('canvas');spike.width=420;spike.height=120;root.appendChild(spike);
  const bars=document.createElement('canvas');bars.width=420;bars.height=120;root.appendChild(bars);
  const legend=document.createElement('div');legend.className='legend';root.appendChild(legend);
  const card={key:keyOf(c),tabGroup:c.tabGroup||'',tabKey:tabKey(c),root:root,title:title,meta:meta,heat:heat,spike:spike,bars:bars,legend:legend};
  cards.set(card.key,card);
  return card;
}

function drawHeat(canvas,c){
  const ctx=canvas.getContext('2d');
  const w=canvas.width,h=canvas.height;
  ctx.fillStyle='#0f172a';ctx.fillRect(0,0,w,h);
  const cell=6;
  const cols=Math.floor(w/cell);
  const rows=Math.floor(h/cell);
  if(cols<1||rows<1){return;}
  const samples=c.samples.slice(-cols*rows);
  for(let i=0;i<samples.length;i++){
    ctx.fillStyle=c.palette[samples[i][1]]||'#ff0000';
    ctx.fillRect((i%cols)*cell,Math.floor(i/cols)*cell,cell,cell);
  }
  if(samples.length>0){
    const last=samples.length-1;
    ctx.strokeStyle='#ffffff';ctx.lineWidth=1.5;
    ctx.strokeRect((last%cols)*cell+0.75,Math.floor(last/cols)*cell+0.75,cell-1.5,cell-1.5);
  }
}

function drawLine(canvas,c){
  const ctx=canvas.getContext('2d');
  const w=canvas.width,h=canvas.height;
  ctx.fillStyle='#0f172a';ctx.fillRect(0,0,w,h);
  const pts=c.samples.filter(function(s){return s[0]!==null;});
  if(pts.length<2){return;}
  let min=Math.min.apply(null,pts.map(function(s){return s[0];}));
  let max=Math.max.apply(null,pts.map(function(s){return s[0];}));
  if(max-min<0.001){min-=1;max+=1;}
  const pad=6;const cw=w-2*pad;const ch=h-2*pad;
  ctx.strokeStyle='#60a5fa';ctx.lineWidth=1.5;ctx.beginPath();
  pts.forEach(function(s,i){
    const x=pad+i/(pts.length-1)*cw;
    const y=pad+ch-((s[0]-min)/(max-min))*ch;
    if(i===0){ctx.moveTo(x,y);}else{ctx.lineTo(x,y);}
  });
  ctx.stroke();
}

function drawBars(canvas,c){
  const ctx=canvas.getContext('2d');
  const w=canvas.width,h=canvas.height;
  ctx.fillStyle='#0f172a';ctx.fillRect(0,0,w,h);
  const samples=c.samples.slice(-120);
  if(samples.length===0){return;}
  let max=0;
  samples.forEach(function(s){if(s[0]!==null&&s[0]>max){max=s[0];}});
  if(max<=0){max=1;}
  const pad=6;const cw=w-2*pad;const ch=h-2*pad;
  ctx.strokeStyle='#334155';ctx.lineWidth=1;
  ctx.beginPath();ctx.moveTo(pad,pad+ch+0.5);ctx.lineTo(pad+cw,pad+ch+0.5);ctx.stroke();
  const step=cw/samples.length;
  const barWidth=Math.max(1,step-1);
  samples.forEach(function(s,i){
    const x=pad+i*step;
    const height=s[0]===null?ch:Math.max(1,(s[0]/max)*ch);
    ctx.fillStyle=c.palette[s[1]]||'#ff0000';
    ctx.fillRect(x,pad+ch-height,barWidth,height);
  });
}

function fillLegend(el,c){
  if(el.childElementCount===c.legend.length){return;}
  el.textContent='';
  c.legend.forEach(function(item){
    const chip=document.createElement('span');chip.className='chip';
    const sw=document.createElement('span');sw.className='sw';sw.style.background=item.c;
    const label=document.createElement('span');label.textContent=item.label;
    chip.appendChild(sw);chip.appendChild(label);el.appendChild(chip);
  });
}

async function refresh(){
  const root=document.getElementById('charts');
  try{
    const r=await fetch('/api/charts');
    if(!r.ok){throw new Error('HTTP '+r.status);}
    const data=await r.json();
    if(!Array.isArray(data)){throw new Error('Bad data');}
    if(data.length===0){
      cards.clear();signature='';
      root.textContent='No charts yet. Start monitoring in the app.';
      return;
    }
    allGroups=[...new Set(data.map(function(c){return c.tabGroup;}).filter(Boolean))];
    if(allGroups.indexOf(selectedGroup)===-1&&selectedGroup!=='All'){selectedGroup='All';localStorage.setItem('vp-group','All');}
    allTabs=[];
    var seen={};
    data.forEach(function(c){
      var k=tabKey(c);
      if(!seen[k]){seen[k]=true;allTabs.push({key:k,label:c.name||c.target,group:c.group||''});}
    });
    if(selectedTab!=='All'&&!tabsForGroup().some(function(t){return t.key===selectedTab;})){selectedTab='All';localStorage.setItem('vp-tab','All');}
    renderGroups();
    renderTabs();
    const keys=data.map(keyOf).join(';');
    if(keys!==signature){
      signature=keys;cards.clear();root.textContent='';
    }
    data.forEach(function(c){
      let card=cards.get(keyOf(c));
      if(!card){card=makeCard(c);root.appendChild(card.root);}
      card.title.textContent=c.name||c.target;
      card.meta.textContent=(c.tabGroup?c.tabGroup+' / ':'')+(c.group?c.group+' - ':'')+c.target+' - '+c.probe+' - '+c.samples.length+' samples';
      fillLegend(card.legend,c);
      drawHeat(card.heat,c);
      drawLine(card.spike,c);
      drawBars(card.bars,c);
    });
    applyMode();
  }catch(e){
    root.textContent='Cannot load charts: '+e.message;
  }
}

document.getElementById('bHeat').onclick=function(){setMode('heat');};
document.getElementById('bSpike').onclick=function(){setMode('spike');};
document.getElementById('bBars').onclick=function(){setMode('bars');};
document.getElementById('bBoth').onclick=function(){setMode('both');};
refresh();setInterval(refresh,2000);
</script></body></html>";
}
