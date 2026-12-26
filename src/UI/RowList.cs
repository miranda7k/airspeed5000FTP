using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AirSpeed {
 enum RowMark {None,Done,Warning,Failed}
 class RowEntry {
  public string Title="",Sub="",Note="",Badge="";
  public Color BadgeColor=Theme.Muted;public Color? NoteColor;
  public bool HasCheck,Checked,Removable=true;
  public double Percent=-1;public object Tag;
  // Steps of the work, drawn as one line in pieces. Step is the running one (Steps.Length when all are done), Part how much of it is done,
  // and Waits says that nobody knows how long it takes. Picture is shown at the left once there is one.
  public string[] Steps;public int Step;public double Part;public bool Waits;public RowMark Mark;public Image Picture;
  internal double Shown,Line;internal readonly Ease Hover=new Ease(.07),Y=new Ease(.09),Appear=new Ease(.12),Settled=new Ease(.16),Glow=new Ease(.6),Lit=new Ease(.2);internal bool Placed;internal RowMark Drawn;
 }
 // Cards and destinations: tall rows with a state badge, a progress line and a remove cross.
 class RowList:Control {
  public readonly List<RowEntry> Rows=new List<RowEntry>();
  public string Empty="";public event Action SelectionChanged,CheckedChanged;public event Action<RowEntry> Removed;
  // Rows with a picture and the names of the steps need a little more.
  public int RowHeight=76;public bool Pictures;const int Gap=6;double phase,late;int scroll;RowEntry selected,hot;bool hotCross;
  public RowList(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);TabStop=true;}
  public RowEntry Selected {get{return selected;}set{if(selected==value)return;selected=value;Invalidate();if(SelectionChanged!=null)SelectionChanged();}}
  int MaxScroll {get{return Math.Max(0,Rows.Count*(RowHeight+Gap)-Gap-Height);}}
  Rectangle Bounds2(int i){return new Rectangle(0,i*(RowHeight+Gap)-scroll,Width-(MaxScroll>0?8:0),RowHeight);}
  Rectangle Cross(Rectangle r){return new Rectangle(r.Right-26,r.Y+6,20,20);}
  Rectangle Box(Rectangle r){return new Rectangle(r.X+10,r.Y+11,16,16);}
  RowEntry At(Point p){for(int i=0;i<Rows.Count;i++)if(Bounds2(i).Contains(p))return Rows[i];return null;}
  void Animate(){Motion.Run(this,delegate(double dt){
   if(IsDisposed)return false;bool more=false;
   for(int i=0;i<Rows.Count;i++){
    RowEntry r=Rows[i];Rectangle at=Drawn(i);
    if(!r.Placed){r.Placed=true;r.Y.Value=r.Y.Target=i*(RowHeight+Gap);r.Appear.Target=1;r.Drawn=r.Mark;r.Settled.Value=r.Settled.Target=r.Mark==RowMark.None?0:1;r.Line=Reach(r);r.Lit.Value=r.Lit.Target=r.Picture==null?0:1;}
    r.Y.Target=i*(RowHeight+Gap);if(r.Drawn!=r.Mark){r.Drawn=r.Mark;r.Settled.Value=0;r.Settled.Target=r.Mark==RowMark.None?0:1;if(r.Mark==RowMark.Done)r.Glow.Value=1;}if(r.Picture!=null)r.Lit.Target=1;
    bool moves=r.Hover.Step(dt)|r.Y.Step(dt)|r.Appear.Step(dt)|r.Settled.Step(dt)|r.Glow.Step(dt)|r.Lit.Step(dt)|Near(ref r.Shown,Math.Max(0,r.Percent),.05,dt)|Near(ref r.Line,Reach(r),.002,dt);
    // Only the rows that change are drawn again: the processor belongs to the conversions.
    if(moves){more=true;at=Rectangle.Union(at,Drawn(i));Invalidate(Rectangle.Inflate(at,2,2));}
   }
   bool waits=Visible&&Rows.Exists(delegate(RowEntry r){return r.Waits&&r.Steps!=null;});
   if(waits){late+=dt;if(late>=.03){phase=(phase+late/1.6)%1;late=0;for(int i=0;i<Rows.Count;i++)if(Rows[i].Waits&&Rows[i].Steps!=null){Rectangle b=Drawn(i);if(b.Bottom>0&&b.Top<Height){Invalidate(new Rectangle(b.X,b.Bottom-8,b.Width,8));Update();}}}}
   return more||waits;});}
  static bool Near(ref double value,double target,double close,double dt){if(value==target)return false;if(Math.Abs(target-value)<=close)value=target;else value+=(target-value)*(1-Math.Exp(-dt/.12));return true;}
  static double Reach(RowEntry r){return r.Steps==null?0:Math.Min(r.Steps.Length,r.Step+(r.Waits?0:Math.Max(0,Math.Min(1,r.Part))));}
  // Where the row is now, on the way to its place.
  Rectangle Drawn(int i){Rectangle b=Bounds2(i);RowEntry r=Rows[i];if(r.Placed)b.Y=(int)Math.Round(r.Y.Value+12*(1-r.Appear.Value))-scroll;return b;}
  // Call after changing rows.
  public void Sync(){if(selected!=null&&!Rows.Contains(selected))Selected=null;scroll=Math.Max(0,Math.Min(scroll,MaxScroll));Animate();Invalidate();}
  void SetHot(RowEntry r,bool cross){if(cross!=hotCross){hotCross=cross;Invalidate();}if(r==hot)return;if(hot!=null)hot.Hover.Target=0;hot=r;if(r!=null)r.Hover.Target=1;Cursor=r==null?Cursors.Default:Cursors.Hand;Animate();}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);RowEntry r=At(e.Location);SetHot(r,r!=null&&r.Removable&&Cross(Bounds2(Rows.IndexOf(r))).Contains(e.Location));}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);SetHot(null,false);}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);Focus();RowEntry r=At(e.Location);if(r==null||e.Button!=MouseButtons.Left)return;Rectangle b=Bounds2(Rows.IndexOf(r));
   if(r.Removable&&Cross(b).Contains(e.Location)){if(Removed!=null)Removed(r);return;}
   if(r.HasCheck&&Rectangle.Inflate(Box(b),6,6).Contains(e.Location))Toggle(r);
   Selected=r;
  }
  void Toggle(RowEntry r){r.Checked=!r.Checked;Invalidate();if(CheckedChanged!=null)CheckedChanged();}
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);scroll=Math.Max(0,Math.Min(MaxScroll,scroll-e.Delta/2));Invalidate();}
  protected override bool IsInputKey(Keys key){return key==Keys.Up||key==Keys.Down||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);int i=selected==null?-1:Rows.IndexOf(selected);
   if(e.KeyCode==Keys.Down&&i+1<Rows.Count)Selected=Rows[i+1];else if(e.KeyCode==Keys.Up&&i>0)Selected=Rows[i-1];
   else if(e.KeyCode==Keys.Space&&selected!=null&&selected.HasCheck)Toggle(selected);
   else if(e.KeyCode==Keys.Delete&&selected!=null&&selected.Removable&&Removed!=null)Removed(selected);else return;
   e.Handled=true;int at=selected==null?-1:Rows.IndexOf(selected);if(at>=0){Rectangle b=Bounds2(at);if(b.Top<0)scroll+=b.Top;else if(b.Bottom>Height)scroll+=b.Bottom-Height;}Invalidate();
  }
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  const TextFormatFlags Line=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;Color back=Ink.BackOf(this);g.Clear(back);
   if(Rows.Count==0){TextRenderer.DrawText(g,Empty,Font,new Rectangle(8,0,Width-16,Height),Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);return;}
   using(Font strong=new Font(Font,FontStyle.Bold))using(Font small=new Font(Font.FontFamily,Font.Size-1f))
    for(int i=0;i<Rows.Count;i++){
     RowEntry r=Rows[i];Rectangle b=Drawn(i);if(b.Bottom<0||b.Top>Height||!e.ClipRectangle.IntersectsWith(b))continue;bool on=r==selected;double seen=r.Placed?r.Appear.Value:0;
     g.SmoothingMode=SmoothingMode.AntiAlias;RectangleF box=new RectangleF(b.X+.5f,b.Y+.5f,b.Width-1,b.Height-1);
     Color fill=Ink.Mix(back,Ink.Mix(Theme.Raised,on?Ink.Mix(Theme.RaisedHover,Theme.Accent,.12):Theme.RaisedHover,on?1:r.Hover.Value),seen);
     Func<Color,Color> ink=delegate(Color c){return Ink.Mix(fill,c,seen);};
     Ink.Fill(g,box,6,fill);Ink.Stroke(g,box,6,Ink.Mix(ink(on?Ink.Mix(Theme.Border,Theme.Accent,Focused?.9:.6):Theme.Border),Theme.Success,r.Glow.Value*.8),1);
     // While only the light goes by, the rest of the row is not drawn again.
     bool all=e.ClipRectangle.Top<b.Bottom-8;int left=b.X+12,right=b.Right-12,text=b.X+10;
     if(Pictures&&b.Width>460){Rectangle p=new Rectangle(b.X+8,b.Y+8,(RowHeight-16)*16/9,RowHeight-16);if(all)Photo(g,p,r,fill,seen);left=text=p.Right+12;}
     bool named=r.Steps!=null&&RowHeight>=84;RectangleF line=new RectangleF(text+2,b.Bottom-(named?8:6),b.Right-12-text-2,3);if(!all&&r.Steps!=null){Track(g,line,r,small,false,ink);continue;}
     if(r.HasCheck){Rectangle c=Box(b);DrawCheck(g,c,r.Checked);left=c.Right+8;}
     if(r.Removable){Rectangle x=Cross(b);bool h=hotCross&&hot==r;if(h)Ink.Fill(g,x,4,Ink.Mix(fill,Theme.Danger,.75));Icons.Draw(g,Glyph.Close,RectangleF.Inflate(x,-3,-3),h?Color.White:ink(Theme.Muted));right=x.Left-8;}
     g.SmoothingMode=SmoothingMode.Default;
     if(r.Badge!=""){
      Color c=Ink.Mix(r.BadgeColor,Color.White,.3);Size s=TextRenderer.MeasureText(r.Badge,small,Size.Empty,TextFormatFlags.NoPadding);Rectangle p=new Rectangle(right-s.Width,b.Y+9,s.Width+2,19);
      TextRenderer.DrawText(g,r.Badge,small,p,ink(c),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);right=p.Left-6;
      // The name comes before the sign when there is no room for both.
      if(r.Mark!=RowMark.None&&right-21-left>=Math.Min(200,TextRenderer.MeasureText(r.Title,strong).Width)){Sign(g,new RectangleF(right-15,b.Y+11,15,15),r.Mark,ink(c),r.Settled.Value);right-=21;}
     }
     TextRenderer.DrawText(g,r.Title,strong,new Rectangle(left,b.Y+8,Math.Max(0,right-left),22),ink(Theme.Text),Line);
     int width=Math.Max(0,b.Right-10-text);
     TextRenderer.DrawText(g,r.Sub,small,new Rectangle(text,b.Y+(named?28:31),width,17),ink(Theme.Muted),Line);
     TextRenderer.DrawText(g,r.Note,small,new Rectangle(text,b.Y+(named?45:49),width,17),ink(r.NoteColor??Theme.Muted),Line);
     if(r.Steps!=null)Track(g,line,r,small,named,ink);
     else if(r.Percent>=0){RectangleF bar=new RectangleF(b.X+12,b.Bottom-6,b.Width-24,3);g.SmoothingMode=SmoothingMode.AntiAlias;Ink.Fill(g,bar,1.5f,ink(Theme.Well));bar.Width=(float)(bar.Width*Math.Min(100,r.Shown)/100);if(bar.Width>1)Ink.Fill(g,bar,1.5f,ink(r.BadgeColor));}
    }
   if(MaxScroll>0){g.SmoothingMode=SmoothingMode.AntiAlias;float all=Rows.Count*(RowHeight+Gap)-Gap,h=Math.Max(24,Height*Height/all);Ink.Fill(g,new RectangleF(Width-4,(Height-h)*scroll/MaxScroll,4,h),2,Theme.BorderHover);}
  }
  // One piece for each step. The running one fills up, or lets a light go by when there is no way to know how long it takes.
  void Track(Graphics g,RectangleF area,RowEntry r,Font font,bool named,Func<Color,Color> ink){
   int n=r.Steps.Length;float gap=5,w=(area.Width-gap*(n-1))/n;if(w<4)return;bool ended=r.Mark!=RowMark.None;
   for(int i=0;i<n;i++){
    RectangleF s=new RectangleF(area.X+i*(w+gap),area.Y,w,area.Height);double part=Math.Max(0,Math.Min(1,r.Line-i));bool here=i==r.Step;g.SmoothingMode=SmoothingMode.AntiAlias;
    Color done=r.Mark==RowMark.Done?Theme.Success:Theme.Accent;Ink.Fill(g,s,1.5f,ink(Theme.Well));
    if(here&&ended&&r.Mark!=RowMark.Done)Ink.Fill(g,s,1.5f,ink(r.Mark==RowMark.Failed?Theme.Danger:Theme.Warning));
    else if(part>0){RectangleF f=s;f.Width=(float)(w*part);if(f.Width>1)Ink.Fill(g,f,1.5f,ink(done));}
    if(here&&r.Waits&&!ended){
     Ink.Fill(g,s,1.5f,ink(Ink.Mix(Theme.Well,Theme.Accent,.3)));float half=w*.35f,x=s.X-half+(float)phase*(w+2*half);RectangleF light=RectangleF.Intersect(s,new RectangleF(x-half,s.Y,half*2,s.Height));
     if(light.Width>1)using(LinearGradientBrush b=new LinearGradientBrush(new RectangleF(x-half-1,s.Y-1,half*2+2,s.Height+2),Color.Transparent,Theme.Accent,0f)){ColorBlend c=new ColorBlend(3);c.Colors=new Color[]{Ink.Alpha(Theme.Accent,0),Theme.AccentHover,Ink.Alpha(Theme.Accent,0)};c.Positions=new float[]{0,.5f,1};b.InterpolationColors=c;g.FillRectangle(b,light);}
    }
    if(named){g.SmoothingMode=SmoothingMode.Default;Color c=i<r.Step?Theme.Muted:here&&!ended?Theme.Text:here?(r.Mark==RowMark.Failed?Theme.DangerText:Theme.WarningText):Ink.Mix(Theme.Raised,Theme.Muted,.55);TextRenderer.DrawText(g,r.Steps[i],font,new Rectangle((int)s.X+1,(int)s.Y-17,(int)w+4,16),ink(c),TextFormatFlags.Left|TextFormatFlags.Bottom|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);}
   }
  }
  // The frame of the clip comes in softly when it is ready. Until then, a quiet place for it.
  void Photo(Graphics g,Rectangle p,RowEntry r,Color fill,double seen){
   Ink.Fill(g,p,4,Ink.Mix(fill,Theme.Well,.75*seen));double lit=r.Picture==null?0:r.Lit.Value;if(lit<1)Icons.Draw(g,Glyph.Play,new RectangleF(p.X+p.Width/2f-8,p.Y+p.Height/2f-8,16,16),Ink.Mix(fill,Theme.BorderHover,seen*(1-lit)));
   if(lit<=0)return;GraphicsState old=g.Save();
   using(GraphicsPath path=Ink.Round(p,4))using(System.Drawing.Imaging.ImageAttributes fade=new System.Drawing.Imaging.ImageAttributes()){fade.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix{Matrix33=(float)lit});g.SetClip(path,CombineMode.Intersect);g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(r.Picture,p,0,0,r.Picture.Width,r.Picture.Height,GraphicsUnit.Pixel,fade);}
   g.Restore(old);
  }
  // A ring that closes, and then the sign inside it.
  static void Sign(Graphics g,RectangleF b,RowMark mark,Color color,double t){
   if(t<=0)return;SmoothingMode old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;float s=b.Width;
   using(Pen p=new Pen(color,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
    g.DrawArc(p,b.X+1,b.Y+1,s-2,s-2,-90,(float)(360*Math.Min(1,t/.6)));double k=Math.Max(0,Math.Min(1,(t-.5)/.5));
    if(k>0&&mark==RowMark.Done){PointF a=new PointF(b.X+.3f*s,b.Y+.52f*s),m=new PointF(b.X+.45f*s,b.Y+.67f*s),z=new PointF(b.X+.72f*s,b.Y+.36f*s);float first=(float)Math.Min(1,k/.4),rest=(float)Math.Max(0,(k-.4)/.6);g.DrawLine(p,a,new PointF(a.X+(m.X-a.X)*first,a.Y+(m.Y-a.Y)*first));if(rest>0)g.DrawLine(p,m,new PointF(m.X+(z.X-m.X)*rest,m.Y+(z.Y-m.Y)*rest));}
    else if(k>0&&mark==RowMark.Warning){g.DrawLine(p,b.X+.5f*s,b.Y+.29f*s,b.X+.5f*s,b.Y+(.29f+.26f*(float)k)*s);if(k>.8)g.DrawLine(p,b.X+.5f*s,b.Y+.71f*s,b.X+.5f*s+.1f,b.Y+.71f*s);}
    else if(k>0){float d=.17f*s*(float)k,cx=b.X+s/2,cy=b.Y+s/2;g.DrawLine(p,cx-d,cy-d,cx+d,cy+d);g.DrawLine(p,cx+d,cy-d,cx-d,cy+d);}
   }
   g.SmoothingMode=old;
  }
  public static void DrawCheck(Graphics g,Rectangle c,bool value){
   SmoothingMode old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;RectangleF r=new RectangleF(c.X+.5f,c.Y+.5f,c.Width-1,c.Height-1);
   Ink.Fill(g,r,3,value?Theme.Go:Theme.Well);Ink.Stroke(g,r,3,value?Theme.Go:Theme.BorderHover,1);if(value)Icons.Draw(g,Glyph.Check,RectangleF.Inflate(r,-2,-2),Color.White);g.SmoothingMode=old;
  }
 }
}
