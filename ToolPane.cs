using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class Player {
    sealed partial class ToolPane:DockWindow {
        internal readonly Control content;
        readonly Player player;
        readonly Action close;
        readonly bool right;
        readonly Size normalMinimum;
        internal readonly Button shade,expand,cross;
        readonly ToolTip tooltips=new ToolTip();
        internal Button previous,play,next,action,back,wave;
        internal Button eqPower,eqPreset,eqReset;
        internal string caption,status="";
        bool placed;
        Point? hiddenOffset;
        int expandedHeight;
        Rectangle restore;
        readonly Font head,small;
        internal ToolPane(Player owner,string label,Control body,int width,int height,bool toRight,Action dismiss){
            player=owner;right=toRight;close=dismiss;
            content=body is QueueList?new ListSurface((QueueList)body,D(15)):body;
            Text=caption=label;
            Icon=owner.Icon;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;
            KeyPreview=true;
            head=new Font("Consolas",9,FontStyle.Bold);
            small=new Font("Consolas",8,FontStyle.Bold);
            MinimumSize=normalMinimum=new Size(D(272),D(128));
            Size=new Size(D(width),D(height));
            Controls.Add(content);
            content.Visible=true;
            shade=ButtonAt("–","Свернуть до заголовка",ToggleShade);
            expand=ButtonAt("□","Развернуть или восстановить",Expand);
            cross=ButtonAt("×","Закрыть окно",dismiss);
            FormClosing+=(o,e)=>{
                if(e.CloseReason==CloseReason.UserClosing && !owner.IsDisposed){e.Cancel=true;dismiss();}
            };
            KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;dismiss();}};
            Resize+=delegate{Arrange();};
            Activated+=delegate{Invalidate();};
            Deactivate+=delegate{Invalidate();};
            Arrange();
        }
        internal void Transport(Action refresh){
            previous=ButtonAt("|◀","Предыдущий трек",()=>player.Command(PlayerCommand.Previous,0));
            play=ButtonAt("▶","Воспроизведение или пауза",()=>player.Command(PlayerCommand.Toggle,0));
            next=ButtonAt("▶|","Следующий трек",()=>player.Command(PlayerCommand.Next,0));
            if(refresh!=null)action=ButtonAt("↻","Обновить очередь",refresh);
            Arrange();
        }
        internal void Library(Action goBack,Action open,Action refresh){
            back=ButtonAt("‹ НАЗАД","К плейлистам",goBack);
            play=ButtonAt("ОТКРЫТЬ","Открыть выбранную строку",open);
            wave=ButtonAt("▶ "+player.FlowName,"Запустить «"+player.FlowName+"»",player.StartWave);
            wave.ForeColor=player.lime;
            wave.Visible=player.recommendations!=null || player.pages!=null;
            action=ButtonAt("↻","Обновить плейлисты",refresh);
            Arrange();
        }
        internal void EqualizerControls(Action power,Action preset,Action reset){
            eqPower=ButtonAt("ВЫКЛ","Включить или отключить обработку звука",power);
            eqPreset=ButtonAt("ПРЕСЕТЫ ▾","Выбрать настройку",preset);
            eqReset=ButtonAt("СБРОС","Установить все уровни на 0 дБ",reset);
            Arrange();
        }
        Button ButtonAt(string value,string hint,Action run){
            var b=new Key{Text=value,Font=small,AccessibleName=hint,ForeColor=Color.White,Cursor=Cursors.Hand,
                FlatStyle=FlatStyle.Flat,TabStop=false};
            b.Click+=delegate{run();};
            Controls.Add(b);
            tooltips.SetToolTip(b,hint);
            return b;
        }
        internal void Info(string text,bool playing){
            if(status!=text){status=text;Invalidate();}
            if(previous!=null)play.Text=playing?"Ⅱ":"▶";
        }
        Point OffsetFromPlayer(){
            var origin=player.WindowState==FormWindowState.Normal?player.Location:player.RestoreBounds.Location;
            return new Point(Left-origin.X,Top-origin.Y);
        }
        Rectangle RelativeBounds(Point offset,Size size){
            var target=new Rectangle(player.Left+offset.X,player.Top+offset.Y,size.Width,size.Height);
            var area=Screen.FromRectangle(target).WorkingArea;
            return Fit(target,area);
        }
        internal void HidePane(){
            if(Visible && placed)hiddenOffset=OffsetFromPlayer();
            Hide();
        }
        internal void ShowPane(){
            if(hiddenOffset.HasValue && restore.IsEmpty){
                Bounds=RelativeBounds(hiddenOffset.Value,Size);
            }else if(!placed || adjustments==0 && restore.IsEmpty){
                Place(right);
                placed=true;
            }
            else if(!Screen.FromRectangle(Bounds).WorkingArea.IntersectsWith(Bounds))Place(right);
            hiddenOffset=null;
            TopMost=player.TopMost;
            if(!Visible)Show(player);
            if(folded)ToggleShade();
            player.ArrangeDefaults();
            Activate();content.SelectNextControl(null,true,true,true,true);
            if(!(content is ListSurface))content.Focus();
        }
        internal bool CanArrange {get{return !Visible || (adjustments==0 && !folded && restore.IsEmpty);}}
        protected override void TitleDoubleClick(){ToggleShade();}
        internal void ToggleShade(){
            if(!folded){
                expandedHeight=Height;
                folded=true;
                MinimumSize=new Size(normalMinimum.Width,D(27));
                Height=D(27);
            }else{
                folded=false;
                MinimumSize=normalMinimum;
                Bounds=Fit(new Rectangle(Left,Top,Width,expandedHeight),Screen.FromControl(this).WorkingArea);
            }
            shade.Text=folded?"+":"–";
            tooltips.SetToolTip(shade,folded?"Восстановить":"Свернуть до заголовка");
            Arrange();
        }
        void Expand(){
            if(folded)ToggleShade();
            var a=Screen.FromControl(this).WorkingArea;
            if(!restore.IsEmpty && Bounds==a){Bounds=Fit(restore,a);restore=Rectangle.Empty;}
            else {restore=Bounds;Bounds=a;}
        }
        void Arrange(){
            int x=Width-D(27);
            cross.SetBounds(x,D(5),D(21),D(17));
            expand.SetBounds(x-D(23),D(5),D(21),D(17));
            shade.SetBounds(x-D(46),D(5),D(21),D(17));
            foreach(Control c in Controls)if(c!=shade && c!=expand && c!=cross)c.Visible=!folded;
            if(folded)return;
            int y=Height-D(28);
            content.SetBounds(D(8),D(28),Width-D(16),Math.Max(1,Height-D(62)));
            if(eqPower!=null){
                eqPower.SetBounds(D(9),y,D(49),D(21));
                eqPreset.SetBounds(D(61),y,D(84),D(21));
                eqReset.SetBounds(Width-D(65),y,D(55),D(21));
            }
            if(previous!=null){
                previous.SetBounds(D(9),y,D(34),D(21));
                play.SetBounds(D(44),y,D(36),D(21));
                next.SetBounds(D(81),y,D(34),D(21));
            }
            if(back!=null){
                bool narrow=Width<D(316);
                back.Text=narrow?"‹":"‹ НАЗАД";
                back.SetBounds(D(9),y,D(narrow?23:65),D(21));
                play.SetBounds(D(narrow?35:77),y,D(72),D(21));
                wave.SetBounds(D(narrow?110:152),y,D(96),D(21));
            }
            if(action!=null)action.SetBounds(Width-D(51),y,D(31),D(21));
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            using(var bg=new LinearGradientBrush(ClientRectangle,Color.FromArgb(70,71,96),Color.FromArgb(33,36,49),90f))g.FillRectangle(bg,ClientRectangle);
            ControlPaint.DrawBorder3D(g,ClientRectangle,Border3DStyle.Raised);
            int end=Width-D(79);
            int size=Math.Min(end-D(32),TextRenderer.MeasureText(caption,head).Width+D(8));
            int left=D(8)+(end-D(8)-size)/2;
            for(int y=8;y<=19;y+=3){
                g.DrawLine(Pens.SlateGray,D(8),D(y),left-D(2),D(y));
                g.DrawLine(Pens.SlateGray,left+size+D(2),D(y),end,D(y));
            }
            const TextFormatFlags flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g,caption,head,new Rectangle(left,D(2),size,D(23)),ContainsFocus?Color.White:Color.Gainsboro,flags|TextFormatFlags.HorizontalCenter);
            if(folded)return;
            var frame=content.Bounds;frame.Inflate(D(2),D(2));
            ControlPaint.DrawBorder3D(g,frame,Border3DStyle.Sunken);
            int l=back==null?D(122):wave.Right+D(5),r=Width-D(action==null?21:56);
            if(eqPower!=null){l=eqPreset.Right+D(5);r=eqReset.Left-D(5);}
            if(r-l>=D(29)){
                var info=new Rectangle(l,Height-D(27),r-l,D(19));
                g.FillRectangle(Brushes.Black,info);
                TextRenderer.DrawText(g,status,small,info,player.lime,flags|TextFormatFlags.HorizontalCenter);
            }
            for(int i=4;i<=13;i+=3)g.DrawLine(Pens.SlateGray,Width-D(i+3),Height-D(4),Width-D(4),Height-D(i+3));
        }
        protected override void Dispose(bool disposing){
            if(disposing && !IsDisposed){tooltips.Dispose();head.Dispose();small.Dispose();}
            base.Dispose(disposing);
        }
    }
}
