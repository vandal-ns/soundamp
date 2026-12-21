using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SoundAmp.Core;

// Extracted from Karaoke.cs. No UI, browser or platform clock is required.
public sealed class Lyrics {
    public class Mark {
        public int index;
        public double time;
    }
    public class Line {
        public string text="";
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
    public readonly List<Line> lines=new List<Line>();
    public readonly bool timed;
    public Lyrics(string input){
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
    public int Index(double position){
        int lo=0,hi=lines.Count;
        while(lo<hi){
            int mid=(lo+hi)/2;
            if(lines[mid].start<=position)lo=mid+1;else hi=mid;
        }
        return lo-1;
    }
}
