using System;
using System.Threading.Tasks;
using System.Threading;
using System.Runtime.InteropServices;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Core;
using Windows.Media.Render;

// The equalizer runs in the app's own audio graph. It needs no script hooks,
// endpoint loopback, device changes, audio recording or installable effects.
sealed class LocalAudio:IDisposable {
    AudioGraph graph;
    MediaSource source;
    Windows.Media.Playback.MediaPlaybackItem sourceItem;
    MediaSourceAudioInputNode song;
    AudioDeviceOutputNode speakers;
    AudioFrameOutputNode meter;
    AudioSubmixNode mix;
    readonly EqualizerBand[] bands=new EqualizerBand[10];
    readonly double[] frequencies={31.25,62.5,125,250,500,1000,2000,4000,8000,16000};
    bool playing;
    volatile bool failed,ended;
    public bool Ended {get{return ended;}}
    public bool Failed {get{return failed;}}
    public double Position {get{return song.Position.TotalSeconds;}}
    public double Duration {get{return song.Duration.TotalSeconds;}}
    // AudioGraph exposes the decoded mixer format. Read the original track
    // on the same MediaSource instead, without a second player or download.
    public string SourceFormat(){
        try{
            if(sourceItem==null)return "";
            var list=sourceItem.AudioTracks;
            if(list.Count==0)return "";
            var encoding=list[Math.Max(0,list.SelectedIndex)].GetEncodingProperties();
            var details=new System.Collections.Generic.List<string>();
            string codec=(encoding.Subtype??"").ToUpperInvariant();
            if(codec!="" && codec.Length<=20)details.Add(codec);
            if(encoding.Bitrate>0)details.Add(Math.Round(encoding.Bitrate/1000.0)+" кбит/с");
            if(encoding.SampleRate>0)details.Add((encoding.SampleRate/1000.0).ToString("0.###")+" кГц");
            if(encoding.BitsPerSample>0 && (codec=="FLAC" || codec=="PCM" || codec=="ALAC"))
                details.Add(encoding.BitsPerSample+" бит");
            return String.Join(" • ",details);
        }catch(Exception){return "";}
    }
    static Task<T> Get<T>(Windows.Foundation.IAsyncOperation<T> operation){
        var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed=(o,status)=>{
            try{result.TrySetResult(o.GetResults());}
            catch(Exception e){result.TrySetException(e);}
        };
        return result.Task;
    }
    public static async Task<LocalAudio> Open(Uri url,bool silent,CancellationToken cancel=default(CancellationToken)){
        var audio=new LocalAudio();
        try{
            await audio.Init(url,silent,cancel);
            return audio;
        }catch{audio.Dispose();throw;}
    }
    async Task Init(Uri url,bool silent,CancellationToken cancel){
        var config=new AudioGraphSettings(AudioRenderCategory.Media);
        var created=await Get(AudioGraph.CreateAsync(config));
        graph=created.Graph;
        if(graph==null)throw new InvalidOperationException("AudioGraph "+created.Status);
        graph.UnrecoverableErrorOccurred+=(sender,args)=>failed=true;
        mix=graph.CreateSubmixNode();
        for(int i=0;i<bands.Length;){
            var filter=new EqualizerEffectDefinition(graph);
            foreach(var band in filter.Bands){
                band.Gain=1;
                if(i==bands.Length)continue;
                band.FrequencyCenter=frequencies[i];
                band.Bandwidth=1;
                bands[i++]=band;
            }
            mix.EffectDefinitions.Add(filter);
        }
        if(silent){
            meter=graph.CreateFrameOutputNode();
            mix.AddOutgoingConnection(meter);
        }else{
            var output=await Get(graph.CreateDeviceOutputNodeAsync());
            speakers=output.DeviceOutputNode;
            if(speakers==null)throw new InvalidOperationException("Output "+output.Status);
            mix.AddOutgoingConnection(speakers);
        }
        cancel.ThrowIfCancellationRequested();
        source=MediaSource.CreateFromUri(url);
        try{sourceItem=new Windows.Media.Playback.MediaPlaybackItem(source);}
        catch(Exception){sourceItem=null;} // Optional metadata must never block playback.
        var op=graph.CreateMediaSourceAudioInputNodeAsync(source);
        using(cancel.Register(()=>{try{op.Cancel();}catch(Exception){}})){
            var input=await Get(op);
            song=input.Node;
            if(song==null)throw new InvalidOperationException("Input "+input.Status);
        }
        song.MediaSourceCompleted+=(sender,args)=>ended=true;
        song.AddOutgoingConnection(mix);
    }
    static double Linear(int db){return Math.Pow(10,db/20.0);}
    public void SetLevels(int[] levels){
        for(int i=0;i<bands.Length;i++)bands[i].Gain=Linear(levels[i+1]);
        song.OutgoingGain=Linear(levels[0]);
    }
    public void Volume(double level){mix.OutgoingGain=Math.Min(1,Math.Max(0,level));}
    public void Seek(double seconds){
        ended=false;
        song.Seek(TimeSpan.FromSeconds(Math.Max(0,Math.Min(Duration,seconds))));
    }
    public void Play(bool start){
        if(playing==start)return;
        if(start)graph.Start();else graph.Stop();
        playing=start;
    }
    public void Dispose(){
        if(graph==null)return;
        try{graph.Stop();}catch(Exception){}
        foreach(var part in new IDisposable[]{song,source,mix,meter,speakers,graph})
            if(part!=null)try{part.Dispose();}catch(Exception){}
        graph=null;sourceItem=null;
    }

    // Test sink only. The silent graph has no connection to a rendering device.
    [ComImport,Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IBufferBytes {void GetBuffer(out IntPtr bytes,out uint size);}
    internal double TestRms(){
        using(var frame=meter.GetFrame())
        using(var buffer=frame.LockBuffer(AudioBufferAccessMode.Read))
        using(var reference=buffer.CreateReference()){
            IntPtr ptr;uint size;
            ((IBufferBytes)reference).GetBuffer(out ptr,out size);
            var samples=new float[Math.Min(size,buffer.Length)/4];
            Marshal.Copy(ptr,samples,0,samples.Length);
            double squares=0;
            foreach(var value in samples)squares+=value*value;
            return Math.Sqrt(squares/Math.Max(samples.Length,1));
        }
    }
}
