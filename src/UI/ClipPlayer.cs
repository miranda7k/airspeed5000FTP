using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace AirSpeed {
 // Position bar with the marked stretch. Drag anywhere to move through the clip.
 class ScrubBar:Control {
  double total,at,from,to;bool held;readonly Ease hover=new Ease(.06);
  public event Action<double> Seek;public event Action Released;
  public ScrubBar(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Cursor=Cursors.Hand;Height=30;}
  public bool Dragging {get{return held;}}
  public void Set(double total,double at,double from,double to){this.total=total;this.at=at;this.from=from;this.to=to;Invalidate();}
  float X(double t){return 8+(float)(total<=0?0:Math.Max(0,Math.Min(1,t/total))*(Width-16));}
  void Go(int x){if(total>0&&Seek!=null)Seek(Math.Max(0,Math.Min(total,(x-8)*total/Math.Max(1,Width-16))));}
  void Animate(){Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=hover.Step(dt);Invalidate();return more;});}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover.Target=1;Animate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(!held){hover.Target=0;Animate();}}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){held=true;Go(e.X);}}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(held)Go(e.X);}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(!held)return;held=false;if(!ClientRectangle.Contains(e.Location)){hover.Target=0;Animate();}if(Released!=null)Released();}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Ink.BackOf(this));g.SmoothingMode=SmoothingMode.AntiAlias;float y=Height/2f,h=(float)(5+2*hover.Value);
   Ink.Fill(g,new RectangleF(8,y-h/2,Width-16,h),h/2,Theme.Well);if(total<=0)return;
   float a=X(from),b=X(to);Ink.Fill(g,new RectangleF(a,y-h/2,Math.Max(2,b-a),h),h/2,Ink.Alpha(Theme.Accent,95));
   float x=X(Math.Min(at,to));if(x>a)Ink.Fill(g,new RectangleF(a,y-h/2,x-a,h),h/2,Theme.Accent);
   if(from>0||to<total-0.02)using(Pen p=new Pen(Theme.AccentText,2)){g.DrawLine(p,a,y-9,a,y+9);g.DrawLine(p,b,y-9,b,y+9);}
   float r=(float)(6+hover.Value);using(Brush k=new SolidBrush(Color.White))g.FillEllipse(k,X(at)-r,y-r,r*2,r*2);
  }
 }

 // Player for one material: picture, sound, position and the stretch between Entrada and Saída.
 class ClipPlayer:UserControl {
  readonly VideoScreen screen=new VideoScreen{Dock=DockStyle.Fill,Margin=new Padding(0)};readonly LevelMeter meter=new LevelMeter{Dock=DockStyle.Fill,Margin=new Padding(8,0,0,0)};
  readonly ScrubBar bar=new ScrubBar{Dock=DockStyle.Fill,Margin=new Padding(0)};
  readonly Label clock=new Label{Dock=DockStyle.Fill,AutoSize=false,Font=new Font("Consolas",17,FontStyle.Bold),TextAlign=ContentAlignment.MiddleRight,Margin=new Padding(0),UseMnemonic=false};
  readonly TimeGrid marks=new TimeGrid(3,13,"Entrada","Saída","Duração do trecho"){Dock=DockStyle.Fill,Margin=new Padding(0)};
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=15};
  readonly FlatButton play;readonly List<Control> keys=new List<Control>();
  readonly NumericUpDown left=new NumericUpDown{Minimum=1,Maximum=8,Value=1,Width=44,Margin=new Padding(2,8,8,0)},right=new NumericUpDown{Minimum=1,Maximum=8,Value=2,Width=44,Margin=new Padding(2,8,0,0)};
  const double Frame=1001/30000.0;
  string ffmpeg;List<SourceMedia> pieces=new List<SourceMedia>();double total,at,from,to;bool tone,resume,closing;PreviewPlayer player;
  double? wanted;Thread still;readonly object gate=new object();int load;
  // Converts a position into the timecode of the material; the default counts from zero.
  public Func<double,string> Clock=Timecode.Format;
  public event Action<string> Failed;
  public ClipPlayer(){
   TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=new Padding(0)};Controls.Add(t);
   t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));t.RowStyles.Add(new RowStyle(SizeType.Percent,100));foreach(int h in new int[]{30,42,50,42})t.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   TableLayoutPanel top=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,30));top.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   top.Controls.Add(screen,0,0);top.Controls.Add(meter,1,0);t.Controls.Add(top,0,0);t.Controls.Add(bar,0,1);
   TableLayoutPanel transport=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};transport.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));transport.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   FlowLayoutPanel flow=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0)};
   keys.Add(Ui.Tool(flow,Glyph.FrameBack,"Quadro anterior (←)",delegate{Go(at-Frame);}));
   play=Ui.Button(flow,"Reproduzir",Toggle,Tone.Primary,Glyph.Play);play.AutoSize=false;play.Size=new Size(44,34);play.IconOnly=true;keys.Add(play);Ui.Tips.SetToolTip(play,"Reproduzir / pausar (Espaço)");
   keys.Add(Ui.Tool(flow,Glyph.FrameForward,"Próximo quadro (→)",delegate{Go(at+Frame);}));
   keys.Add(Ui.Tool(flow,Glyph.Previous,"Ir para a entrada",delegate{Go(from);}));keys.Add(Ui.Tool(flow,Glyph.Next,"Ir para a saída",delegate{Go(to-Frame);}));
   transport.Controls.Add(flow,0,0);transport.Controls.Add(clock,1,0);t.Controls.Add(transport,0,2);t.Controls.Add(marks,0,3);
   FlowLayoutPanel cut=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};t.Controls.Add(cut,0,4);
   keys.Add(Ui.Button(cut,"Entrada",MarkIn,Tone.Info,Glyph.MarkIn));keys.Add(Ui.Button(cut,"Saída",MarkOut,Tone.Info,Glyph.MarkOut));keys.Add(Ui.Tool(cut,Glyph.Refresh,"Usar o material inteiro",Whole));
   foreach(object f in new object[]{"Canais",left,right})cut.Controls.Add(f as Control??Theme.Keep(new Label{Text=(string)f,AutoSize=true,ForeColor=Theme.Muted,BackColor=Color.Transparent,Margin=new Padding(8,11,0,0)}));
   keys.Add(left);keys.Add(right);left.ValueChanged+=delegate{Restart();};right.ValueChanged+=delegate{Restart();};
   bar.Seek+=Go;bar.Released+=delegate{if(resume){resume=false;Start(at);}};timer.Tick+=delegate{Present();};
   Disposed+=delegate{closing=true;timer.Dispose();if(player!=null)player.Dispose();};Unload("");
  }
  public bool Ready {get{return pieces.Count>0;}}
  public double From {get{return from;}}
  public double To {get{return to;}}
  public double Total {get{return total;}}
  public double Position {get{return at;}}
  public bool Playing {get{return player!=null&&player.Playing;}}
  public int Left2 {get{return (int)left.Value;}}
  public int Right2 {get{return (int)right.Value;}}
  public List<SourceMedia> Selection(){return InterplayMedia.Trim(pieces,from,to);}
  public void Unload(string message){Stop();load++;pieces=new List<SourceMedia>();total=at=from=to=0;screen.Clear(message);foreach(Control c in keys)c.Enabled=false;Show2();}
  public void Load2(string tool,List<SourceMedia> media,bool toneMap){
   Stop();load++;if(ffmpeg!=tool&&player!=null){player.Dispose();player=null;}
   ffmpeg=tool;tone=toneMap;pieces=media;total=InterplayMedia.Length(media);at=from=0;to=total;int channels=8;foreach(SourceMedia m in media)if(m.Channels>0)channels=Math.Min(channels,m.Channels);
   left.Maximum=right.Maximum=channels;left.Value=1;right.Value=Math.Min(2,channels);foreach(Control c in keys)c.Enabled=true;Show2();Picture();
  }
  RenderJob Job(){RenderJob j=new RenderJob{Profile=PublishFiles.DefaultProfile(),VideoId="PREVIA",Left=Left2,Right=Right2};foreach(SourceMedia m in pieces)j.Inputs.Add(m.Copy());return j;}
  void Show2(){clock.Text=Ready?Clock(at):"";bar.Set(total,at,from,to);marks[0]=Ready?Clock(from):"";marks[1]=Ready?Clock(to):"";marks[2]=Ready?Timecode.Format(to-from):"";}
  // A mark beyond the opposite one releases that one instead of being ignored.
  public void MarkIn(){if(!Ready||total-at<0.5)return;from=Timecode.Snap(at);if(to-from<0.5)to=total;Show2();}
  public void MarkOut(){double end=Math.Min(total,Timecode.Snap(at+Frame));if(!Ready||end<0.5)return;to=end;if(to-from<0.5)from=0;Show2();}
  public void Whole(){from=0;to=total;Show2();}
  public void Toggle(){
   if(!Ready)return;
   if(player!=null&&player.Playing){player.Pause();timer.Stop();play.Icon=Glyph.Play;return;}
   if(player!=null&&player.Paused&&!player.Ended&&Math.Abs(player.Position-at)<0.1){player.Resume();timer.Start();play.Icon=Glyph.Pause;return;}
   // Starts again from Entrada after reaching Saída.
   Start(at>=to-0.05?from:at);
  }
  public void Start(double position){
   if(!Ready)return;
   try{if(player==null)player=new PreviewPlayer(ffmpeg);player.Load(Job(),tone);}catch(Exception e){Fail(e.Message);return;}
   player.Play(position);meter.Clear();timer.Start();play.Icon=Glyph.Pause;
  }
  public void Stop(){timer.Stop();if(player!=null)player.Stop();play.Icon=Glyph.Play;meter.Clear();}
  void Restart(){if(player!=null&&player.Playing)Start(at);else if(player!=null&&player.Paused)player.Stop();}
  void Fail(string text){Stop();if(Failed!=null)Failed(text);}
  void Present(){
   PreviewFrame f=player.Take();if(f!=null){screen.Show(f.Pixels);player.Recycle(f);}
   double[] level=player.Levels();if(level!=null)meter.Push(level[0],level[1]);
   if(!player.Paused)at=Math.Min(total,player.Position);
   if(player.Error!=null){Fail(player.Error);return;}
   // Playback stops at Saída, as when checking a cut.
   if(player.Ended||at>=to&&at<to+0.25&&to<total-0.02){Stop();at=player.Ended||at>=to?to:at;Show2();return;}
   Show2();
  }
  public void Go(double position){
   if(!Ready)return;at=Math.Max(0,Math.Min(total-Frame,position));Show2();
   if(player!=null&&player.Playing&&bar.Dragging){Stop();resume=true;Picture();}
   else if(player!=null&&player.Playing)Start(at);
   else{if(player!=null&&player.Paused)player.Stop();Picture();}
  }
  // Decodes only the newest frame asked for while dragging.
  void Picture(){
   if(!Ready)return;
   lock(gate){
    wanted=at;if(still!=null)return;
    still=new Thread(delegate(){
     while(true){
      double want;lock(gate){if(closing||!wanted.HasValue){still=null;return;}want=wanted.Value;wanted=null;}
      RenderJob job=null;int owner=0;bool map=false;string tool=null;byte[] pixels=null;string error=null;
      if(!OnUi(delegate{if(Ready)job=Job();owner=load;map=tone;tool=ffmpeg;},true)||job==null)continue;
      try{using(PreviewPlayer p=new PreviewPlayer(tool,false)){p.Load(job,map);pixels=p.Still(want);}}catch(Exception e){error=e.Message;}
      OnUi(delegate{if(owner!=load)return;if(error!=null)Fail(error);else if(pixels!=null&&(player==null||!player.Playing))screen.Show(pixels);},false);
     }
    }){IsBackground=true,Name="clip-still"};still.Start();
   }
  }
  bool OnUi(Action action,bool wait){if(closing||IsDisposed||!IsHandleCreated)return false;try{if(wait)Invoke(action);else BeginInvoke(action);return true;}catch(InvalidOperationException){return false;}}
  public void Pause(){if(Playing)Toggle();}
  public bool Command(Keys key){
   if(!Ready)return false;
   switch(key){case Keys.Space:Toggle();return true;case Keys.Left:Go(at-Frame);return true;case Keys.Right:Go(at+Frame);return true;case Keys.I:MarkIn();return true;case Keys.O:MarkOut();return true;}
   return false;
  }
  protected override bool ProcessCmdKey(ref Message m,Keys key){
   if(!left.ContainsFocus&&!right.ContainsFocus&&Command(key))return true;
   return base.ProcessCmdKey(ref m,key);
  }
 }
}
