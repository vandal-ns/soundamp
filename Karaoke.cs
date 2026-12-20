using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// The timeline is independent of the WebView clock, so a seek needs no new request.
sealed class Lyrics {
    internal class Mark {
        public int index;
        public double time;
    }
    internal class Line {
        public string text;
        public double start,end;
        public List<Mark> marks=new List<Mark>();
        public double SeekTime(int index){
            // Enhanced LRC supplies word or syllable boundaries. With ordinary
            // LRC keep the reliable line cue instead of guessing vocal timing.
            var cue=marks.LastOrDefault(m=>m.index<=index);
            return cue==null?start:cue.time;
        }
        public double Fraction(double now){
            if(now<=start)return 0;
            if(now>=end)return 1;
            double from=start,to=end;
            int a=0,b=text.Length;
            foreach(var mark in marks){
                if(mark.time<=now){from=mark.time;a=mark.index;}
                else {to=mark.time;b=mark.index;break;}
            }
            return (a+(b-a)*Math.Min(1,(now-from)/Math.Max(.001,to-from)))/Math.Max(1,text.Length);
        }
    }
    static readonly Regex stamp=new Regex(@"\[([0-9]{1,4}):([0-9]{1,2})(?:[.,:]([0-9]{1,3}))?\]");
    static readonly Regex word=new Regex(@"<([0-9]{1,4}):([0-9]{1,2})(?:[.,:]([0-9]{1,3}))?>");
    static readonly Regex tag=new Regex(@"^\[(?:ar|al|artist|title|ti|au|by|re|ve|length|offset|id|tool|language):.*\]$",RegexOptions.IgnoreCase);
    static double Time(Match m){
        var ms=m.Groups[3].Value.PadRight(3,'0');
        return Int32.Parse(m.Groups[1].Value)*60+Int32.Parse(m.Groups[2].Value)+Int32.Parse(ms)/1000.0;
    }
    internal readonly List<Line> lines=new List<Line>();
    internal readonly bool timed;
    internal Lyrics(string input){
        input=(input??"").Trim('\uFEFF',' ','\r','\n','\t');
        var offsetTag=Regex.Match(input,@"\[offset:\s*([+-]?[0-9]{1,8})\]",RegexOptions.IgnoreCase);
        double offset=offsetTag.Success?Int32.Parse(offsetTag.Groups[1].Value,CultureInfo.InvariantCulture)/1000.0:0;
        var plain=new List<Line>();
        var cues=new List<Line>();
        foreach(string raw in input.Replace("\r\n","\n").Replace('\r','\n').Split('\n')){
            string row=raw.Trim();
            if(tag.IsMatch(row))continue;
            var times=stamp.Matches(row);
            if(times.Count==0){
                if(row.Length>0 || (plain.Count>0 && plain.Last().text!=""))plain.Add(new Line{text=row});
                continue;
            }
            string body=stamp.Replace(row,"").Trim();
            var text=new StringBuilder();
            int pos=0;
            var marks=new List<Mark>();
            foreach(Match m in word.Matches(body)){
                text.Append(body,pos,m.Index-pos);
                marks.Add(new Mark{index=text.Length,time=Time(m)-offset});
                pos=m.Index+m.Length;
            }
            text.Append(body.Substring(pos));
            foreach(Match stampMatch in times){
                double start=Time(stampMatch)-offset;
                var line=new Line{start=start,text=text.ToString()};
                if(times.Count==1)line.marks=marks;
                cues.Add(line);
            }
        }
        timed=cues.Any(c=>c.text.Length>0);
        if(!timed){lines=plain;return;}
        var ordered=cues.OrderBy(c=>c.start).ToArray();
        for(int i=0;i<ordered.Length;i++){
            Line l=ordered[i];
            if(l.text.Length==0)continue;
            double next=i+1<ordered.Length?ordered[i+1].start:Double.PositiveInfinity;
            if(next==l.start && ordered[i+1].text!="")continue;
            l.end=next>l.start?next:l.start+5;
            double last=l.start;
            l.marks.RemoveAll(m=>{
                if(m.time<last || m.time>l.end)return true;
                last=m.time;return false;
            });
            if(Double.IsInfinity(l.end))l.end=Math.Max(last+1,l.start+6);
            lines.Add(l);
        }
    }
    internal int Index(double position){
        int lo=0,hi=lines.Count;
        while(lo<hi){
            int mid=(lo+hi)/2;
            if(lines[mid].start<=position)lo=mid+1;else hi=mid;
        }
        return lo-1;
    }
}

sealed class Karaoke:Control {
    internal event Action<double> Seek;
    internal Lyrics song=new Lyrics("");
    class Row {
        public Lyrics.Line line;
        public string text;
        public int offset;
        public float width;
    }
    readonly List<Row> rows=new List<Row>();
    readonly Timer paintTimer=new Timer{Interval=40};
    readonly Stopwatch clock=new Stopwatch();
    readonly Color green=Color.FromArgb(69,255,62);
    string message="";
    bool running;
    double position,duration;
    int first,visibleCount,top,pitch,scroll=-1;
    DateTime resume;
    Font body;
    int units(int value){return (int)Math.Round(value*DeviceScale);}
    float DeviceScale=1;
    internal int WrappedRows {get{return rows.Count;}}
    internal Karaoke(){
        DoubleBuffered=true;
        ResizeRedraw=true;
        BackColor=Color.FromArgb(36,38,51);
        AccessibleName="Текст песни";
        paintTimer.Tick+=delegate{Invalidate();};
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            paintTimer.Dispose();
            if(body!=null)body.Dispose();
        }
        base.Dispose(disposing);
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);rows.Clear();scroll=-1;}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);Animate();}
    void Animate(){
        paintTimer.Enabled=Visible && song.timed && (running || scroll>=0);
    }
    internal void SetText(string text,string fallback){
        song=new Lyrics(text);
        message=fallback;
        rows.Clear();scroll=-1;
        Animate();Invalidate();
    }
    internal void SetClock(double seconds,double length,bool playing){
        if(Math.Abs(position-seconds)>1.5)scroll=-1;
        bool changed=seconds!=position || playing!=running || length!=duration;
        position=seconds;duration=length;running=playing;
        clock.Restart();
        Animate();
        if(changed && song.timed)Invalidate();
    }
    internal double Now {
        get{return position+(running?Math.Min(.55,clock.Elapsed.TotalSeconds):0);}
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);
        if(rows.Count<=visibleCount)return;
        scroll=Math.Max(0,Math.Min(rows.Count-visibleCount,first-3*Math.Sign(e.Delta)));
        resume=DateTime.UtcNow.AddSeconds(4);
        Animate();Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        Cursor=song.timed && e.Y>=top && e.Y<top+visibleCount*pitch?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);Focus();
        if(e.Button!=MouseButtons.Left || !song.timed)return;
        scroll=-1;Animate();Invalidate();
        if(e.Y<top || pitch<=0 || e.Y>=top+visibleCount*pitch)return;
        int n=first+(e.Y-top)/pitch;
        if(n<0 || n>=rows.Count || Seek==null)return;
        var r=rows[n];
        float x=e.X-(Width-r.width)/2;
        if(r.line.marks.Count==0 || x<0 || x>=r.width){Seek(r.line.start);return;}
        int index=0;
        using(var g=CreateGraphics())
        using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()){
            format.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.MeasureTrailingSpaces;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            foreach(var mark in r.line.marks){
                int local=mark.index-r.offset;
                if(local<=0)continue;
                if(local>=r.text.Length || g.MeasureString(r.text.Substring(0,local),body,Int32.MaxValue,format).Width>x)break;
                index=local;
            }
        }
        Seek(r.line.SeekTime(r.offset+index));
    }
    void LayoutRows(Graphics g,StringFormat format){
        int width=Width-units(36);
        if(width<=0)return;
        foreach(var line in song.lines){
            int offset=0;
            do{
                string rest=line.text.Substring(offset,Math.Min(256,line.text.Length-offset));
                int fit=rest.Length;
                if(g.MeasureString(rest,body,Int32.MaxValue,format).Width>width){
                    int lo=1,hi=fit;
                    while(lo<hi){
                        int mid=(lo+hi+1)/2;
                        if(g.MeasureString(rest.Substring(0,mid),body,Int32.MaxValue,format).Width<=width)lo=mid;
                        else hi=mid-1;
                    }
                    fit=lo;
                }
                if(fit>0 && fit+offset<line.text.Length){
                    int space=rest.LastIndexOf(' ',fit-1,fit);
                    if(space>0)fit=space+1;
                    if(fit>1 && Char.IsHighSurrogate(rest[fit-1]))fit--;
                }
                string part=rest.Substring(0,fit).TrimEnd();
                rows.Add(new Row{line=line,offset=offset,text=part,width=g.MeasureString(part,body,Int32.MaxValue,format).Width});
                offset+=fit;
            }while(offset<line.text.Length);
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;
        DeviceScale=g.DpiX/96;
        if(Width<units(44) || Height<units(66))return;
        if(body==null){
            body=new Font("Segoe UI",units(17),FontStyle.Bold,GraphicsUnit.Pixel);
        }
        var box=ClientRectangle;
        g.Clear(Color.Black);
        if(scroll>=0 && song.timed && DateTime.UtcNow>=resume){scroll=-1;Animate();}
        if(song.lines.Count==0){
            box.Inflate(-units(12),0);
            TextRenderer.DrawText(g,message,body,box,Color.LightGray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
            return;
        }
        pitch=units(28);
        using(var format=(StringFormat)StringFormat.GenericTypographic.Clone())
        using(var passed=new SolidBrush(Color.FromArgb(113,169,121)))
        using(var upcoming=new SolidBrush(Color.FromArgb(151,158,174)))
        using(var live=new SolidBrush(green)){
            format.FormatFlags|=StringFormatFlags.NoWrap;
            if(rows.Count==0)LayoutRows(g,format);
            double now=Now;
            int index=song.timed?song.Index(now):-1;
            var current=index>=0?song.lines[index]:null;
            double sung=current==null?0:current.Fraction(now)*current.text.Length;
            if(current!=null && duration>current.start && now>=duration)sung=current.text.Length;
            int anchor=current==null?0:rows.FindLastIndex(r=>r.line==current && r.offset<=sung);
            visibleCount=Math.Max(1,(box.Height-units(8))/pitch);
            first=scroll>=0?scroll:Math.Max(0,Math.Min(rows.Count-visibleCount,anchor-visibleCount/2));
            top=box.Top+(box.Height-visibleCount*pitch)/2;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for(int i=0;i<visibleCount && first+i<rows.Count;i++){
                var r=rows[first+i];
                float x=(Width-r.width)/2,y=top+i*pitch+(pitch-body.GetHeight(g))/2;
                bool active=r.line==current;
                Brush ink=active || !song.timed?Brushes.White:r.line.start<=now?passed:upcoming;
                g.DrawString(r.text,body,ink,x,y,format);
                if(!active || sung<=r.offset || r.text.Length==0)continue;
                double ratio=Math.Min(1,(sung-r.offset)/r.text.Length);
                var state=g.Save();
                g.SetClip(new RectangleF(x-1,y-1,(float)(ratio*r.width)+1,pitch+2));
                g.DrawString(r.text,body,live,x,y,format);
                g.Restore(state);
            }
        }
    }
}
