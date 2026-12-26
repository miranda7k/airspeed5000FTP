using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AirSpeed {
 public class LayoutSize {public string Name="";public int Value;}
 // Sizes chosen by the user on this computer: panels and window.
 public class LayoutSettings {
  public List<LayoutSize> Sizes=new List<LayoutSize>();
  static LayoutSettings current;static bool dirty;
  internal static LayoutSettings Current {get{if(current==null)try{current=IngestStore.Load<LayoutSettings>("layout.xml");}catch(Exception e){Log.Write("Tamanhos da tela não lidos: "+e.Message);current=new LayoutSettings();}return current;}}
  internal int Get(string name,int normal){foreach(LayoutSize s in Sizes)if(s.Name==name)return s.Value;return normal;}
  internal void Set(string name,int value){foreach(LayoutSize s in Sizes)if(s.Name==name){if(s.Value!=value){s.Value=value;dirty=true;}return;}Sizes.Add(new LayoutSize{Name=name,Value=value});dirty=true;}
  // Losing a panel size is never a reason to interrupt the work.
  internal static void Save(){if(!dirty)return;try{IngestStore.Save("layout.xml",Current);dirty=false;}catch(Exception e){Log.Write("Tamanhos da tela não salvos: "+e.Message);}}
 }

 // The button of the program on the Windows taskbar fills with the work, and calls when all of it ends while another program is in front.
 // Windows only; anything that fails here is ignored, because the work does not depend on it.
 static class Taskbar {
  [ComImport,Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IList3 {
   [PreserveSig]int HrInit();[PreserveSig]int AddTab(IntPtr w);[PreserveSig]int DeleteTab(IntPtr w);[PreserveSig]int ActivateTab(IntPtr w);[PreserveSig]int SetActiveAlt(IntPtr w);
   [PreserveSig]int MarkFullscreenWindow(IntPtr w,[MarshalAs(UnmanagedType.Bool)]bool full);[PreserveSig]int SetProgressValue(IntPtr w,ulong done,ulong total);[PreserveSig]int SetProgressState(IntPtr w,int state);
  }
  [StructLayout(LayoutKind.Sequential)]struct Flash {public int Size;public IntPtr Window;public int Flags,Count,Timeout;}
  [DllImport("user32.dll")]static extern bool FlashWindowEx(ref Flash f);
  static readonly Dictionary<Control,double> work=new Dictionary<Control,double>();static IList3 bar;static bool off=Environment.OSVersion.Platform!=PlatformID.Win32NT;static int last=-1;
  // part from 0 to 1, or -1 when there is nothing running.
  public static void Report(Control from,double part){
   bool had=work.Remove(from);if(part>=0)work[from]=Math.Min(1,part);if(!had&&part<0||off)return;
   Form form=from.FindForm();if(form==null||!form.IsHandleCreated||!form.ShowInTaskbar)return;
   double sum=0;foreach(double d in work.Values)sum+=d;int now=work.Count==0?-1:(int)(sum*100/work.Count);if(now==last)return;last=now;
   try{
    if(bar==null){bar=(IList3)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090")));bar.HrInit();}
    if(now<0){bar.SetProgressState(form.Handle,0);if(Form.ActiveForm==null){Flash f=new Flash{Window=form.Handle,Flags=2|12,Count=3};f.Size=Marshal.SizeOf(typeof(Flash));FlashWindowEx(ref f);}}
    else{bar.SetProgressState(form.Handle,2);bar.SetProgressValue(form.Handle,(ulong)Math.Max(1,now),100);}
   }catch(Exception e){off=true;Log.Write("Barra de tarefas: "+e.Message);}
  }
 }

 // Line between two panels of a TableLayoutPanel. Dragging changes the fixed column or row beside it; a double click restores it.
 // The size asked for is kept, and the panel shrinks by itself while the window is too small for it.
 class Grip:Control {
  public const int Thick=8;
  readonly TableLayoutPanel table;readonly bool columns,after;readonly int line,minimum,normal,room;readonly string key;int wanted,from,start;bool held;readonly Ease hover=new Ease(.06);
  // line = the fixed column or row it controls; after = that panel comes after the grip; room = what the flexible panel always keeps.
  Grip(TableLayoutPanel table,bool columns,int at,int line,int minimum,int room,string key){
   this.table=table;this.columns=columns;this.line=line;this.minimum=minimum;this.room=room;this.key=key;after=line>at;normal=(int)Size2;wanted=Math.Max(minimum,LayoutSettings.Current.Get(key,normal));
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);SetStyle(ControlStyles.Selectable,false);TabStop=false;
   Cursor=columns?Cursors.SizeWE:Cursors.SizeNS;Dock=DockStyle.Fill;Margin=new Padding(0);Ui.Tips.SetToolTip(this,"Arraste para ajustar o tamanho. Dois cliques voltam ao padrão.");
   if(columns)table.Controls.Add(this,at,0);else table.Controls.Add(this,0,at);
   table.SizeChanged+=delegate{Fit();};
  }
  public static Grip Column(TableLayoutPanel table,int at,int line,int minimum,int room,string key){return new Grip(table,true,at,line,minimum,room,key);}
  public static Grip Row(TableLayoutPanel table,int at,int line,int minimum,int room,string key){return new Grip(table,false,at,line,minimum,room,key);}
  float Size2 {
   get{return columns?table.ColumnStyles[line].Width:table.RowStyles[line].Height;}
   set{if(Math.Abs(Size2-value)<1)return;if(columns)table.ColumnStyles[line].Width=value;else table.RowStyles[line].Height=value;}
  }
  internal int Wanted {get{return wanted;}}
  // Free length for this panel once every other fixed one has its own.
  int Limit(){
   int total=columns?table.ClientSize.Width-table.Padding.Horizontal:table.ClientSize.Height-table.Padding.Vertical;
   if(columns){for(int i=0;i<table.ColumnStyles.Count;i++)if(i!=line&&table.ColumnStyles[i].SizeType==SizeType.Absolute)total-=(int)table.ColumnStyles[i].Width;}
   else for(int i=0;i<table.RowStyles.Count;i++)if(i!=line&&table.RowStyles[i].SizeType==SizeType.Absolute)total-=(int)table.RowStyles[i].Height;
   return total-room;
  }
  internal void Fit(){if(table.ClientSize.Width<50||table.ClientSize.Height<50)return;Size2=Math.Max(minimum,Math.Min(wanted,Limit()));}
  internal void Ask(int size){wanted=Math.Max(minimum,Math.Min(size,Math.Max(minimum,Limit())));Fit();}
  int Mouse(){return columns?MousePosition.X:MousePosition.Y;}
  void Animate(double to){hover.Target=to;Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=hover.Step(dt);Invalidate();return more;});}
  void Keep(){LayoutSettings.Current.Set(key,wanted);LayoutSettings.Save();}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Animate(1);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(!held)Animate(0);}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;if(e.Clicks>1){held=false;wanted=normal;Fit();Keep();return;}held=true;from=Mouse();start=(int)Size2;}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(!held)return;int move=Mouse()-from;if(move==0&&(int)Size2==start)return;Ask(start+(after?-move:move));table.Update();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(!held)return;held=false;if(!ClientRectangle.Contains(e.Location))Animate(0);if((int)Size2!=start)Keep();}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Ink.BackOf(this));g.SmoothingMode=SmoothingMode.AntiAlias;double v=hover.Value;float length=(float)(22+26*v),thick=(float)(2+v);
   RectangleF r=columns?new RectangleF((Width-thick)/2,(Height-length)/2,thick,length):new RectangleF((Width-length)/2,(Height-thick)/2,length,thick);
   Color a=Theme.Border,b=Theme.Accent;Ink.Fill(g,r,thick/2,Color.FromArgb((int)(a.R+(b.R-a.R)*v),(int)(a.G+(b.G-a.G)*v),(int)(a.B+(b.B-a.B)*v)));
  }
 }

 static class Fluid {
  // A bar of buttons goes to a second line when it does not fit, and its row grows with it.
  public static void Wrap(FlowLayoutPanel bar,TableLayoutPanel table,int row){
   bar.WrapContents=true;bar.AutoSize=false;bar.Dock=DockStyle.Fill;int normal=(int)table.RowStyles[row].Height;bool busy=false;
   EventHandler fit=delegate{
    if(busy||bar.Width<40)return;busy=true;
    try{int need=0,x=bar.Padding.Left,y=bar.Padding.Top,line=0;
     foreach(Control c in bar.Controls){if(bar.Visible&&!c.Visible)continue;int w=c.Width+c.Margin.Horizontal,h=c.Height+c.Margin.Vertical;if(x>bar.Padding.Left&&x+w>bar.ClientSize.Width-bar.Padding.Right){x=bar.Padding.Left;y+=line;line=0;}x+=w;line=Math.Max(line,h);}
     need=Math.Max(normal,y+line+bar.Padding.Bottom);if(table.RowStyles[row].Height!=need)table.RowStyles[row].Height=need;
    }finally{busy=false;}
   };
   bar.SizeChanged+=fit;bar.VisibleChanged+=fit;foreach(Control c in bar.Controls)c.SizeChanged+=fit;fit(bar,EventArgs.Empty);
  }
  // The window opens where it was left, when that place still is on a screen.
  public static void Remember(Form form){
   LayoutSettings s=LayoutSettings.Current;int w=s.Get("janela.w",0),h=s.Get("janela.h",0);
   if(w>=form.MinimumSize.Width&&h>=form.MinimumSize.Height){
    Rectangle r=new Rectangle(s.Get("janela.x",0),s.Get("janela.y",0),w,h),title=new Rectangle(r.X+40,r.Y,Math.Max(1,r.Width-80),30);
    foreach(Screen screen in Screen.AllScreens){Rectangle seen=Rectangle.Intersect(screen.WorkingArea,title);if(seen.Width>200&&seen.Height>=20){form.StartPosition=FormStartPosition.Manual;form.Bounds=r;break;}}
    if(s.Get("janela.max",0)==1)form.WindowState=FormWindowState.Maximized;
   }
   form.FormClosed+=delegate{
    Rectangle r=form.WindowState==FormWindowState.Normal?form.Bounds:form.RestoreBounds;
    s.Set("janela.x",r.X);s.Set("janela.y",r.Y);s.Set("janela.w",r.Width);s.Set("janela.h",r.Height);s.Set("janela.max",form.WindowState==FormWindowState.Maximized?1:0);LayoutSettings.Save();
   };
  }
 }
}
