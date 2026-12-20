using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

partial class Player {
    sealed class AudioSettings {
        public bool hifi=true;
        public double? volume=null;
        public bool enabled=false;
        public int[] levels=new int[11]; // preamp followed by ten octave bands
    }
    readonly AudioSettings audio=new AudioSettings();
    Button eqButton;
    ToolPane eqPane;
    Equalizer eq;
    ContextMenuStrip presets;
    bool showEq;
    int volumeRevision;
    void SetupEqualizer(){
        eq=new Equalizer(this);
        eqPane=new ToolPane(this,"E Q U A L I Z E R",eq,420,192,false,ToggleEqualizer);
        eqPane.EqualizerControls(delegate{audio.enabled=!audio.enabled;ChangeEq();},SelectPreset,
            delegate{audio.levels=new int[11];ChangeEq();});
        SetupPresets();
        Register(eqPane);
        ShowEqStatus();
    }
    void ToggleEqualizer(){
        showEq=!showEq;
        if(showEq)eqPane.ShowPane();
        else eqPane.HidePane();
        ShowEqStatus();
        ArrangeDefaults();
    }
    string browserEqStatus="";
    void SendBrowserEq(){
        if(!browserFlow || !ready || IsDisposed || web.IsDisposed)return;
        if(!audio.enabled)browserEqStatus="";
        try{
            web.CoreWebView2.PostWebMessageAsJson(json.Serialize(new {soundAmpEq=true,levels=audio.enabled?audio.levels:null}));
        }catch(InvalidOperationException){browserEqStatus="bypass";}
    }
    void ShowEqStatus(){
        bool bypass=browserFlow && audio.enabled && browserEqStatus=="bypass";
        bool applied=audio.enabled && (!browserFlow || browserEqStatus=="on");
        eqButton.ForeColor=showEq || applied?lime:Color.White;
        tips.SetToolTip(eqButton,bypass?"Мой поток • обработка этого трека недоступна":"Локальный эквалайзер");
        eqPane.eqPower.ForeColor=applied?lime:Color.White;
        eqPane.eqPower.Text=audio.enabled?"ВКЛ":"ВЫКЛ";
        if(bypass){eqPane.Info("ПОТОК • БЕЗ EQ",false);return;}
        var choice=presets.Items.Cast<ToolStripMenuItem>().FirstOrDefault(p=>audio.levels.SequenceEqual((int[])p.Tag));
        eqPane.Info(choice==null?"СВОЯ НАСТРОЙКА":choice.Text.ToUpperInvariant(),false);
    }
    void ChangeEq(){
        eq.Invalidate();
        if(browserFlow)SendBrowserEq();
        else{
            try{ApplyOutput();}catch(Exception){FailLocalAudio();}
        }
        ShowEqStatus();
    }
    void SetupPresets(){
        // WinForms still uses the menu after Closed while dispatching the item click.
        presets=new ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=true,BackColor=BackColor,ForeColor=Color.White};
        eqPane.Disposed+=delegate{presets.Dispose();};
        Action<string,int[]> item=(name,levels)=>{
            var option=new ToolStripMenuItem(name){Tag=levels};
            option.Click+=delegate{
                audio.levels=(int[])levels.Clone();audio.enabled=true;ChangeEq();
            };
            presets.Items.Add(option);
        };
        item("Ровно",new int[11]);
        item("Больше баса",new[]{-5,5,5,3,1,0,0,0,0,0,0});
        item("Вокал",new[]{-4,-3,-2,-1,0,2,3,4,2,0,-1});
        item("Рок",new[]{-4,4,3,1,-1,-2,0,2,3,4,3});
        item("Электроника",new[]{-5,5,4,2,0,-1,1,0,2,3,4});
        item("Мягкое звучание",new[]{-2,1,2,1,1,0,0,-1,-2,-3,-4});
    }
    void SelectPreset(){
        foreach(ToolStripMenuItem item in presets.Items)item.Checked=audio.levels.SequenceEqual((int[])item.Tag);
        presets.Show(eqPane.eqPreset,new Point(0,eqPane.eqPreset.Height));
    }

    sealed class Equalizer:Control {
        readonly Player player;
        static readonly string[] labels={"PRE","31","62","125","250","500","1K","2K","4K","8K","16K"};
        int drag=-1,focus=0;
        int U(int value){return player.D(value);}
        int TopY {get{return U(13);}}
        int BottomY {get{return Height-U(25);}}
        float Slot {get{return (Width-U(29))/11f;}}
        int X(int i){return (int)Math.Round(U(23)+Slot*(i+.5)+(i==0?0:U(6)));}
        int Y(int v){return TopY+(12-v)*(BottomY-TopY)/24;}
        int Band(int x){
            int best=0;
            for(int i=1;i<11;i++)if(Math.Abs(x-X(i))<Math.Abs(x-X(best)))best=i;
            return best;
        }
        internal Equalizer(Player owner){
            player=owner;
            DoubleBuffered=ResizeRedraw=true;
            BackColor=Color.FromArgb(15,17,25);
            AccessibleName="Эквалайзер. Стрелки выбирают полосу и регулируют усиление. Home сбрасывает полосу.";
            Cursor=Cursors.Hand;
            LostFocus+=delegate{Invalidate();};
            GotFocus+=delegate{Invalidate();};
        }
        void Set(int i,int level){
            level=Math.Max(-12,Math.Min(12,level));
            if(player.audio.levels[i]==level && player.audio.enabled)return;
            player.audio.levels[i]=level;
            player.audio.enabled=true;
            player.ChangeEq();
        }
        void Slide(int y){Set(drag,(int)Math.Round(12-(y-TopY)*24.0/Math.Max(1,BottomY-TopY)));}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            Focus();focus=Band(e.X);Invalidate();
            if(e.Button==MouseButtons.Right || e.Clicks>1){Set(focus,0);return;}
            if(e.Button!=MouseButtons.Left)return;
            drag=focus;Capture=true;Slide(e.Y);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(Capture && drag>=0)Slide(e.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            drag=-1;Capture=false;base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e){
            base.OnMouseWheel(e);focus=Band(e.X);Set(focus,player.audio.levels[focus]+Math.Sign(e.Delta));
        }
        protected override bool IsInputKey(Keys key){
            return key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down || key==Keys.Home || base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            switch(e.KeyCode){
                case Keys.Left: focus=Math.Max(0,focus-1);break;
                case Keys.Right: focus=Math.Min(10,focus+1);break;
                case Keys.Up: Set(focus,player.audio.levels[focus]+1);break;
                case Keys.Down: Set(focus,player.audio.levels[focus]-1);break;
                case Keys.Home: Set(focus,0);break;
                default:return;
            }
            e.Handled=true;Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(BottomY<=TopY || Slot<5)return;
            var g=e.Graphics;
            var textFlags=TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
            using(var font=new Font("Consolas",Slot<U(23)?7:8,FontStyle.Bold))
            using(var ramp=new LinearGradientBrush(new Point(0,TopY),new Point(0,BottomY),Color.OrangeRed,Color.ForestGreen)){
                ramp.InterpolationColors=new ColorBlend{Colors=new[]{Color.OrangeRed,Color.Gold,Color.LimeGreen,Color.DarkGreen},Positions=new[]{0f,.3f,.6f,1f}};
                foreach(int v in new[]{12,6,0,-6,-12}){
                    g.DrawLine(v==0?Pens.SlateGray:Pens.DarkSlateGray,U(24),Y(v),Width-U(3),Y(v));
                    if(v%12==0)TextRenderer.DrawText(g,v>0?"+12":v.ToString(),font,new Rectangle(0,Y(v)-U(8),U(24),U(16)),Color.Silver,textFlags);
                }
                int w=Math.Min(U(18),(int)Slot-U(3));
                for(int i=0;i<11;i++){
                    int x=X(i),value=player.audio.levels[i],y=Y(value);
                    bool hot=Focused && focus==i;
                    if(i==0)g.DrawLine(Pens.SlateGray,(X(0)+X(1))/2,U(4),(X(0)+X(1))/2,Height-U(5));
                    g.FillRectangle(Brushes.Black,x-U(5),TopY-U(5),U(10),BottomY-TopY+U(10));
                    for(int yy=TopY;yy<=BottomY;yy+=Math.Max(2,U(4)))
                        g.FillRectangle(player.audio.enabled?(Brush)ramp:Brushes.DimGray,x-U(3),yy,U(6),U(3));
                    var knob=new Rectangle(x-w/2,y-U(5),w,U(11));
                    g.FillRectangle(hot?Brushes.Khaki:Brushes.LightSteelBlue,knob);
                    ControlPaint.DrawBorder3D(g,knob,Border3DStyle.Raised);
                    g.DrawLine(Pens.MidnightBlue,knob.Left+U(2),y,knob.Right-U(3),y);
                    TextRenderer.DrawText(g,labels[i],font,new Rectangle(x-(int)Slot/2,Height-U(18),(int)Slot,U(16)),
                        hot?Color.Gold:player.audio.enabled?player.lime:Color.Silver,textFlags);
                    if(hot && BottomY-TopY>=U(45)){
                        int labelY=value>0?BottomY-U(11):TopY-U(4);
                        var box=new Rectangle(x-(int)Slot/2,labelY,(int)Slot,U(15));
                        g.FillRectangle(Brushes.Black,box);
                        TextRenderer.DrawText(g,value.ToString("+0;-0;0"),font,box,Color.Gold,textFlags);
                    }
                }
            }
        }
    }
}
