using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class ZvukAdapter : IMusicProvider, IQueueProvider, ILyricsProvider, IPlaylistProvider,
    IRecommendationProvider, IRatingsProvider, ILocalPlaybackBridge {
    const string home="https://zvuk.com/";
    const int pageSize=50;
    readonly WebView2 web;
    readonly Func<int,int> scale;
    readonly bool test,check;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    bool ready;
    int serial;
    public string Id {get{return "zvuk";}}
    public string Name {get{return "Звук";}}
    public string Label {get{return "ZVUK.COM";}}
    public string FlowName {get{return "Мой поток";}}
    public bool CanRestore {get{return web.CoreWebView2.Source.StartsWith(home,StringComparison.Ordinal);}}
    public void Home(){web.CoreWebView2.Navigate(home);}
    public bool IsValidId(string id){
        return !String.IsNullOrEmpty(id) && id.Length<=24 && id.All(c=>c>='0' && c<='9');
    }
    bool Trusted(string source){
        return test?source=="about:blank":source.StartsWith(home,StringComparison.Ordinal);
    }
    internal ZvukAdapter(WebView2 web,Func<int,int> scale,bool test,bool check){
        this.web=web;this.scale=scale;this.test=test;this.check=check;
    }
    static string Script(string name){
        using(var reader=new StreamReader(typeof(ZvukAdapter).Assembly.GetManifestResourceStream(name)))
            return reader.ReadToEnd();
    }
    public async Task InitializeAsync(double? volume){
        var core=web.CoreWebView2;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(Script("consent.js"));
        core.NewWindowRequested+=OpenLogin;
        core.WebMessageReceived+=CatalogMessage;
        SetupPlayback(core);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(Script("bridge.js")
            .Replace("// SOUND",Script("audio.js").Replace("/*VOLUME*/null",json.Serialize(volume)))
            .Replace("// BROWSER_EQ",Script("browser-eq.js").Replace("/*TEST_METER*/",test?
                "const meter=context.createAnalyser();tail.connect(meter);window.eqRms=()=>{const x=new Float32Array(meter.fftSize);meter.getFloatTimeDomainData(x);return Math.sqrt(x.reduce((s,v)=>s+v*v,0)/x.length);};":""))
            .Replace("// CONTROLS",Script("controls.js").Replace("// QUEUE",Script("queue.js")))
            .Replace("// CATALOG",Script("catalog.js")).Replace("// WAVE",Script("wave.js")));
        ready=true;
    }
    async void OpenLogin(object sender,CoreWebView2NewWindowRequestedEventArgs a){
        var def=a.GetDeferral();
        try {
            var popup=new Form{Text="SoundAmp • Вход",Size=new Size(scale(560),scale(700)),StartPosition=FormStartPosition.CenterParent};
            var child=new WebView2{Dock=DockStyle.Fill};
            popup.Controls.Add(child);
            popup.Show(web.FindForm());
            await child.EnsureCoreWebView2Async(web.CoreWebView2.Environment);
            await child.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(Script("consent.js"));
            child.CoreWebView2.WindowCloseRequested+=delegate{popup.Close();};
            child.CoreWebView2.SourceChanged+=delegate{popup.Text=new Uri(child.CoreWebView2.Source).GetLeftPart(UriPartial.Authority);};
            a.NewWindow=child.CoreWebView2;
        }catch(Exception ex){a.Handled=true;MessageBox.Show(ex.Message);}
        finally{def.Complete();}
    }
    public void Dispose(){
        ready=false;
        if(!web.IsDisposed && web.CoreWebView2!=null){
            web.CoreWebView2.NewWindowRequested-=OpenLogin;
            DetachPlayback(web.CoreWebView2);
            web.CoreWebView2.WebMessageReceived-=CatalogMessage;
        }
        foreach(var request in pending.Values.ToArray())request.TrySetResult(null);
        pending.Clear();
        songRequests.Clear();
    }

    Task<string> Call(string name,object value=null){
        if(!ready || web.IsDisposed)throw new InvalidOperationException("Provider is not active");
        string args=value==null?"":","+json.Serialize(value);
        return web.ExecuteScriptAsync("window.soundAmp && soundAmp('"+name+"'"+args+")");
    }
    public async Task<bool> Send(PlayerCommand command,double value){
        string name;
        switch(command){
            case PlayerCommand.Play:name="play";break;
            case PlayerCommand.Toggle:name="toggle";break;
            case PlayerCommand.Next:name="nexttrack";break;
            case PlayerCommand.Previous:name="previoustrack";break;
            case PlayerCommand.Shuffle:name="shuffle";break;
            case PlayerCommand.Repeat:name="repeat";break;
            case PlayerCommand.Like:name="like";break;
            case PlayerCommand.Dislike:name="dislike";break;
            case PlayerCommand.Volume:name="volume";break;
            case PlayerCommand.RestoreVolume:name="restoreVolume";break;
            case PlayerCommand.Seek:name="seekto";break;
            case PlayerCommand.ShowQueue:name="queue";break;
            case PlayerCommand.HideQueue:name="hideQueue";break;
            default:return false;
        }
        return await Call(name,value)=="true";
    }
    sealed class SiteState:PlaybackState { public string sourceChange=""; }
    public async Task<PlaybackState> ReadState(){
        var state=json.Deserialize<SiteState>(await Call("state"));
        if(state==null || String.IsNullOrEmpty(state.sourceChange))return state;
        switch(state.sourceChange){
            case "wave":state.change=QueueChange.FlowStarting;break;
            case "wave-playing":state.change=QueueChange.FlowPlaying;break;
            case "wave-error":state.change=QueueChange.FlowFailed;break;
            default:
                state.change=QueueChange.Playlist;
                if(IsValidId(state.sourceChange))state.playlistId=state.sourceChange;
                break;
        }
        return state;
    }
    public async Task<QueueSnapshot> ReadQueue(){
        string raw=await Call("list");
        return new QueueSnapshot{revision=raw,rows=json.Deserialize<Track[]>(raw)};
    }
    public async Task<string> QueueSource(){return json.Deserialize<string>(await Call("queueSource"));}
    public async Task<string> CurrentId(){return json.Deserialize<string>(await Call("playingId"));}

    class Reply {
        public int soundAmpData=0;
        public bool more=false,failed=false;
        public string text="";
        public Track[] rows=null;
    }
    readonly Dictionary<int,TaskCompletionSource<Reply>> pending=new Dictionary<int,TaskCompletionSource<Reply>>();

    readonly Dictionary<string,Task<Reply>> songRequests=new Dictionary<string,Task<Reply>>();
    void CatalogMessage(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(pending.Count==0 || !Trusted(e.Source))return;
        try{
            string msg=e.WebMessageAsJson;
            if(msg.Length>1000000 || !msg.StartsWith("{\"soundAmpData\":",StringComparison.Ordinal))return;
            var reply=json.Deserialize<Reply>(msg);
            TaskCompletionSource<Reply> done;
            if(reply!=null && pending.TryGetValue(reply.soundAmpData,out done))done.TrySetResult(reply);
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
    }
    async Task<Reply> Data(string kind,string id="",int offset=0,string[] ids=null){
        if(!ready || web.IsDisposed)return null;
        int n=++serial;
        var done=new TaskCompletionSource<Reply>();
        pending.Add(n,done);
        try{
            var args=new {kind=kind,id=id,offset=offset,ids=ids,serial=n};
            if(await Call("catalog",args)!="true")return null;
            if(await Task.WhenAny(done.Task,Task.Delay(20000))!=done.Task)return null;
            var result=done.Task.Result;
            return result==null || result.failed?null:result;
        }catch(InvalidOperationException){return null;}
        finally{pending.Remove(n);}
    }

    public async Task<string> Lyrics(string trackId,Func<bool> current=null){
        if(!IsValidId(trackId) || current!=null && !current())return null;
        var reply=await Data("lyrics",trackId);
        return reply==null?null:reply.text;
    }
    public async Task<PlaylistPage> Playlists(int offset,Func<bool> current=null){
        if(current!=null && !current())return null;
        var reply=await Data("lists","",offset);
        return reply==null?null:new PlaylistPage{rows=reply.rows,next=reply.more?offset+pageSize:-1};
    }
    // Read every page for a finite playlist, even if the player paints only a short
    // "up next" section. Keep repeated IDs in their original positions.
    public async Task<Track[]> Songs(string id,Func<bool> current){
        var all=new List<Track>();
        if(!IsValidId(id))return null;
        for(int offset=0;current();offset+=pageSize){
            // Both restored windows may request the same page simultaneously.
            string key=id+"/"+offset;
            Task<Reply> fetch;
            if(!songRequests.TryGetValue(key,out fetch))songRequests[key]=fetch=Data("songs",id,offset);
            var page=await fetch;
            Task<Reply> pendingPage;
            if(songRequests.TryGetValue(key,out pendingPage) && pendingPage==fetch)songRequests.Remove(key);
            if(!current() || page==null || page.rows==null)return null;
            all.AddRange(page.rows);
            if(!page.more)return all.ToArray();
        }
        return null;
    }
    public async Task<Track[]> Details(string[] ids){
        var reply=await Data("details","",0,ids.Take(100).ToArray());
        return reply==null?null:reply.rows;
    }
    public async Task<Dictionary<string,char>> Ratings(string[] ids,Func<bool> current){
        var marks=new Dictionary<string,char>();
        for(int i=0;i<ids.Length;i+=500){
            var part=ids.Skip(i).Take(500).ToArray();
            string raw=await Call("rowRatings",part);
            if(!current())return null;
            var result=json.Deserialize<string>(raw);
            if(result==null || result.Length!=part.Length)return null;
            for(int j=0;j<part.Length;j++)marks[part[j]]=result[j];
        }
        return marks;
    }
}
