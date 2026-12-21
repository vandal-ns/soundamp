using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

sealed partial class ZvukAdapter {
    static object SavedOrder(string playlistId,Track[] rows,int direction,bool automatic){
        return new {direction=direction,automatic=automatic,playlistId=playlistId,
            rows=rows.Select(t=>new {id=t.id,title=t.title,name=t.name}).ToArray()};
    }
    public async Task<StartResult> Step(string playlistId,Track[] rows,int direction){
        string result=await Call("savedStep",SavedOrder(playlistId,rows,direction,false));
        if(result=="\"started\"")return StartResult.Started;
        if(result=="\"boundary\"")return StartResult.Boundary;
        return StartResult.Missing;
    }
    public async Task<StartResult> PlaySong(string id,string playlistId,int occurrence,bool samePlaylist,int request,Func<bool> current){
        if(!IsValidId(id) || !IsValidId(playlistId))return StartResult.Disabled;
        bool navigated=false;
        var args=new {id=id,playlistId=playlistId,request=request,occurrence=occurrence,samePlaylist=samePlaylist};
        for(int i=0;i<80 && current();i++){
            var result=await Call("playFromPage",args);
            if(!current())return StartResult.Cancelled;
            if(result=="\"clicked\"")return StartResult.Started;
            if(result=="\"disabled\"")return StartResult.Disabled;
            if(result=="\"navigate\"" && !navigated){
                navigated=true;
                web.CoreWebView2.Navigate(home+"playlist/"+playlistId);
            }
            await Task.Delay(250);
        }
        return current()?StartResult.Timeout:StartResult.Cancelled;
    }
    public async Task<StartResult> PlayRow(Track track,bool flow,int request,Func<bool> current){
        var args=new {key=track.key,request=request,id=track.id,title=track.title,name=track.name,flow=flow};
        for(int i=0;i<32 && current();i++){
            var result=await Call("track",args);
            if(!current())return StartResult.Cancelled;
            if(result=="\"playing\"")return StartResult.Started;
            if(result=="\"failed\"")return StartResult.Failed;
            if(result=="\"disabled\"")return StartResult.Disabled;
            if(result=="\"missing\"" && i>=12)return StartResult.Missing;
            await Task.Delay(200);
        }
        return current()?StartResult.Timeout:StartResult.Cancelled;
    }
    public async Task<StartResult> StartFlow(int request,Func<bool> current,Action starting){
        bool navigated=false;
        for(int i=0;i<50 && current();i++){
            var result=await Call("wave",request);
            if(!current())return StartResult.Cancelled;
            if(result=="\"home\"" && !navigated){navigated=true;Home();}
            if(result=="\"starting\"")starting();
            if(result=="\"failed\"")return StartResult.Failed;
            if(result=="\"playing\"")return StartResult.Started;
            await Task.Delay(250);
        }
        return current()?StartResult.Timeout:StartResult.Cancelled;
    }

    // Only the adapter speaks the browser message protocol. The host owns the decoder.
    public event Action<AudioCommand> AudioRequested;
    public event Action<bool> BrowserPlayback;
    public event Action<bool> BrowserEqChanged;
    public event Action ResetAudio;
    public event Action<string> Diagnostic;
    bool browserFlow;
    void SetBrowserFlow(bool enabled){
        browserFlow=enabled;
        BrowserPlayback(enabled);
    }
    void Post(object message){
        if(ready && !web.IsDisposed)web.CoreWebView2.PostWebMessageAsJson(json.Serialize(message));
    }
    public void Equalizer(int[] levels){Post(new {soundAmpEq=true,levels=levels});}
    public void Failed(string key,int version){Post(new {soundAmpClock=true,key=key,version=version,error=true});}
    public void Clock(string key,int version,double duration,double position,bool playing,bool ended,string playlistId,Track[] rows){
        Post(new {soundAmpClock=true,key=key,version=version,duration=duration,position=position,playing=playing,ended=ended,
            saved=rows==null?null:SavedOrder(playlistId,rows,1,true)});
    }
    void SetupPlayback(CoreWebView2 core){
        // Only suppress browser media when the native graph owns playback.
        core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.Media);
        foreach(string extension in new[]{"mp3","aac","flac","m4a","opus","ogg","wav"})
            core.AddWebResourceRequestedFilter("*."+extension+"*",CoreWebView2WebResourceContext.All);
        core.WebResourceRequested+=FilterMedia;
        core.WebMessageReceived+=TransportChanged;
        core.NavigationStarting+=NavigationStarting;
        core.ProcessFailed+=ProcessFailed;
    }
    void DetachPlayback(CoreWebView2 core){
        core.WebResourceRequested-=FilterMedia;
        core.WebMessageReceived-=TransportChanged;
        core.NavigationStarting-=NavigationStarting;
        core.ProcessFailed-=ProcessFailed;
    }
    void NavigationStarting(object sender,CoreWebView2NavigationStartingEventArgs e){
        ResetAudio();
        SetBrowserFlow(false);
    }
    void ProcessFailed(object sender,CoreWebView2ProcessFailedEventArgs e){
        if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)ResetAudio();
    }
    void FilterMedia(object sender,CoreWebView2WebResourceRequestedEventArgs e){
        if(browserFlow)return;
        Uri url;
        if(!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out url))return;
        bool media=e.ResourceContext==CoreWebView2WebResourceContext.Media;
        if(!media && !Regex.IsMatch(url.AbsolutePath,@"\.(mp3|aac|flac|m4a|opus|ogg|wav)$",RegexOptions.IgnoreCase))return;
        if(media && e.Request.Headers.Contains("Sec-Fetch-Dest") &&
            e.Request.Headers.GetHeader("Sec-Fetch-Dest")=="video")return;
        e.Response=web.CoreWebView2.Environment.CreateWebResourceResponse(new MemoryStream(),204,"No Content","Cache-Control: no-store");
    }

    sealed class SiteCommand:AudioCommand { public string soundAmpAudio=""; }
    void TransportChanged(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(!ready || check || web.IsDisposed || !Trusted(e.Source))return;
        SiteCommand m;
        try{
            string msg=e.WebMessageAsJson;
            if(browserFlow && (msg=="\"flow:eq-on\"" || msg=="\"flow:eq-bypass\"")){
                BrowserEqChanged(msg=="\"flow:eq-on\"");
                Diagnostic(msg.Trim('"'));
                return;
            }
            if(msg=="\"flow:browser\"" || msg=="\"flow:local\""){
                SetBrowserFlow(msg=="\"flow:browser\"");
                Diagnostic(msg.Trim('"'));return;
            }
            if(msg.Length<64 && Regex.IsMatch(msg,"^\"flow:(start|restart|web-error|step-error|media-playing|media-ended|media-error)\"$")){
                Diagnostic(msg.Trim('"'));return;
            }
            if(browserFlow)return;
            if(msg.Length>16384 || !msg.StartsWith("{\"soundAmpAudio\":",StringComparison.Ordinal))return;
            m=json.Deserialize<SiteCommand>(msg);
            if(m==null || String.IsNullOrEmpty(m.key) || m.key.Length>96 || m.version<=0 ||
                !(m.volume>=0 && m.volume<=1 && m.position>=0 && m.position<864000))return;
        }catch(Exception){return;}
        m.action=m.soundAmpAudio;
        if(m.action=="play")Diagnostic("play id="+IsValidId(m.id)+" supplied="+(StreamAddress(m.url)!=null));
        AudioRequested(m);
    }
    static Uri StreamAddress(string address){
        Uri uri;
        IPAddress ip;
        if(!Uri.TryCreate(address,UriKind.Absolute,out uri) || uri.Scheme!="https" || uri.UserInfo.Length!=0 ||
            uri.IsLoopback || !uri.IsDefaultPort || !uri.Host.Contains(".") ||
            IPAddress.TryParse(uri.Host,out ip))return null;
        return uri;
    }
    public async Task<T> OpenStream<T>(AudioCommand m,bool hifi,Func<Uri,CancellationToken,Task<T>> open,CancellationToken cancel){
        var supplied=StreamAddress(m.url);
        string id=m.id;
        if(m.checkId){
            await Task.Delay(220,cancel);
            id=await CurrentId();
            cancel.ThrowIfCancellationRequested();
            if(id==m.id && supplied!=null)id="";
            else m.checkId=false;
        }
        // A site URL without a track ID is still playable. Never guess an ID
        // from the previous row or send the URL to the browser decoder.
        for(int i=0;supplied==null && i<12 && !IsValidId(id);i++){
            await Task.Delay(100,cancel);
            id=await CurrentId();
        }
        cancel.ThrowIfCancellationRequested();
        var tried=new System.Collections.Generic.HashSet<string>();
        if(IsValidId(id)){
            m.id=id;
            // Each response contains only an address. Never open two audio
            // sources at once, even if a decoder rejects the first format.
            var lookupLimit=Task.Delay(supplied!=null?4000:10000,cancel);
            for(int level=hifi?2:0;level>=0;level--){
                if(lookupLimit.IsCompleted)break;
                var lookup=Data("stream",id,level);
                if(await Task.WhenAny(lookup,lookupLimit)!=lookup){if(!cancel.IsCancellationRequested)Diagnostic("lookup timeout");break;}
                cancel.ThrowIfCancellationRequested();
                var reply=await lookup;
                var url=StreamAddress(reply==null?null:reply.text);
                Diagnostic("lookup level="+level+" usable="+(url!=null));
                if(url==null || !tried.Add(url.AbsoluteUri))continue;
                try{return await open(url,cancel);}
                catch(Exception ex){cancel.ThrowIfCancellationRequested();Diagnostic("decoder error "+ex.HResult.ToString("X8"));}
            }
        }
        cancel.ThrowIfCancellationRequested();
        if(supplied!=null && tried.Add(supplied.AbsoluteUri))return await open(supplied,cancel);
        throw new InvalidOperationException("No playable stream");
    }
}
