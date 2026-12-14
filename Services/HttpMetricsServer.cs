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
.card{background:#1e293b;border:1px solid #334155;border-radius:8px;padding:12px;margin:0 0 12px}
.row{display:flex;gap:12px;flex-wrap:wrap}
canvas{background:#0f172a;border-radius:4px}
.title{font-weight:600;font-size:14px;margin-bottom:4px}
.meta{font-size:12px;color:#94a3b8;margin-top:4px}
</style></head><body>
<h1>VisualPing live dashboard</h1>
<div id='charts' class='row'></div>
<script>
async function refresh(){
  const root=document.getElementById('charts');
  try{
    const r=await fetch('/api/charts');
    if(!r.ok){throw new Error('HTTP '+r.status);}
    const data=await r.json();
    if(!Array.isArray(data)){throw new Error('Bad data');}
    root.innerHTML='';
    if(data.length===0){
      root.textContent='No charts yet. Start monitoring in the app.';
      return;
    }
    data.forEach(c=>{
      const card=document.createElement('div');card.className='card';
      const title=document.createElement('div');title.className='title';title.textContent=c.name||c.target;card.appendChild(title);
      const canvas=document.createElement('canvas');canvas.width=420;canvas.height=160;card.appendChild(canvas);
      const meta=document.createElement('div');meta.className='meta';meta.textContent=c.target+' - '+c.probe+' - '+c.samples.length+' samples';card.appendChild(meta);
      root.appendChild(card);
      const ctx=canvas.getContext('2d');
      ctx.fillStyle='#0f172a';ctx.fillRect(0,0,canvas.width,canvas.height);
      const pts=c.samples.filter(s=>s.ok&&s.lat!==null);
      if(pts.length<2){return;}
      let min=Math.min(...pts.map(s=>s.lat)),max=Math.max(...pts.map(s=>s.lat));
      if(max-min<0.001){min-=1;max+=1;}
      const pad=6;const w=canvas.width-2*pad;const ch=canvas.height-2*pad;
      ctx.strokeStyle='#60a5fa';ctx.lineWidth=1.5;ctx.beginPath();
      pts.forEach((s,i)=>{
        const x=pad+i/(pts.length-1)*w;
        const y=pad+ch-((s.lat-min)/(max-min))*ch;
        if(i===0)ctx.moveTo(x,y);else ctx.lineTo(x,y);
      });
      ctx.stroke();
    });
  }catch(e){
    root.textContent='Cannot load charts: '+e.message;
  }
}
refresh();setInterval(refresh,2000);
</script></body></html>";
}
