using System.Text.Json;
using System.Windows;

namespace Selkie.App.Views;

/// <summary>
/// Captures bounded element descriptions and viewport layout hints without collecting form values.
/// </summary>
public partial class StudioWindow
{
    private async void PickElement(object sender, RoutedEventArgs e)
    {
        if (_picking) return;
        var browser = _web?.CoreWebView2;
        if (browser == null) { Notice.Text = "Open a preview first."; return; }
        _picking = true;
        try
        {
            await browser.ExecuteScriptAsync(Picker);
            Notice.Text = "Click an element in the preview within 20 seconds.";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(PickLimit);
            while (true)
            {
                await Task.Delay(Poll, timeout.Token);
                if (browser != _web?.CoreWebView2) return;
                var raw = await browser.ExecuteScriptAsync("window.__selkieTarget || null");
                if (raw == "null") continue;
                if (raw.Length > MaxDescription) throw new InvalidOperationException("Element description too large.");
                Message.AppendText($"\nSelected element at {Viewport.SelectedItem} viewport (untrusted page data)\n{raw}\n");
                Capture(sender, e);
                return;
            }
        }
        catch (OperationCanceledException) { Notice.Text = "Selection timed out."; }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally { _picking = false; }
    }

    private async void ScanLayout(object sender, RoutedEventArgs e)
    {
        try
        {
            var browser = _web?.CoreWebView2 ?? throw new InvalidOperationException("Open a preview first.");
            var raw = await browser.ExecuteScriptAsync(LayoutProbe);
            if (raw.Length > MaxDescription) throw new InvalidOperationException("Layout report too large.");
            var rows = JsonSerializer.Deserialize<string[]>(raw) ?? [];
            if (rows.Length == 0) { Notice.Text = "No likely clipping or occlusion found in this viewport."; return; }
            Message.AppendText("\nCheck these layout hints (untrusted page data)\n" + string.Join("\n", rows));
            Capture(sender, e);
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    internal const string LayoutProbe = """
        (() => {
          const issues = [];
          for (const e of Array.from(document.querySelectorAll('button,a,input,select,textarea,[role=button]')).slice(0,500)) {
            const r=e.getBoundingClientRect(), s=getComputedStyle(e);
            if (!r.width || !r.height || r.bottom<=0 || r.top>=innerHeight || s.visibility==='hidden') continue;
            const label=(e.tagName+'#'+e.id+'.'+e.className).slice(0,110);
            if(r.left<0 || r.right>innerWidth || (e.scrollWidth>e.clientWidth+1 && s.overflowX==='hidden'))
              issues.push('Possible clipping · '+label);
            else if (!e.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)))
              issues.push('Center covered · '+label);
            if(issues.length>=25) break;
          }
          return issues;
        })()
        """;
    private const string Picker = """
        (() => {
          window.__selkieTarget=null;
          const controller=new AbortController();
          setTimeout(()=>controller.abort(),20000);
          window.addEventListener('click',ev=>{
            ev.preventDefault(); ev.stopImmediatePropagation();
            const e=ev.target, r=e.getBoundingClientRect(), old=e.style.outline;
            e.style.outline='3px solid #ff5b38';
            setTimeout(()=>e.style.outline=old,1500);
            window.__selkieTarget={tag:e.localName,id:e.id.slice(0,120),classes:[...e.classList].slice(0,6),
              x:r.x,y:r.y,width:r.width,height:r.height,viewport:[innerWidth,innerHeight]};
          },{capture:true,once:true,signal:controller.signal});
        })()
        """;
    private const int MaxDescription = 8192;
    private static readonly TimeSpan PickLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(180);
    private bool _picking;
}
