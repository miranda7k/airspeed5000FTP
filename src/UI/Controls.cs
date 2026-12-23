using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AirSpeed {
 // One shared timer drives every animation, and stops when nothing is moving.
 static class Motion {
  static readonly Timer timer=new Timer{Interval=15};
  static readonly Dictionary<object,Func<double,bool>> items=new Dictionary<object,Func<double,bool>>();
  static readonly Stopwatch clock=new Stopwatch();
  static Motion(){
   timer.Tick+=delegate{
    double dt=Math.Min(0.05,clock.Elapsed.TotalSeconds);clock.Reset();clock.Start();
    foreach(KeyValuePair<object,Func<double,bool>> item in new List<KeyValuePair<object,Func<double,bool>>>(items)){
     bool more;
     try{more=item.Value(dt);}catch(ObjectDisposedException){more=false;}
     if(!more)items.Remove(item.Key);
    }
    if(items.Count==0){timer.Stop();clock.Reset();}
   };
  }
  // step(seconds since last frame) returns true while still animating.
  public static void Run(object owner,Func<double,bool> step){
   items[owner]=step;
   if(!timer.Enabled){clock.Reset();clock.Start();timer.Start();}
  }
 }

 // Exponential ease toward a target: interruptible, no overshoot, no bounce.
 sealed class Ease {
  public double Value,Target;
  readonly double tau;
  public Ease(double seconds){tau=seconds;}
  public bool Step(double dt){
   Value+=(Target-Value)*(1-Math.Exp(-dt/tau));
   if(Math.Abs(Target-Value)<0.004){Value=Target;return false;}
   return true;
  }
 }

 static class Ink {
  public static Color Mix(Color a,Color b,double t){
   t=Math.Max(0,Math.Min(1,t));
   return Color.FromArgb((int)(a.A+(b.A-a.A)*t),(int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
  }
  public static Color Alpha(Color c,int alpha){return Color.FromArgb(Math.Max(0,Math.Min(255,alpha)),c);}
  public static GraphicsPath Round(RectangleF r,float radius){
   GraphicsPath path=new GraphicsPath();
   float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
   if(d<1){path.AddRectangle(r);return path;}
   path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
   path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
   path.CloseFigure();return path;
  }
  public static void Fill(Graphics g,RectangleF r,float radius,Color color){
   using(GraphicsPath path=Round(r,radius))using(Brush brush=new SolidBrush(color))g.FillPath(brush,path);
  }
  public static void Stroke(Graphics g,RectangleF r,float radius,Color color,float width){
   using(GraphicsPath path=Round(r,radius))using(Pen pen=new Pen(color,width))g.DrawPath(pen,path);
  }
  public static Color BackOf(Control control){
   for(Control c=control.Parent;c!=null;c=c.Parent)if(c.BackColor.A==255)return c.BackColor;
   return Theme.Background;
  }
 }

 enum Glyph {None,Play,Pause,Stop,Previous,Next,FrameBack,FrameForward,Plus,Remove,Up,Down,Send,Close,Edit,MarkIn,MarkOut,Check,Folder,Refresh,Download,Upload,Gear}

 // Line icons drawn with the same stroke as the text: crisp at any DPI, no image files.
 static class Icons {
  public static void Draw(Graphics g,Glyph glyph,RectangleF box,Color color){
   if(glyph==Glyph.None)return;
   SmoothingMode old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
   float s=Math.Min(box.Width,box.Height),x=box.X+(box.Width-s)/2,y=box.Y+(box.Height-s)/2;
   Func<float,float,PointF> P=delegate(float px,float py){return new PointF(x+px*s,y+py*s);};
   using(Pen pen=new Pen(color,Math.Max(1.5f,s/10)){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
   using(Brush brush=new SolidBrush(color)){
    switch(glyph){
     case Glyph.Play:g.FillPolygon(brush,new PointF[]{P(.28f,.16f),P(.84f,.5f),P(.28f,.84f)});break;
     case Glyph.Pause:g.FillRectangle(brush,x+.24f*s,y+.18f*s,.17f*s,.64f*s);g.FillRectangle(brush,x+.59f*s,y+.18f*s,.17f*s,.64f*s);break;
     case Glyph.Stop:g.FillRectangle(brush,x+.24f*s,y+.24f*s,.52f*s,.52f*s);break;
     case Glyph.Previous:g.FillRectangle(brush,x+.18f*s,y+.2f*s,.12f*s,.6f*s);g.FillPolygon(brush,new PointF[]{P(.82f,.2f),P(.34f,.5f),P(.82f,.8f)});break;
     case Glyph.Next:g.FillRectangle(brush,x+.7f*s,y+.2f*s,.12f*s,.6f*s);g.FillPolygon(brush,new PointF[]{P(.18f,.2f),P(.66f,.5f),P(.18f,.8f)});break;
     case Glyph.FrameBack:g.DrawLines(pen,new PointF[]{P(.62f,.22f),P(.34f,.5f),P(.62f,.78f)});break;
     case Glyph.FrameForward:g.DrawLines(pen,new PointF[]{P(.38f,.22f),P(.66f,.5f),P(.38f,.78f)});break;
     case Glyph.Plus:g.DrawLine(pen,P(.5f,.2f),P(.5f,.8f));g.DrawLine(pen,P(.2f,.5f),P(.8f,.5f));break;
     case Glyph.Close:g.DrawLine(pen,P(.26f,.26f),P(.74f,.74f));g.DrawLine(pen,P(.74f,.26f),P(.26f,.74f));break;
     case Glyph.Remove:g.DrawLine(pen,P(.2f,.3f),P(.8f,.3f));g.DrawLines(pen,new PointF[]{P(.3f,.3f),P(.34f,.82f),P(.66f,.82f),P(.7f,.3f)});g.DrawLine(pen,P(.42f,.18f),P(.58f,.18f));break;
     case Glyph.Up:g.DrawLines(pen,new PointF[]{P(.24f,.6f),P(.5f,.34f),P(.76f,.6f)});break;
     case Glyph.Down:g.DrawLines(pen,new PointF[]{P(.24f,.4f),P(.5f,.66f),P(.76f,.4f)});break;
     case Glyph.Send:g.DrawLines(pen,new PointF[]{P(.16f,.5f),P(.84f,.2f),P(.6f,.84f),P(.46f,.56f),P(.16f,.5f)});g.DrawLine(pen,P(.46f,.56f),P(.84f,.2f));break;
     case Glyph.Edit:g.DrawLines(pen,new PointF[]{P(.22f,.78f),P(.24f,.62f),P(.66f,.2f),P(.8f,.34f),P(.38f,.76f),P(.22f,.78f)});break;
     case Glyph.MarkIn:g.DrawLines(pen,new PointF[]{P(.7f,.18f),P(.36f,.18f),P(.36f,.82f),P(.7f,.82f)});break;
     case Glyph.MarkOut:g.DrawLines(pen,new PointF[]{P(.3f,.18f),P(.64f,.18f),P(.64f,.82f),P(.3f,.82f)});break;
     case Glyph.Check:g.DrawLines(pen,new PointF[]{P(.2f,.52f),P(.42f,.74f),P(.8f,.3f)});break;
     case Glyph.Folder:g.DrawLines(pen,new PointF[]{P(.16f,.76f),P(.16f,.26f),P(.4f,.26f),P(.48f,.36f),P(.84f,.36f),P(.84f,.76f),P(.16f,.76f)});break;
     case Glyph.Refresh:g.DrawArc(pen,x+.22f*s,y+.22f*s,.56f*s,.56f*s,-60,290);g.DrawLines(pen,new PointF[]{P(.62f,.14f),P(.76f,.26f),P(.6f,.34f)});break;
     case Glyph.Download:g.DrawLine(pen,P(.5f,.16f),P(.5f,.62f));g.DrawLines(pen,new PointF[]{P(.3f,.44f),P(.5f,.64f),P(.7f,.44f)});g.DrawLine(pen,P(.22f,.82f),P(.78f,.82f));break;
     case Glyph.Upload:g.DrawLine(pen,P(.5f,.66f),P(.5f,.2f));g.DrawLines(pen,new PointF[]{P(.3f,.38f),P(.5f,.18f),P(.7f,.38f)});g.DrawLine(pen,P(.22f,.82f),P(.78f,.82f));break;
     case Glyph.Gear:g.DrawEllipse(pen,x+.34f*s,y+.34f*s,.32f*s,.32f*s);for(int i=0;i<6;i++){double a=i*Math.PI/3;g.DrawLine(pen,P(.5f+(float)Math.Cos(a)*.26f,.5f+(float)Math.Sin(a)*.26f),P(.5f+(float)Math.Cos(a)*.36f,.5f+(float)Math.Sin(a)*.36f));}break;
    }
   }
   g.SmoothingMode=old;
  }
 }

 // Colour says what a control does: blue looks up or fetches, green starts or adds, amber pauses, red stops or removes.
 enum Tone {Secondary,Primary,Ghost,Danger,Success,Warning,Info}
 static class ButtonInk {
  static Color Hue(Tone tone){return tone==Tone.Danger?Theme.Danger:tone==Tone.Success?Theme.Go:tone==Tone.Warning?Theme.Warning:Theme.Accent;}
  static Color Soft(Tone tone){return tone==Tone.Danger?Theme.DangerText:tone==Tone.Success?Theme.GoText:tone==Tone.Warning?Theme.WarningText:Theme.AccentText;}
  public static void Of(Tone tone,bool solid,Color back,double h,out Color fill,out Color border,out Color ink){
   if(tone==Tone.Ghost){fill=Ink.Mix(back,Theme.Raised,h);border=fill;ink=Ink.Mix(Theme.Muted,Theme.Text,h);return;}
   if(tone==Tone.Secondary){fill=Ink.Mix(Theme.Raised,Theme.RaisedHover,h);border=Ink.Mix(Theme.Border,Theme.BorderHover,h);ink=Theme.Text;return;}
   Color hue=Hue(tone),strong=tone==Tone.Warning?hue:Ink.Mix(hue,Color.Black,.12),dark=Color.FromArgb(28,22,8);
   if(solid||tone==Tone.Primary){fill=Ink.Mix(strong,Ink.Mix(hue,Color.White,.14),h);border=fill;ink=tone==Tone.Warning?dark:Color.White;return;}
   fill=Ink.Mix(Ink.Mix(Theme.Raised,hue,.13),strong,h*.92);border=Ink.Mix(Ink.Mix(Theme.Border,hue,.45),hue,h);
   ink=Ink.Mix(Soft(tone),tone==Tone.Warning?dark:Color.White,h);
  }
 }

 // The one button used across the app. Hover, press, focus and the icon move with the same timing everywhere.
 class FlatButton:Button {
  Tone tone;Glyph icon;bool solid;
  readonly Ease hover=new Ease(.06),press=new Ease(.035),focus=new Ease(.08),wave=new Ease(.11);
  bool keyboard;PointF origin;
  public FlatButton(){
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;Height=32;Margin=new Padding(3,4,5,4);
  }
  public Tone Tone {get{return tone;}set{tone=value;Invalidate();}}
  // Filled with its colour even at rest: for the one main action of a screen.
  public bool Solid {get{return solid;}set{solid=value;Invalidate();}}
  public Glyph Icon {get{return icon;}set{icon=value;Invalidate();}}
  // Icon-only buttons keep their text as the tooltip/accessible name.
  public bool IconOnly;
  void Animate(Ease ease,double target){ease.Target=target;Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=hover.Step(dt)|press.Step(dt)|focus.Step(dt)|wave.Step(dt);Invalidate();return more;});}
  void Ripple(PointF from){origin=from;wave.Value=0.02;Animate(wave,1);}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Animate(hover,1);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Animate(hover,0);Animate(press,0);}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);keyboard=false;if(e.Button==MouseButtons.Left){Ripple(e.Location);Animate(press,1);}}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Animate(press,0);}
  protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Tab||e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)keyboard=true;if(e.KeyCode==Keys.Space&&press.Target<1){Ripple(new PointF(Width/2f,Height/2f));Animate(press,1);}}
  protected override void OnKeyUp(KeyEventArgs e){base.OnKeyUp(e);Animate(press,0);}
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);if(keyboard||MouseButtons==MouseButtons.None)Animate(focus,1);}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);keyboard=false;Animate(focus,0);}
  protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);if(!Enabled){hover.Value=hover.Target=0;press.Value=press.Target=0;wave.Value=wave.Target=1;}Invalidate();}
  public override Size GetPreferredSize(Size proposed){
   if(IconOnly)return new Size(Height,Height);
   Size text=TextRenderer.MeasureText(Text,Font);
   return new Size(text.Width+28+(icon!=Glyph.None?22:0),Math.Max(32,text.Height+14));
  }
  // Each icon moves the way its action goes: down for download, up for upload, a turn for refresh.
  void DrawIcon(Graphics g,RectangleF box,Color ink,double h,double p){
   float turn=0,dx=0,dy=0,k=(float)h;
   switch(icon){
    case Glyph.Refresh:turn=70*k;break;case Glyph.Gear:turn=60*k;break;case Glyph.Plus:turn=90*k;break;case Glyph.Close:turn=90*k;break;
    case Glyph.Download:case Glyph.Down:dy=1.6f*k;break;case Glyph.Upload:case Glyph.Up:case Glyph.Remove:dy=-1.6f*k;break;
    case Glyph.Play:case Glyph.Next:case Glyph.FrameForward:case Glyph.MarkOut:dx=1.8f*k;break;case Glyph.Previous:case Glyph.FrameBack:case Glyph.MarkIn:dx=-1.8f*k;break;
    case Glyph.Send:dx=1.8f*k;dy=-1.4f*k;break;case Glyph.Edit:turn=-10*k;break;
   }
   GraphicsState state=g.Save();
   g.TranslateTransform(box.X+box.Width/2+dx,box.Y+box.Height/2+dy);g.RotateTransform(turn);
   float scale=(float)(1-.08*p);g.ScaleTransform(scale,scale);
   Icons.Draw(g,icon,new RectangleF(-box.Width/2,-box.Height/2,box.Width,box.Height),ink);g.Restore(state);
  }
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;Color back=Ink.BackOf(this);g.Clear(back);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   double h=hover.Value,p=press.Value;Color fill,border,ink;
   ButtonInk.Of(tone,solid,back,h,out fill,out border,out ink);
   fill=Ink.Mix(fill,Color.Black,.14*p);
   if(!Enabled){fill=Ink.Mix(Theme.Raised,back,.55);border=Ink.Mix(Theme.Border,back,.55);ink=Ink.Mix(Theme.Muted,back,.35);}
   float inset=1.5f+(float)p*.7f;RectangleF r=new RectangleF(inset,inset,Width-inset*2,Height-inset*2);
   Ink.Fill(g,r,6,fill);
   if(wave.Value>0&&wave.Value<1){
    using(GraphicsPath clip=Ink.Round(r,6))g.SetClip(clip);
    float reach=(float)(Math.Sqrt(Width*Width+Height*Height)*wave.Value);
    using(Brush b=new SolidBrush(Ink.Alpha(Color.White,(int)(46*(1-wave.Value)))))g.FillEllipse(b,origin.X-reach,origin.Y-reach,reach*2,reach*2);
    g.ResetClip();
   }
   if(border!=fill)Ink.Stroke(g,r,6,border,1);
   if(focus.Value>0.01)Ink.Stroke(g,new RectangleF(.5f,.5f,Width-1,Height-1),7,Ink.Alpha(Theme.Accent,(int)(170*focus.Value)),1.6f);
   if(IconOnly){DrawIcon(g,new RectangleF((Width-16)/2f,(Height-16)/2f,16,16),ink,h,p);return;}
   Size text=TextRenderer.MeasureText(Text,Font);
   int total=text.Width+(icon!=Glyph.None?22:0),left=(Width-total)/2;
   if(icon!=Glyph.None){DrawIcon(g,new RectangleF(left,(Height-16)/2f,16,16),ink,h,p);left+=22;}
   // No background colour here: GDI would paint a box behind the letters.
   TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,text.Width+2,Height),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
  }
  // Same look for buttons that live inside a list row and are not real controls.
  public static void DrawCell(Graphics g,Rectangle bounds,string text,Font font,Tone tone,double hover,Color back){
   Color fill,border,ink;ButtonInk.Of(tone,false,back,hover,out fill,out border,out ink);
   SmoothingMode old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
   RectangleF r=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
   Ink.Fill(g,r,4,fill);Ink.Stroke(g,r,4,border,1);g.SmoothingMode=old;
   TextRenderer.DrawText(g,text,font,bounds,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
 }

 // Tick box drawn like the rest of the app: the state is readable on the dark background.
 class FlatCheck:CheckBox {
  readonly Ease on=new Ease(.05),hover=new Ease(.06);
  public FlatCheck(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Cursor=Cursors.Hand;}
  void Animate(){Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=on.Step(dt)|hover.Step(dt);Invalidate();return more;});}
  protected override void OnCheckedChanged(EventArgs e){on.Target=Checked?1:0;Animate();base.OnCheckedChanged(e);}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover.Target=1;Animate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover.Target=0;Animate();}
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  public override Size GetPreferredSize(Size proposed){Size t=TextRenderer.MeasureText(Text,Font);return new Size(t.Width+24+Padding.Horizontal,Math.Max(20,t.Height+4)+Padding.Vertical);}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Ink.BackOf(this));Rectangle area=new Rectangle(Padding.Left,Padding.Top,Width-Padding.Horizontal,Height-Padding.Vertical);
   RectangleF box=new RectangleF(area.X+.5f,area.Y+(area.Height-15)/2+.5f,15,15);g.SmoothingMode=SmoothingMode.AntiAlias;
   Color line=Focused?Theme.Accent:Ink.Mix(Theme.BorderHover,Theme.Muted,hover.Value);
   Ink.Fill(g,box,3,Ink.Mix(Theme.Well,Theme.Go,on.Value));Ink.Stroke(g,box,3,on.Value>.5&&!Focused?Theme.Go:line,1);
   if(on.Value>.02)Icons.Draw(g,Glyph.Check,RectangleF.Inflate(box,-2,-2),Ink.Alpha(Color.White,(int)(255*on.Value)));
   TextRenderer.DrawText(g,Text,Font,new Rectangle(area.X+20,area.Y,Math.Max(0,area.Width-20),area.Height),Enabled?Theme.Text:Theme.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
 }
 // Closed part of a drop-down list painted dark; the list itself follows Theme.
 class FlatCombo:ComboBox {
  bool hot;
  public FlatCombo(){DropDownStyle=ComboBoxStyle.DropDownList;FlatStyle=FlatStyle.Flat;DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=18;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
  protected override void OnDrawItem(DrawItemEventArgs e){
   bool selected=(e.State&DrawItemState.Selected)!=0;using(Brush b=new SolidBrush(selected?Color.FromArgb(37,67,94):Theme.Raised))e.Graphics.FillRectangle(b,e.Bounds);
   if(e.Index>=0)TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,Rectangle.Inflate(e.Bounds,-4,0),Theme.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
  protected override void WndProc(ref Message m){
   base.WndProc(ref m);if(m.Msg!=0xF||IsDisposed)return;
   using(Graphics screen=Graphics.FromHwnd(Handle))using(BufferedGraphics buffer=BufferedGraphicsManager.Current.Allocate(screen,ClientRectangle)){
    Graphics g=buffer.Graphics;g.Clear(Ink.BackOf(this));g.SmoothingMode=SmoothingMode.AntiAlias;RectangleF r=new RectangleF(.5f,.5f,Width-1,Height-1);
    Ink.Fill(g,r,4,Enabled&&hot?Theme.RaisedHover:Theme.Raised);Ink.Stroke(g,r,4,Focused?Theme.Accent:hot?Theme.BorderHover:Theme.Border,1);
    TextRenderer.DrawText(g,SelectedItem==null?"":GetItemText(SelectedItem),Font,new Rectangle(7,0,Width-32,Height),Enabled&&SelectedItem!=null?Theme.Text:Theme.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    Icons.Draw(g,Glyph.Down,new RectangleF(Width-23,(Height-16)/2f,16,16),Enabled?Theme.Muted:Theme.Border);buffer.Render(screen);
   }
  }
 }

 // ListView without flicker while rows update.
 class SmoothList:ListView {
  public SmoothList(){DoubleBuffered=true;}
  // Windows draws column lines down the empty part of the list; only the rows matter here.
  protected override void WndProc(ref Message m){
   base.WndProc(ref m);if(m.Msg!=0x0F||View!=View.Details||IsDisposed||!IsHandleCreated||Path.DirectorySeparatorChar!='\\')return;
   try{int top=0;if(Items.Count>0)top=GetItemRect(Items.Count-1).Bottom;else{Header h=new Header();if(GetClientRect(SendMessage(Handle,0x101F,IntPtr.Zero,IntPtr.Zero),ref h))top=h.Bottom;}
    if(top<ClientSize.Height)using(Graphics g=Graphics.FromHwnd(Handle))using(Brush b=new SolidBrush(BackColor))g.FillRectangle(b,0,top,ClientSize.Width,ClientSize.Height-top);
   }catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}
  }
  [StructLayout(LayoutKind.Sequential)]struct Header {public int Left,Top,Right,Bottom;}
  [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr window,ref Header area);
  [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr window,int message,IntPtr a,IntPtr b);
 }
 // One value along a line. Drag, arrows and wheel change it; a double click goes back to Default.
 class Slider:Control {
  double value,minimum,maximum,normal;bool held;readonly Ease hover=new Ease(.06);
  public event Action Changed,Released;
  public double Step=1;
  public Slider(double minimum,double maximum,double normal){
   this.minimum=minimum;this.maximum=maximum;this.normal=normal;value=normal;Height=26;TabStop=true;Cursor=Cursors.Hand;
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
  }
  public double Value {get{return value;}set{Set(value,false);}}
  void Set(double v,bool user){v=Math.Max(minimum,Math.Min(maximum,v));if(v==value)return;value=v;Invalidate();if(user&&Changed!=null)Changed();}
  void User(double v){Set(v,true);if(Released!=null)Released();}
  float X(double v){return 8+(float)((v-minimum)/(maximum-minimum)*(Width-16));}
  void At(int x){
   double v=minimum+(x-8)*(maximum-minimum)/Math.Max(1,Width-16);
   // The usual value is easy to land on.
   if(Math.Abs(X(normal)-x)<5)v=normal;
   Set(Math.Round(v/Step)*Step,true);
  }
  void Animate(){Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=hover.Step(dt);Invalidate();return more;});}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover.Target=1;Animate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(!held){hover.Target=0;Animate();}}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;Focus();held=true;if(e.Clicks>1){User(normal);return;}At(e.X);}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(held&&e.Button==MouseButtons.Left)At(e.X);}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(!held)return;held=false;if(!ClientRectangle.Contains(e.Location)){hover.Target=0;Animate();}if(Released!=null)Released();}
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);User(value+Math.Sign(e.Delta)*Step*2);}
  protected override bool IsInputKey(Keys key){return key==Keys.Left||key==Keys.Right||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Left)User(value-Step);else if(e.KeyCode==Keys.Right)User(value+Step);else if(e.KeyCode==Keys.Home)User(normal);}
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;Color back=Ink.BackOf(this);g.Clear(back);g.SmoothingMode=SmoothingMode.AntiAlias;
   float y=Height/2f,x=X(value),zero=X(normal);Color ink=Enabled?Theme.Accent:Theme.Border;
   Ink.Fill(g,new RectangleF(8,y-2,Width-16,4),2,Theme.Well);
   if(Math.Abs(x-zero)>1)Ink.Fill(g,new RectangleF(Math.Min(x,zero),y-2,Math.Abs(x-zero),4),2,ink);
   using(Brush mark=new SolidBrush(Theme.BorderHover))g.FillRectangle(mark,zero-.5f,y-6,1,12);
   float r=(float)(5.5+1.5*hover.Value);
   using(Brush knob=new SolidBrush(Enabled?Ink.Mix(Theme.Text,Color.White,hover.Value):Theme.BorderHover))g.FillEllipse(knob,x-r,y-r,r*2,r*2);
   if(Focused)using(Pen ring=new Pen(Theme.Accent,1.5f))g.DrawEllipse(ring,x-r-2,y-r-2,r*2+4,r*2+4);
  }
 }
 // Timecodes readable from a distance: a small caption over a large value, in a grid.
 class TimeGrid:Control {
  readonly string[] captions;readonly string[] values;readonly int columns;
  readonly Font small=new Font("Segoe UI",8),large;
  public TimeGrid(int columns,float size,params string[] captions){
   this.captions=captions;this.columns=columns;values=new string[captions.Length];for(int i=0;i<values.Length;i++)values[i]="";large=new Font("Consolas",size,FontStyle.Bold);
   int rows=(captions.Length+columns-1)/columns;Height=rows*((int)(size*1.75)+24)+4;
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
  }
  public string this[int i]{get{return values[i];}set{if(values[i]==value)return;values[i]=value;Invalidate();}}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;Color back=Ink.BackOf(this);g.Clear(back);int rows=(captions.Length+columns-1)/columns,w=Width/columns,h=(Height-4)/rows;
   for(int i=0;i<captions.Length;i++){
    Rectangle r=new Rectangle(i%columns*w,i/columns*h,w,h);
    TextRenderer.DrawText(g,captions[i],small,new Rectangle(r.X,r.Y+2,r.Width,16),Theme.Muted,back,TextFormatFlags.Left|TextFormatFlags.NoPadding);
    TextRenderer.DrawText(g,values[i]==""?"--:--:--;--":values[i],large,new Rectangle(r.X,r.Y+16,r.Width,h-16),values[i]==""?Theme.BorderHover:Theme.Text,back,TextFormatFlags.Left|TextFormatFlags.Top|TextFormatFlags.NoPadding);
   }
  }
  protected override void Dispose(bool disposing){if(disposing){small.Dispose();large.Dispose();}base.Dispose(disposing);}
 }

 // Rounded surface that groups related fields, with an optional small heading.
 class Card:Panel {
  public string Title;
  public Card(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Padding=new Padding(14,14,14,12);}
  public int HeaderHeight {get{return String.IsNullOrEmpty(Title)?0:24;}}
  protected override void OnPaint(PaintEventArgs e){
   e.Graphics.Clear(Ink.BackOf(this));e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
   RectangleF r=new RectangleF(.5f,.5f,Width-1,Height-1);
   Ink.Fill(e.Graphics,r,8,Theme.Surface);Ink.Stroke(e.Graphics,r,8,Theme.Hairline,1);
   if(!String.IsNullOrEmpty(Title))using(Font f=new Font(Font.FontFamily,7.5f,FontStyle.Bold))
    TextRenderer.DrawText(e.Graphics,Title.ToUpperInvariant(),f,new Point(Padding.Left-1,11),Theme.Muted,Theme.Surface);
  }
  public override Rectangle DisplayRectangle {get{Rectangle r=base.DisplayRectangle;r.Y+=HeaderHeight;r.Height-=HeaderHeight;return r;}}
 }

 // Stereo peak meter in dBFS with a falling peak-hold line, like a broadcast PPM.
 class LevelMeter:Control {
  readonly double[] level=new double[2],hold=new double[2];readonly double[] held=new double[2];
  public LevelMeter(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Width=30;}
  static double Scale(double peak){if(peak<=0.000001)return 0;double db=20*Math.Log10(peak);return Math.Max(0,Math.Min(1,(db+54)/54));}
  public void Push(double left,double right){
   double[] input={Scale(left),Scale(right)};
   for(int i=0;i<2;i++){
    if(input[i]>=level[i])level[i]=input[i];
    if(input[i]>=hold[i]){hold[i]=input[i];held[i]=0.8;}
   }
   Motion.Run(this,Fall);
  }
  public void Clear(){for(int i=0;i<2;i++){level[i]=0;hold[i]=0;}Invalidate();}
  bool Fall(double dt){
   if(IsDisposed)return false;bool more=false;
   for(int i=0;i<2;i++){
    level[i]=Math.Max(0,level[i]-dt*0.55);      // about 30 dB per second
    held[i]-=dt;if(held[i]<0)hold[i]=Math.Max(level[i],hold[i]-dt*0.25);
    if(level[i]>0||hold[i]>0)more=true;
   }
   Invalidate();return more;
  }
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Ink.BackOf(this));
   int bar=(Width-6)/2,top=2,height=Height-4;
   for(int i=0;i<2;i++){
    Rectangle r=new Rectangle(2+i*(bar+2),top,bar,height);
    using(Brush b=new SolidBrush(Theme.Well))g.FillRectangle(b,r);
    int lit=(int)(height*level[i]);
    // Zones at -18 and -6 dBFS.
    int green=(int)(height*(36.0/54)),amber=(int)(height*(48.0/54));
    DrawZone(g,r,0,Math.Min(lit,green),Theme.Success);
    DrawZone(g,r,green,Math.Min(lit,amber),Theme.Warning);
    DrawZone(g,r,amber,lit,Theme.Danger);
    if(hold[i]>0){int y=r.Bottom-(int)(height*hold[i]);using(Pen p=new Pen(Theme.Text))g.DrawLine(p,r.Left,y,r.Right-1,y);}
   }
  }
  static void DrawZone(Graphics g,Rectangle r,int from,int to,Color color){
   if(to<=from)return;
   using(Brush b=new SolidBrush(color))g.FillRectangle(b,r.Left,r.Bottom-to,r.Width,to-from);
  }
 }

 enum StepState {Waiting,Active,Done,Failed}

 // Shows where the publication is: Fontes → Converter → Juntar → Validar → Enviar → Conferir ID.
 class StepTrack:Control {
  readonly string[] names;readonly StepState[] states;readonly Ease[] fill;
  public StepTrack(params string[] steps){
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   names=steps;states=new StepState[steps.Length];fill=new Ease[steps.Length];
   for(int i=0;i<steps.Length;i++)fill[i]=new Ease(.12);Height=40;
  }
  public void Reset(){for(int i=0;i<states.Length;i++){states[i]=StepState.Waiting;fill[i].Target=0;}Run();}
  public void Set(int index,StepState state){
   for(int i=0;i<states.Length;i++){
    if(i<index&&states[i]!=StepState.Failed)states[i]=StepState.Done;
    if(i>index)states[i]=StepState.Waiting;
   }
   if(index>=0&&index<states.Length)states[index]=state;
   for(int i=0;i<states.Length;i++)fill[i].Target=states[i]==StepState.Waiting?0:1;
   Run();
  }
  public StepState State(int index){return states[index];}
  void Run(){Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=false;foreach(Ease f in fill)more|=f.Step(dt);Invalidate();return more;});}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Ink.BackOf(this));g.SmoothingMode=SmoothingMode.AntiAlias;
   int n=names.Length;if(n==0)return;
   float span=(Width-24f)/Math.Max(1,n-1),cy=11;
   for(int i=0;i<n-1;i++){
    float x0=12+i*span,x1=x0+span;
    using(Pen p=new Pen(Theme.Border,2))g.DrawLine(p,x0+7,cy,x1-7,cy);
    double t=fill[i+1].Value;
    if(t>0)using(Pen p=new Pen(Theme.Accent,2))g.DrawLine(p,x0+7,cy,x0+7+(float)((x1-x0-14)*t),cy);
   }
   for(int i=0;i<n;i++){
    float x=12+i*span;
    Color c=states[i]==StepState.Failed?Theme.Danger:Ink.Mix(Theme.Border,Theme.Accent,fill[i].Value);
    RectangleF dot=new RectangleF(x-6,cy-6,12,12);
    if(states[i]==StepState.Active){using(Brush b=new SolidBrush(Ink.Alpha(Theme.Accent,60)))g.FillEllipse(b,RectangleF.Inflate(dot,4,4));}
    using(Brush b=new SolidBrush(states[i]==StepState.Waiting?Theme.Surface:c))g.FillEllipse(b,dot);
    using(Pen p=new Pen(c,1.5f))g.DrawEllipse(p,dot);
    if(states[i]==StepState.Done)Icons.Draw(g,Glyph.Check,RectangleF.Inflate(dot,-2,-2),Color.White);
    if(states[i]==StepState.Failed)Icons.Draw(g,Glyph.Close,RectangleF.Inflate(dot,-2,-2),Color.White);
    Size size=TextRenderer.MeasureText(names[i],Font);
    int tx=(int)Math.Max(0,Math.Min(Width-size.Width,x-size.Width/2f));
    TextRenderer.DrawText(g,names[i],Font,new Point(tx,22),states[i]==StepState.Waiting?Theme.Muted:Theme.Text,Ink.BackOf(this));
   }
  }
 }
}
