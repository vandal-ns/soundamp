using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Browser-owned playback only. No stream URLs, credentials or profile data cross the bridge.
sealed partial class YandexAdapter : IMusicProvider, IWebPlayerPages, IBrowserEqualizer, IPlaylistProvider, ILyricsProvider, IQueueProvider {
    const string home="https://music.yandex.ru/";
    readonly WebView2 web;
    readonly Func<int,int> scale;
    readonly bool test;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=8388608};
    bool disposed;
    public string Id {get{return "yandex";}}
    public string Name {get{return "Яндекс Музыка";}}
    public string Label {get{return "MUSIC.YANDEX.RU";}}
    public bool CanRestore {get{
        if(disposed || web.IsDisposed || web.CoreWebView2==null)return false;
        string url=web.CoreWebView2.Source;
        return test?url=="about:blank":url!=null && url.StartsWith(home,StringComparison.Ordinal);
    }}
    public YandexAdapter(WebView2 web,Func<int,int> scale,bool test){
        this.web=web;this.scale=scale;this.test=test;
    }
    public bool IsValidId(string id){return !String.IsNullOrWhiteSpace(id) && id.Length<=512;}
    public void Home(){web.CoreWebView2.Navigate(home);}
    static string Script(string name){
        using(var reader=new StreamReader(typeof(YandexAdapter).Assembly.GetManifestResourceStream(name)))return reader.ReadToEnd();
    }
    public event Action<bool> BrowserEqChanged=delegate{};
    public void Equalizer(int[] levels){
        if(CanRestore)web.CoreWebView2.PostWebMessageAsJson(json.Serialize(new {soundAmpEq=true,levels=levels}));
    }
    void EqMessage(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(!CanRestore || e.Source!=web.CoreWebView2.Source)return;
        var msg=e.WebMessageAsJson;
        if(msg=="\"flow:eq-on\"" || msg=="\"flow:eq-bypass\"")BrowserEqChanged(msg=="\"flow:eq-on\"");
    }
    public async Task InitializeAsync(double? volume){
        var core=web.CoreWebView2;
        core.NewWindowRequested+=OpenWindow;
        core.WebMessageReceived+=EqMessage;
        var script=Script("yandex.js").Replace("// LIBRARY",Script("yandex-catalog.js"))
            .Replace("// BROWSER_EQ",Script("browser-eq.js").Replace("/*TEST_METER*/",test?
                "const meter=context.createAnalyser();tail.connect(meter);window.eqRms=()=>{const x=new Float32Array(meter.fftSize);meter.getFloatTimeDomainData(x);return Math.sqrt(x.reduce((s,v)=>s+v*v,0)/x.length);};":""))
            .Replace("/*TEST*/false",test?"true":"false").Replace("/*VOLUME*/null",json.Serialize(volume));
        await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
    }
    async void OpenWindow(object sender,CoreWebView2NewWindowRequestedEventArgs e){
        // Sign-in popups share only this provider's browser profile, without player scripts.
        var deferral=e.GetDeferral();
        Form popup=null;
        try{
            if(disposed || !e.IsUserInitiated){e.Handled=true;return;}
            popup=new Form{Text=Name,Size=new Size(scale(550),scale(730)),StartPosition=FormStartPosition.CenterParent};
            var child=new WebView2{Dock=DockStyle.Fill};
            popup.Controls.Add(child);
            popup.Show(web.FindForm());
            await child.EnsureCoreWebView2Async(web.CoreWebView2.Environment);
            child.CoreWebView2.Settings.AreHostObjectsAllowed=false;
            child.CoreWebView2.WindowCloseRequested+=delegate{popup.Close();};
            child.CoreWebView2.SourceChanged+=delegate{
                Uri url;
                if(Uri.TryCreate(child.CoreWebView2.Source,UriKind.Absolute,out url))popup.Text=url.GetLeftPart(UriPartial.Authority);
            };
            e.NewWindow=child.CoreWebView2;
        }catch(Exception ex){
            e.Handled=true;
            if(popup!=null)popup.Dispose();
            if(!disposed)MessageBox.Show(ex.Message,Name);
        }finally{deferral.Complete();}
    }
    public void Dispose(){
        disposed=true;
        if(!web.IsDisposed && web.CoreWebView2!=null){
            web.CoreWebView2.NewWindowRequested-=OpenWindow;
            web.CoreWebView2.WebMessageReceived-=EqMessage;
        }
    }
    async Task<string> Call(string name,object value=null){
        if(!CanRestore)return "null";
        string raw=await web.ExecuteScriptAsync("window.soundAmpYandex?.("+json.Serialize(name)+","+json.Serialize(value)+")");
        return CanRestore?raw:"null";
    }
    public async Task<PlaybackState> ReadState(){
        var raw=await Call("state");
        if(raw=="null" || String.IsNullOrEmpty(raw))return null;
        return json.Deserialize<PlaybackState>(raw);
    }
    public async Task<bool> Send(PlayerCommand command,double value){
        return await Call(command.ToString(),value)=="true";
    }
    public async Task<bool> OpenPage(PlayerPage page){
        return await Call(page.ToString())=="true";
    }
}
