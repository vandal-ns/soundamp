using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// Shared contracts do not depend on Windows, WebView2 or a service's ID format.
// A player session owns one adapter. Extra features are opt-in.
interface IMusicProvider : IDisposable {
    string Id {get;}
    string Name {get;}
    string Label {get;}
    bool IsValidId(string id);
    Task InitializeAsync(double? volume);
    void Home();
    bool CanRestore {get;}
    Task<PlaybackState> ReadState();
    Task<bool> Send(PlayerCommand command,double value);
}
interface IQueueProvider {
    Task<QueueSnapshot> ReadQueue();
    Task<string> QueueSource();
    Task<string> CurrentId();
    Task<Track[]> Details(string[] ids);
    Task<StartResult> PlayRow(Track track,bool flow,int request,Func<bool> current);
}

interface ILyricsProvider {
    // null = request failed, empty = no lyrics. Timing stays in the document.
    Task<string> Lyrics(string trackId,Func<bool> current=null);
}
// Optional shortcuts to views in the full web player.
interface IWebPlayerPages {
    Task<bool> OpenPage(PlayerPage page);
}
enum PlayerPage { Collection, Queue, Wave }
interface IPlaylistProvider {
    Task<PlaylistPage> Playlists(int offset,Func<bool> current=null);
    Task<Track[]> Songs(string id,Func<bool> current);
    Task<StartResult> PlaySong(string id,string playlistId,int occurrence,bool samePlaylist,int request,Func<bool> current);
    Task<StartResult> Step(string playlistId,Track[] rows,int direction);
}
interface IRecommendationProvider {
    string FlowName {get;}
    Task<StartResult> StartFlow(int request,Func<bool> current,Action starting);
}
interface IRatingsProvider {
    Task<Dictionary<string,char>> Ratings(string[] ids,Func<bool> current);
}

enum PlayerCommand { Play, Toggle, Next, Previous, Shuffle, Repeat, Like, Dislike, Volume, RestoreVolume, Seek, ShowQueue, HideQueue }
enum StartResult { Started, Boundary, Missing, Disabled, Failed, Timeout, Cancelled }
enum QueueChange { None, Playlist, FlowStarting, FlowPlaying, FlowFailed }

class PlaybackState {
    public string title="",artist="",trackId="";
    public double pos=0,duration=0,volume=1;
    public bool playing=false,open=false,regionBlocked=false;
    public int shuffle=-1,repeat=-1,like=-1,dislike=-1;
    public string likeIcon=null,dislikeIcon=null,shuffleIcon=null,repeatIcon=null;
    public QueueChange change=QueueChange.None;
    public string playlistId="";
    public long ratingStamp=0,lyricRevision=0;
    public double? savedVolume=null;
}

sealed class Track { public string name="",time="",key="",title="",id=""; public bool provisional; }
sealed class PlaylistPage {
    public Track[] rows;
    public int next=-1;
}
sealed class QueueSnapshot {
    public string revision="";
    public Track[] rows=null;
}

// Browser DSP can be available even when decoding stays on the website.
interface IBrowserEqualizer {
    event Action<bool> BrowserEqChanged;
    void Equalizer(int[] levels);
}
// Optional transport for a provider delegating decoding to the local player.
interface ILocalPlaybackBridge : IBrowserEqualizer {
    event Action<AudioCommand> AudioRequested;
    event Action<bool> BrowserPlayback;
    event Action ResetAudio;
    event Action<string> Diagnostic;
    void Clock(string key,int version,double duration,double position,bool playing,bool ended,string playlistId,Track[] rows);
    void Failed(string key,int version);
    Task<T> OpenStream<T>(AudioCommand command,bool hifi,Func<Uri,CancellationToken,Task<T>> open,CancellationToken cancel);
}
class AudioCommand {
    public string action="",key="",id="",url="";
    public int version=0;
    public bool checkId=false;
    public double position=0,volume=1;
}
