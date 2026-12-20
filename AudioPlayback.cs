using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

partial class Player {
    sealed class AudioCommand {
        public string soundAmpAudio="",key="",id="",url="";
        public int version=0;
        public bool checkId=false;
        public double position=0,volume=1;
    }
    readonly System.Windows.Forms.Timer audioClock=new System.Windows.Forms.Timer{Interval=150};
    readonly SemaphoreSlim decoder=new SemaphoreSlim(1,1);
    CancellationTokenSource opening;
    LocalAudio localAudio;
    AudioCommand currentSource;
    string audioKey="";
    int audioVersion;
    double requestedPosition,outputVolume=1;
    bool wantPlayback;
    bool progressLogged,browserFlow;
    // Keep only local transport events. Never write the web message, URL,
    // account, track metadata, exception text or response body to disk.
    void FlowLog(string stage){
        if(check)return;
        try{
            string path=Path.Combine(folder,"flow.log");
            string line=DateTime.Now.ToString("HH:mm:ss.fff")+" "+stage+Environment.NewLine;
            if(File.Exists(path) && new FileInfo(path).Length>32768)File.WriteAllText(path,line);
            else File.AppendAllText(path,line);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

    static readonly int[] flat=new int[11];
    void SetBrowserFlow(bool enabled){
        if(browserFlow==enabled)return;
        browserFlow=enabled;
        browserEqStatus="";
        if(enabled)ReleaseLocalAudio();
        if(enabled)SendBrowserEq();
        PaintQuality();
        ShowEqStatus();
    }
    void SetupPlayback(CoreWebView2 core,CoreWebView2Environment env){
        // Only suppress browser media when the native graph owns playback.
        core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.Media);
        foreach(string extension in new[]{"mp3","aac","flac","m4a","opus","ogg","wav"})
            core.AddWebResourceRequestedFilter("*."+extension+"*",CoreWebView2WebResourceContext.All);
        core.WebResourceRequested+=(sender,e)=>{
            if(browserFlow)return;
            Uri url;
            if(!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out url))return;
            bool media=e.ResourceContext==CoreWebView2WebResourceContext.Media;
            if(!media && !Regex.IsMatch(url.AbsolutePath,@"\.(mp3|aac|flac|m4a|opus|ogg|wav)$",RegexOptions.IgnoreCase))return;
            if(media && e.Request.Headers.Contains("Sec-Fetch-Dest") &&
                e.Request.Headers.GetHeader("Sec-Fetch-Dest")=="video")return;
            e.Response=env.CreateWebResourceResponse(new MemoryStream(),204,"No Content","Cache-Control: no-store");
        };
        core.WebMessageReceived+=TransportChanged;
        core.NavigationStarting+=delegate{ReleaseLocalAudio();SetBrowserFlow(false);};
        core.ProcessFailed+=(o,e)=>{if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)ReleaseLocalAudio();};
        audioClock.Tick+=delegate{PublishClock();};
    }

    void CloseDecoder(){
        audioClock.Stop();
        var previous=opening;
        opening=null;
        if(previous!=null)previous.Cancel();
        if(localAudio!=null){localAudio.Dispose();localAudio=null;}
        if(!IsDisposed && !Disposing && !quality.IsDisposed)PaintQuality();
    }
    void ReleaseLocalAudio(){
        CloseDecoder();
        currentSource=null;
        audioKey="";
        audioVersion=0;wantPlayback=false;
    }
    void FailLocalAudio(){
        FlowLog("engine failed");
        var key=audioKey;
        int version=audioVersion;
        ReleaseLocalAudio();
        if(!ready || IsDisposed)return;
        SendClock(new {soundAmpClock=true,key=key,version=version,error=true});
        Hint("Не удалось воспроизвести трек");
    }
    void SendClock(object frame){
        if(!ready || IsDisposed || web.IsDisposed)return;
        try{web.CoreWebView2.PostWebMessageAsJson(json.Serialize(frame));}
        catch(InvalidOperationException){ReleaseLocalAudio();}
    }
    void PublishClock(){
        if(localAudio==null)return;
        try{
            if(localAudio.Failed){FailLocalAudio();return;}
            double duration=localAudio.Duration,position=localAudio.Position;
            if(!progressLogged && wantPlayback && position>.2){
                progressLogged=true;
                FlowLog("engine playing");
            }
            bool ended=wantPlayback && localAudio.Ended;
            var rows=ended?SavedRows():null;
            if(ended){
                FlowLog("engine ended saved="+(rows!=null));
                wantPlayback=false;
                localAudio.Play(false);
                audioClock.Stop();
                position=duration;
            }
            SendClock(new {soundAmpClock=true,key=audioKey,version=audioVersion,
                duration=duration,position=position,playing=wantPlayback,ended=ended,
                saved=rows==null?null:SavedOrder(rows,1,true)});
        }catch(Exception){FailLocalAudio();}
    }
    void ApplyOutput(){
        if(localAudio==null)return;
        // The integration fixture always renders silence, including after volume changes.
        localAudio.Volume(test?0:outputVolume);
        localAudio.SetLevels(audio.enabled?audio.levels:flat);
    }
    void TransportChanged(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(!ready || check || IsDisposed || !(test?e.Source=="about:blank":
            e.Source.StartsWith("https://zvuk.com/",StringComparison.Ordinal)))return;
        AudioCommand m;
        try{
            string msg=e.WebMessageAsJson;
            if(browserFlow && (msg=="\"flow:eq-on\"" || msg=="\"flow:eq-bypass\"")){
                browserEqStatus=msg=="\"flow:eq-on\""?"on":"bypass";
                FlowLog(msg.Trim('"'));
                ShowEqStatus();
                return;
            }
            if(msg=="\"flow:browser\"" || msg=="\"flow:local\""){
                SetBrowserFlow(msg=="\"flow:browser\"");
                FlowLog(msg.Trim('"'));return;
            }
            if(msg.Length<64 && Regex.IsMatch(msg,"^\"flow:(start|restart|web-error|step-error|media-playing|media-ended|media-error)\"$")){
                FlowLog(msg.Trim('"'));return;
            }
            if(browserFlow)return;
            if(msg.Length>16384 || !msg.StartsWith("{\"soundAmpAudio\":",StringComparison.Ordinal))return;
            m=json.Deserialize<AudioCommand>(msg);
            if(m==null || String.IsNullOrEmpty(m.key) || m.key.Length>96 || m.version<=0 ||
                !(m.volume>=0 && m.volume<=1 && m.position>=0 && m.position<864000))return;
        }catch(Exception){return;}
        string action=m.soundAmpAudio;
        if(action=="play")FlowLog("play id="+NumericId(m.id)+" supplied="+(StreamAddress(m.url)!=null));
        if(m.key!=audioKey){
            if(action!="play")return;
            ReleaseLocalAudio();
            audioKey=m.key;
        }
        if(m.version<=audioVersion)return;
        audioVersion=m.version;
        outputVolume=m.volume;
        try{
            if(action=="release"){FlowLog("release");ReleaseLocalAudio();return;}
            if(action=="pause"){
                FlowLog("pause");
                wantPlayback=false;
                audioClock.Stop();
                if(localAudio!=null)localAudio.Play(false);
            }else if(action=="seek"){
                requestedPosition=m.position;
                if(localAudio!=null)localAudio.Seek(requestedPosition);
            }else if(action=="play"){
                wantPlayback=true;
                if(localAudio==null){
                    requestedPosition=m.position;
                    if(opening==null){currentSource=m;OpenLocalAudio(m);}
                    return;
                }
                if(localAudio.Ended)localAudio.Seek(0);
                localAudio.Play(true);
                audioClock.Start();
            }else if(action!="volume")return;
            if(localAudio!=null)localAudio.Volume(test?0:outputVolume);
            PublishClock();
        }catch(Exception){FailLocalAudio();}
    }
    static Uri StreamAddress(string address){
        Uri uri;
        IPAddress ip;
        if(!Uri.TryCreate(address,UriKind.Absolute,out uri) || uri.Scheme!="https" || uri.UserInfo.Length!=0 ||
            uri.IsLoopback || !uri.IsDefaultPort || !uri.Host.Contains(".") ||
            IPAddress.TryParse(uri.Host,out ip))return null;
        return uri;
    }
    void ChangeStreamQuality(){
        if(currentSource==null || IsDisposed)return;
        // Keep the same web transport, playback position and pause state.
        if(localAudio!=null){
            if(localAudio.Ended)return;
            requestedPosition=localAudio.Position;
        }
        CloseDecoder();
        OpenLocalAudio(currentSource);
    }
    async Task<LocalAudio> OpenDecoder(Uri url,CancellationToken cancel){
        if(test){
            if(url.Host!="audio.example.test")throw new InvalidOperationException();
            url=new Uri(Path.Combine(folder,"playback-test.wav"));
        }
        await decoder.WaitAsync(cancel);
        LocalAudio candidate=null;
        try{
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
                limit.CancelAfter(12000);
                candidate=await LocalAudio.Open(url,false,limit.Token);
                limit.Token.ThrowIfCancellationRequested();
            }
            if(!(candidate.Duration>0))throw new InvalidOperationException();
            var opened=candidate;candidate=null;
            return opened;
        }finally{
            if(candidate!=null)candidate.Dispose();
            decoder.Release();
        }
    }
    async Task<LocalAudio> SelectStream(AudioCommand m,CancellationToken cancel){
        var supplied=StreamAddress(m.url);
        string id=m.id;
        if(m.checkId){
            await Task.Delay(220,cancel);
            id=json.Deserialize<string>(await Call("playingId"));
            cancel.ThrowIfCancellationRequested();
            if(id==m.id && supplied!=null)id="";
            else m.checkId=false;
        }
        // A site URL without a track ID is still playable. Never guess an ID
        // from the previous row or send the URL to the browser decoder.
        for(int i=0;supplied==null && i<12 && !NumericId(id);i++){
            await Task.Delay(100,cancel);
            id=json.Deserialize<string>(await Call("playingId"));
        }
        cancel.ThrowIfCancellationRequested();
        var tried=new System.Collections.Generic.HashSet<string>();
        if(NumericId(id)){
            m.id=id;
            // Each response contains only an address. Never open two audio
            // sources at once, even if a decoder rejects the first format.
            var lookupLimit=Task.Delay(supplied!=null?4000:10000,cancel);
            for(int level=audio.hifi?2:0;level>=0;level--){
                if(lookupLimit.IsCompleted)break;
                var lookup=Data("stream",id,level);
                if(await Task.WhenAny(lookup,lookupLimit)!=lookup){if(!cancel.IsCancellationRequested)FlowLog("lookup timeout");break;}
                cancel.ThrowIfCancellationRequested();
                var reply=await lookup;
                var url=StreamAddress(reply==null?null:reply.text);
                FlowLog("lookup level="+level+" usable="+(url!=null));
                if(url==null || !tried.Add(url.AbsoluteUri))continue;
                try{return await OpenDecoder(url,cancel);}
                catch(Exception ex){cancel.ThrowIfCancellationRequested();FlowLog("decoder error "+ex.HResult.ToString("X8"));}
            }
        }
        cancel.ThrowIfCancellationRequested();
        if(supplied!=null && tried.Add(supplied.AbsoluteUri))return await OpenDecoder(supplied,cancel);
        throw new InvalidOperationException("No playable stream");
    }
    async void OpenLocalAudio(AudioCommand m){
        var request=new CancellationTokenSource();
        opening=request;
        PaintQuality();
        var cancel=request.Token;
        LocalAudio candidate=null;
        try{
            candidate=await SelectStream(m,cancel);
            cancel.ThrowIfCancellationRequested();
            if(requestedPosition>0)candidate.Seek(requestedPosition);
            localAudio=candidate;candidate=null;
            progressLogged=false;
            FlowLog("engine ready eq="+audio.enabled);
            PaintQuality();
            ApplyOutput();
            if(wantPlayback){localAudio.Play(true);audioClock.Start();}
            PublishClock();
        }catch(Exception){
            if(opening==request && !IsDisposed)FailLocalAudio();
        }finally{
            if(candidate!=null)candidate.Dispose();
            if(opening==request)opening=null;
            request.Dispose();
        }
    }
}
