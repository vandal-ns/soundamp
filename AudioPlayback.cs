using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

partial class Player {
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
    void SetupPlayback(){
        if(browserEq!=null)browserEq.BrowserEqChanged+=enabled=>{
            browserEqStatus=enabled?"on":"bypass";
            ShowEqStatus();
        };
        if(transport==null)return;
        transport.ResetAudio+=ReleaseLocalAudio;
        transport.AudioRequested+=TransportChanged;
        transport.BrowserPlayback+=SetBrowserFlow;
        transport.Diagnostic+=FlowLog;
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
        try{transport.Failed(key,version);}catch(InvalidOperationException){}
        Hint("Не удалось воспроизвести трек");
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
            try{transport.Clock(audioKey,audioVersion,duration,position,wantPlayback,ended,activePlaylist,rows);}
            catch(InvalidOperationException){ReleaseLocalAudio();}
        }catch(Exception){FailLocalAudio();}
    }
    void ApplyOutput(){
        if(localAudio==null)return;
        // The integration fixture always renders silence, including after volume changes.
        localAudio.Volume(test?0:outputVolume);
        localAudio.SetLevels(audio.enabled?audio.levels:flat);
    }
    void TransportChanged(AudioCommand m){
        if(!ready || check || IsDisposed || browserFlow)return;
        string action=m.action;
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
    async void OpenLocalAudio(AudioCommand m){
        var request=new CancellationTokenSource();
        opening=request;
        PaintQuality();
        var cancel=request.Token;
        LocalAudio candidate=null;
        try{
            candidate=await transport.OpenStream<LocalAudio>(m,audio.hifi,OpenDecoder,cancel);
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
