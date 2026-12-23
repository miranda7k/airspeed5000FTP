using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AirSpeed {
 static class Timecode {
  // SMPTE drop-frame for 29.97: HH:MM:SS;FF, as shown on playout and NLE monitors.
  public static string Format(double seconds){
   long frames=Math.Max(0,JoinPlanner.FramesOf(seconds));
   long d=frames/17982,m=frames%17982;
   long n=frames+18*d+(m>1?2*((m-2)/1798):0);
   return (n/108000).ToString("00")+":"+(n/1800%60).ToString("00")+":"+(n/30%60).ToString("00")+";"+(n%30).ToString("00");
  }
  public static string Short(double seconds){
   int s=(int)Math.Round(seconds);
   return s>=3600?(s/3600)+":"+(s/60%60).ToString("00")+":"+(s%60).ToString("00"):(s/60)+":"+(s%60).ToString("00");
  }
  public static double Snap(double seconds){return JoinPlanner.SecondsAt(JoinPlanner.FramesOf(seconds));}
 }

 class TimelineClip {
  public SourceMedia Media;
  public List<Bitmap> Thumbs=new List<Bitmap>();
  public float[] Wave;
  public readonly Ease Hover=new Ease(.07);
  public string Name {get{return Media.Name;}}
  public void Dispose(){foreach(Bitmap b in Thumbs)if(b!=null)b.Dispose();Thumbs.Clear();}
  public static Bitmap Picture(byte[] bgr,int width,int height){
   if(bgr==null)return null;
   Bitmap bitmap=new Bitmap(width,height,PixelFormat.Format24bppRgb);
   BitmapData data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
   try{for(int y=0;y<height;y++)Marshal.Copy(bgr,y*width*3,new IntPtr(data.Scan0.ToInt64()+(long)y*data.Stride),width*3);}
   finally{bitmap.UnlockBits(data);}
   return bitmap;
  }
 }

 // Simple ripple timeline: one video lane, one audio lane. Drag edges to trim, drag a clip to reorder.
 class TimelineView:Control {
  public readonly List<TimelineClip> Clips=new List<TimelineClip>();
  public event Action Changed,SelectionChanged,PlayToggle,Released;
  public bool Dragging {get{return drag!=Drag.None;}}
  public event Action<double> Seek;
  public event Action<int,double> Scrub;      // clip index, source seconds: the frame under a trim edge
  public event Action<string[]> FilesDropped;
  public event Action<int> RemoveRequested;
  const int Ruler=30,VideoLane=66,AudioLane=36,Gap=5,Side=12,Edge=8,Foot=26;
  // Times are read from a distance: larger than the rest of the interface.
  readonly Font times=new Font("Consolas",10.5f),total=new Font("Consolas",13,FontStyle.Bold);
  const double MinimumClip=0.5;
  int selected=-1,hover=-1,hoverEdge;
  double pps=40,scroll,playhead;
  bool fit=true;
  enum Drag {None,Seek,Pending,Move,TrimIn,TrimOut}
  Drag drag;int dragClip,dropAt=-1,pressX;double grabIn,grabOut,grabOffset;
  public TimelineView(){
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
   TabStop=true;AllowDrop=true;Height=Ruler+VideoLane+AudioLane+Gap*2+Foot;
  }
  protected override void Dispose(bool disposing){if(disposing){times.Dispose();total.Dispose();}base.Dispose(disposing);}
  public int Selected {get{return selected;}set{int v=Math.Max(-1,Math.Min(Clips.Count-1,value));if(v==selected)return;selected=v;Invalidate();if(SelectionChanged!=null)SelectionChanged();}}
  public double Playhead {get{return playhead;}set{double v=Math.Max(0,Math.Min(Total,value));if(Math.Abs(v-playhead)<0.0001)return;playhead=v;Follow();Invalidate();}}
  public double Total {get{double t=0;foreach(TimelineClip c in Clips)t+=JoinPlanner.SecondsAt(JoinPlanner.FramesOf(c.Media.Duration));return t;}}
  public double StartOf(int index){double t=0;for(int i=0;i<index&&i<Clips.Count;i++)t+=JoinPlanner.SecondsAt(JoinPlanner.FramesOf(Clips[i].Media.Duration));return t;}
  public int ClipAt(double time){double t=0;for(int i=0;i<Clips.Count;i++){double d=JoinPlanner.SecondsAt(JoinPlanner.FramesOf(Clips[i].Media.Duration));if(time<t+d)return i;t+=d;}return Clips.Count-1;}
  public void Fit(){fit=true;Relayout();}
  void Relayout(){
   double total=Math.Max(1,Total);
   if(fit){pps=Math.Max(2,(Width-Side*2)/total);scroll=0;}
   scroll=Math.Max(0,Math.Min(scroll,Math.Max(0,total*pps-(Width-Side*2))));
   Invalidate();
  }
  public void Commit(bool changed){Relayout();if(changed&&Changed!=null)Changed();}
  float X(double time){return (float)(Side+time*pps-scroll);}
  double TimeAt(int x){return Math.Max(0,Math.Min(Total,(x-Side+scroll)/pps));}
  void Follow(){
   if(fit||drag!=Drag.None)return;
   float x=X(playhead);
   if(x>Width-Side-30){scroll+=x-(Width-Side*2)*0.25;Relayout();}
   else if(x<Side){scroll=Math.Max(0,scroll-(Side-x)-(Width-Side*2)*0.25);Relayout();}
  }
  protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Relayout();}
  RectangleF Block(int i){float x0=X(StartOf(i)),x1=X(StartOf(i+1));return new RectangleF(x0+1,Ruler+Gap,Math.Max(2,x1-x0-2),VideoLane);}
  RectangleF Lane(int i){RectangleF b=Block(i);return new RectangleF(b.X,b.Bottom+Gap,b.Width,AudioLane);}
  // At the seam between two clips, the side the mouse is on decides which edge is trimmed.
  void HitTest(Point p,out int clip,out int edge){
   clip=-1;edge=0;
   for(int i=0;i<Clips.Count;i++){
    RectangleF b=Block(i);
    if(p.Y<b.Top||p.Y>b.Bottom+Gap+AudioLane)continue;
    if(b.Width>Edge*3){
     if(p.X>=b.Left-1&&p.X-b.Left<=Edge){clip=i;edge=-1;return;}
     if(p.X<=b.Right+1&&b.Right-p.X<=Edge){clip=i;edge=1;return;}
    }
    if(p.X>=b.Left&&p.X<=b.Right){clip=i;return;}
   }
  }
  void SetHover(int clip){
   if(clip==hover)return;
   if(hover>=0&&hover<Clips.Count)Clips[hover].Hover.Target=0;
   hover=clip;
   if(hover>=0)Clips[hover].Hover.Target=1;
   Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=false;foreach(TimelineClip c in Clips)more|=c.Hover.Step(dt);Invalidate();return more;});
  }
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);Focus();if(e.Button!=MouseButtons.Left)return;
   int clip,edge;HitTest(e.Location,out clip,out edge);pressX=e.X;
   if(e.Y<Ruler||clip<0){drag=Drag.Seek;SeekTo(TimeAt(e.X));Capture=true;return;}
   Selected=clip;dragClip=clip;grabIn=Clips[clip].Media.In;grabOut=Clips[clip].Media.End;
   drag=edge<0?Drag.TrimIn:edge>0?Drag.TrimOut:Drag.Pending;grabOffset=e.X-Block(clip).X;
   if(drag==Drag.Pending)SeekTo(TimeAt(e.X));
   Capture=true;
  }
  void SeekTo(double t){playhead=t;Invalidate();if(Seek!=null)Seek(t);}
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   switch(drag){
    case Drag.None:{
     int clip,edge;HitTest(e.Location,out clip,out edge);
     SetHover(clip);hoverEdge=edge;
     Cursor=edge!=0?Cursors.SizeWE:clip>=0?Cursors.Hand:Cursors.Default;
     Invalidate();break;
    }
    case Drag.Seek:SeekTo(TimeAt(e.X));break;
    case Drag.Pending:if(Math.Abs(e.X-pressX)>5&&Clips.Count>1){drag=Drag.Move;Cursor=Cursors.SizeAll;}else SeekTo(TimeAt(e.X));break;
    case Drag.Move:{
     dropAt=Clips.Count;
     for(int i=0;i<Clips.Count;i++){RectangleF b=Block(i);if(e.X<b.Left+b.Width/2){dropAt=i;break;}}
     Invalidate();break;
    }
    case Drag.TrimIn:case Drag.TrimOut:{
     SourceMedia m=Clips[dragClip].Media;double delta=(e.X-pressX)/pps;
     if(drag==Drag.TrimIn){m.In=Timecode.Snap(Math.Max(0,Math.Min(grabOut-MinimumClip,grabIn+delta)));if(Scrub!=null)Scrub(dragClip,m.In);}
     else{double end=Timecode.Snap(Math.Max(m.In+MinimumClip,Math.Min(m.Seconds,grabOut+delta)));m.Out=end>=m.Seconds-0.0005?-1:end;if(Scrub!=null)Scrub(dragClip,Math.Max(m.In,m.End-1001/30000.0));}
     Invalidate();break;
    }
   }
  }
  protected override void OnMouseUp(MouseEventArgs e){
   base.OnMouseUp(e);Capture=false;
   Drag was=drag;drag=Drag.None;Cursor=Cursors.Default;
   if(was==Drag.Move&&dropAt>=0){
    int to=dropAt>dragClip?dropAt-1:dropAt;
    if(to!=dragClip){TimelineClip c=Clips[dragClip];Clips.RemoveAt(dragClip);Clips.Insert(to,c);selected=to;Commit(true);if(SelectionChanged!=null)SelectionChanged();}
   }
   if(was==Drag.TrimIn||was==Drag.TrimOut){
    // Park the playhead on the edit point so the journalist sees the frame that will air.
    playhead=was==Drag.TrimIn?StartOf(dragClip):Math.Max(StartOf(dragClip),StartOf(dragClip+1)-1001/30000.0);
    Commit(true);if(Seek!=null)Seek(playhead);
   }
   dropAt=-1;Invalidate();
   if(was!=Drag.None&&Released!=null)Released();
  }
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(drag==Drag.None){SetHover(-1);hoverEdge=0;}}
  protected override void OnMouseWheel(MouseEventArgs e){
   base.OnMouseWheel(e);
   if((ModifierKeys&Keys.Control)!=0){
    double anchor=TimeAt(e.X);fit=false;
    pps=Math.Max((Width-Side*2)/Math.Max(1,Total),Math.Min(400,pps*(e.Delta>0?1.25:0.8)));
    scroll=anchor*pps-(e.X-Side);
    if(pps*Total<=Width-Side*2+1)fit=true;
   }else{fit=pps*Total<=Width-Side*2+1;scroll-=e.Delta;}
   Relayout();
  }
  protected override bool IsInputKey(Keys key){return key==Keys.Left||key==Keys.Right||key==Keys.Space||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);double frame=1001/30000.0;
   switch(e.KeyCode){
    case Keys.Space:if(PlayToggle!=null)PlayToggle();e.Handled=true;break;
    case Keys.Left:SeekTo(Math.Max(0,playhead-(e.Shift?1:frame)));e.Handled=true;break;
    case Keys.Right:SeekTo(Math.Min(Total-frame,playhead+(e.Shift?1:frame)));e.Handled=true;break;
    case Keys.Home:SeekTo(0);break;
    case Keys.End:SeekTo(Math.Max(0,Total-frame));break;
    case Keys.I:MarkIn();break;
    case Keys.O:MarkOut();break;
    case Keys.Delete:case Keys.Back:if(selected>=0&&RemoveRequested!=null)RemoveRequested(selected);break;
   }
  }
  // I/O as in any editor: cut the clip under the playhead at the current frame.
  public void MarkIn(){
   int i=ClipAt(playhead);if(i<0)return;SourceMedia m=Clips[i].Media;
   double at=Timecode.Snap(m.In+playhead-StartOf(i));
   if(m.End-at<MinimumClip)return;m.In=at;Selected=i;playhead=StartOf(i);Commit(true);if(Seek!=null)Seek(playhead);
  }
  public void MarkOut(){
   int i=ClipAt(playhead);if(i<0)return;SourceMedia m=Clips[i].Media;
   double at=Timecode.Snap(m.In+playhead-StartOf(i)+1001/30000.0);
   if(at-m.In<MinimumClip)return;m.Out=at>=m.Seconds-0.0005?-1:at;Selected=i;Commit(true);
  }
  protected override void OnDragEnter(DragEventArgs e){base.OnDragEnter(e);e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;}
  protected override void OnDragDrop(DragEventArgs e){base.OnDragDrop(e);string[] files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null&&FilesDropped!=null)FilesDropped(files);}

  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Theme.Well);g.SmoothingMode=SmoothingMode.AntiAlias;
   DrawRuler(g);
   if(Clips.Count==0){
    RectangleF r=new RectangleF(Side,Ruler+Gap,Width-Side*2,VideoLane+Gap+AudioLane);
    using(GraphicsPath path=Ink.Round(r,8))using(Pen pen=new Pen(Theme.Border,1.2f){DashStyle=DashStyle.Dash})g.DrawPath(pen,path);
    TextRenderer.DrawText(g,"Arraste vídeos para cá ou use Adicionar vídeos. Ordem da esquerda para a direita.",Font,Rectangle.Round(r),Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
    return;
   }
   for(int i=0;i<Clips.Count;i++){
    if(drag==Drag.Move&&i==dragClip)continue;
    DrawClip(g,i,Block(i),Lane(i),1f);
   }
   if(drag==Drag.Move){
    RectangleF b=Block(dragClip);Point m=PointToClient(MousePosition);
    float dx=(float)(m.X-grabOffset-b.X);b.Offset(dx,-4);RectangleF l=Lane(dragClip);l.Offset(dx,-4);
    if(dropAt>=0){float x=dropAt<Clips.Count?Block(dropAt).Left-2:Block(Clips.Count-1).Right+2;using(Pen p=new Pen(Theme.Accent,3))g.DrawLine(p,x,Ruler+2,x,Ruler+Gap*2+VideoLane+AudioLane);}
    DrawClip(g,dragClip,b,l,.82f);
   }
   float px=X(playhead);
   using(Pen p=new Pen(Theme.Text,1.5f))g.DrawLine(p,px,Ruler-6,px,Height-Foot);
   g.FillPolygon(Brushes.White,new PointF[]{new PointF(px-5,Ruler-10),new PointF(px+5,Ruler-10),new PointF(px,Ruler-3)});
  }
  void DrawRuler(Graphics g){
   double span=Math.Max(1,Total);
   double[] steps={1,2,5,10,15,30,60,120,300,600};double step=steps[steps.Length-1];
   foreach(double s in steps)if(s*pps>=84){step=s;break;}
   using(Pen minor=new Pen(Theme.Border),major=new Pen(Theme.BorderHover)){
    for(double t=0;t<=span+step;t+=step/5){
     float x=X(t);if(x<0||x>Width)continue;
     bool big=Math.Abs(t/step-Math.Round(t/step))<1e-6;
     g.DrawLine(big?major:minor,x,big?Ruler-12:Ruler-6,x,Ruler-1);
     if(big)TextRenderer.DrawText(g,Timecode.Short(t),times,new Point((int)x+3,1),Theme.Muted,Theme.Well);
    }
   }
   string sum=Clips.Count+(Clips.Count==1?" vídeo • ":" vídeos • ")+Timecode.Format(Total);
   Size size=TextRenderer.MeasureText(g,sum,total,Size.Empty,TextFormatFlags.NoPadding);
   TextRenderer.DrawText(g,sum,total,new Point(Width-Side-size.Width,Height-Foot+2),Theme.Text,Theme.Well,TextFormatFlags.NoPadding);
  }
  void DrawClip(Graphics g,int i,RectangleF b,RectangleF lane,float opacity){
   TimelineClip clip=Clips[i];SourceMedia m=clip.Media;bool sel=i==selected;double h=clip.Hover.Value;
   using(GraphicsPath path=Ink.Round(b,6)){
    using(Brush fill=new SolidBrush(Ink.Mix(Theme.Raised,Theme.RaisedHover,h)))g.FillPath(fill,path);
    Region old=g.Clip;g.SetClip(path,CombineMode.Intersect);
    // Filmstrip: each tile shows the source frame nearest its position.
    if(m.Black)g.FillRectangle(Brushes.Black,b);
    if(clip.Thumbs.Count>0){
     float tile=VideoLane*16f/9;
     for(float x=b.Left;x<b.Right;x+=tile){
      double source=m.In+(x+tile/2-b.Left)/pps;
      int k=(int)Math.Floor(source/m.Seconds*clip.Thumbs.Count);k=Math.Max(0,Math.Min(clip.Thumbs.Count-1,k));
      if(clip.Thumbs[k]!=null)g.DrawImage(clip.Thumbs[k],x,b.Top,tile,VideoLane);
     }
     using(Brush scrim=new SolidBrush(Color.FromArgb((int)(120-50*h),0,0,0)))g.FillRectangle(scrim,b);
    }
    using(Brush top=new SolidBrush(Color.FromArgb(150,8,11,16)))g.FillRectangle(top,b.Left,b.Top,b.Width,20);
    TextRenderer.DrawText(g,(i+1)+"  "+clip.Name,Font,new Rectangle((int)b.Left+6,(int)b.Top+2,(int)b.Width-10,18),Theme.Text,TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
    float bx=b.Left+6;
    foreach(string badge in Badges(m)){
     Size s=TextRenderer.MeasureText(badge,Font);RectangleF pill=new RectangleF(bx,b.Bottom-20,s.Width+8,16);
     if(pill.Right>b.Right-4)break;
     bool warn=badge.Contains("VFR")||badge=="HDR"||badge=="Sem áudio";
     Ink.Fill(g,pill,4,warn?Ink.Alpha(Theme.Warning,215):Color.FromArgb(200,20,26,34));
     TextRenderer.DrawText(g,badge,Font,Rectangle.Round(pill),warn?Color.FromArgb(30,22,6):Theme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
     bx=pill.Right+4;
    }
    g.Clip=old;
    Color edge=sel?Theme.Accent:Ink.Mix(Theme.Border,Theme.BorderHover,h);
    using(Pen pen=new Pen(Ink.Alpha(edge,(int)(255*opacity)),sel?2f:1f))g.DrawPath(pen,path);
   }
   // Trim handles appear on hover; the active edge is solid.
   double show=Math.Max(h,(drag==Drag.TrimIn||drag==Drag.TrimOut)&&dragClip==i?1:0);
   if(show>0.01){
    for(int side=-1;side<=1;side+=2){
     bool active=(side<0&&(drag==Drag.TrimIn||hover==i&&hoverEdge<0)||side>0&&(drag==Drag.TrimOut||hover==i&&hoverEdge>0))&&(drag==Drag.None||dragClip==i);
     float x=side<0?b.Left+2:b.Right-6;
     Ink.Fill(g,new RectangleF(x,b.Top+VideoLane/2f-12,4,24),2,Ink.Alpha(active?Theme.Accent:Theme.Text,(int)(230*show)));
    }
   }
   DrawWave(g,clip,lane,h);
  }
  void DrawWave(Graphics g,TimelineClip clip,RectangleF lane,double h){
   SourceMedia m=clip.Media;
   using(GraphicsPath path=Ink.Round(lane,5)){
    using(Brush b=new SolidBrush(Ink.Mix(Color.FromArgb(22,30,40),Color.FromArgb(27,37,49),h)))g.FillPath(b,path);
    if(m.Channels==0){TextRenderer.DrawText(g,"sem áudio • silêncio",Font,Rectangle.Round(lane),Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
    if(clip.Wave==null||clip.Wave.Length==0)return;
    float mid=lane.Top+lane.Height/2,amp=lane.Height/2-3;
    using(Pen pen=new Pen(Ink.Mix(Color.FromArgb(70,128,170),Theme.Accent,h)))
     for(int x=(int)lane.Left+1;x<lane.Right-1;x++){
      double t0=m.In+(x-lane.Left)/pps,t1=t0+1/pps;
      int a=(int)(t0*100),z=Math.Max(a+1,(int)(t1*100));float peak=0;
      for(int k=Math.Max(0,a);k<z&&k<clip.Wave.Length;k++)peak=Math.Max(peak,clip.Wave[k]);
      float y=(float)Math.Sqrt(peak)*amp;
      if(y>0.5f)g.DrawLine(pen,x,mid-y,x,mid+y);
     }
   }
  }
  static List<string> Badges(SourceMedia m){
   List<string> list=new List<string>{m.Black?"Vazio":m.RateLabel};if(m.Black)return list;
   if(m.Portrait)list.Add("Retrato");
   if(m.Hdr)list.Add("HDR");
   if(m.Channels==0)list.Add("Sem áudio");
   if(m.Reframed)list.Add("Quadro ajustado");
   if(m.In>0||m.Out>=0)list.Add(Timecode.Short(m.Duration)+" de "+Timecode.Short(m.Seconds));
   return list;
  }
 }
}
