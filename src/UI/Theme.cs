using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace AirSpeed {
 // Keep the standard tab keyboard/navigation behavior, but paint its entire surface.
 class DarkTabs:TabControl {
  // The underline slides between tabs instead of jumping.
  readonly Ease x=new Ease(.07),w=new Ease(.07);bool placed;
  public DarkTabs(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Slide();}
  protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);placed=false;Invalidate();}
  // A new name changes the width of the tab, and the line under it goes along.
  public void Rename(TabPage page,string text){if(page.Text==text)return;page.Text=text;Slide();Invalidate();}
  void Slide(){
   // Asking for a tab position creates the window again, which fails while the form is closing.
   if(!IsHandleCreated||SelectedIndex<0||SelectedIndex>=TabCount)return;
   Rectangle r=GetTabRect(SelectedIndex);x.Target=r.Left;w.Target=r.Width;
   if(!placed){x.Value=x.Target;w.Value=w.Target;placed=true;Invalidate();return;}
   Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=x.Step(dt)|w.Step(dt);Invalidate();return more;});
  }
  // On process exit the runtime can take the window away in the middle of a paint; there is nothing left to draw then.
  protected override void OnPaint(PaintEventArgs e){try{Draw(e);}catch(System.ComponentModel.Win32Exception){if(IsHandleCreated)throw;}}
  void Draw(PaintEventArgs e){
   e.Graphics.Clear(Theme.Background);if(!IsHandleCreated||Disposing||IsDisposed)return;
   if(!placed)Slide();
   for(int i=0;i<TabCount;i++){
    Rectangle bounds=GetTabRect(i);bool selected=i==SelectedIndex;
    TextRenderer.DrawText(e.Graphics,TabPages[i].Text,Font,bounds,selected?Theme.Text:Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
   }
   if(TabCount>0){
    Rectangle first=GetTabRect(0);
    using(Pen line=new Pen(Theme.Hairline))e.Graphics.DrawLine(line,0,first.Bottom-1,Width,first.Bottom-1);
    using(Brush accent=new SolidBrush(Theme.Accent))e.Graphics.FillRectangle(accent,(float)x.Value+10,first.Bottom-3,(float)Math.Max(0,w.Value-20),2.5f);
   }
  }
 }
 class DarkProgress:Control {
  int value,phase;ProgressBarStyle style;readonly Timer timer=new Timer();readonly Ease shown=new Ease(.12);
  public DarkProgress(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);timer.Interval=30;timer.Tick+=delegate{phase=(phase+5)%Math.Max(1,Width+60);Invalidate();};}
  public int Value{get{return value;}set{int next=Math.Max(0,Math.Min(100,value));if(next<this.value)shown.Value=next;this.value=next;shown.Target=next;Motion.Run(this,delegate(double dt){if(IsDisposed)return false;bool more=shown.Step(dt);Invalidate();return more;});}}
  public ProgressBarStyle Style{get{return style;}set{style=value;if(value==ProgressBarStyle.Marquee)timer.Start();else timer.Stop();Invalidate();}}
  protected override void OnPaint(PaintEventArgs e){
   Color back=Ink.BackOf(this);e.Graphics.Clear(back);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   RectangleF bounds=new RectangleF(0,Math.Max(0,Height/2-3),Width,6);
   Ink.Fill(e.Graphics,bounds,3,Theme.Well);
   RectangleF fill=bounds;
   if(style==ProgressBarStyle.Marquee){fill.Width=Math.Min(60,Width);fill.X=phase-60;}else fill.Width=(float)(Width*shown.Value/100);
   if(fill.Width>=1){e.Graphics.SetClip(bounds);Ink.Fill(e.Graphics,fill,3,Theme.Accent);e.Graphics.ResetClip();}
  }
  protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
 }
 static class Theme {
  public static readonly Color Background=Color.FromArgb(17,22,30), Surface=Color.FromArgb(25,33,45), Text=Color.FromArgb(228,235,245), Muted=Color.FromArgb(155,171,193), Accent=Color.FromArgb(66,155,220);
  // Neutral graphite steps, one accent, and one hue per kind of action or state.
  public static readonly Color Raised=Color.FromArgb(34,44,58), RaisedHover=Color.FromArgb(44,57,74), Border=Color.FromArgb(52,65,84), BorderHover=Color.FromArgb(76,94,118),
   Hairline=Color.FromArgb(37,47,62), Well=Color.FromArgb(11,15,21), AccentHover=Color.FromArgb(92,174,234),
   Danger=Color.FromArgb(222,84,76), DangerText=Color.FromArgb(240,146,138), Success=Color.FromArgb(72,182,122), Warning=Color.FromArgb(232,176,66),
   Go=Color.FromArgb(46,158,102), GoText=Color.FromArgb(134,214,170), WarningText=Color.FromArgb(240,203,130), AccentText=Color.FromArgb(146,201,240);
  [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]static extern int SetWindowTheme(IntPtr handle,string app,string id);
  // Dark scroll bars exist from Windows 10 1809 on. Windows reports an old version to programs without a manifest, so ntdll is asked.
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct OsInfo {public int Size,Major,Minor,Build,Platform;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Pack;}
  [DllImport("ntdll.dll")]static extern int RtlGetVersion(ref OsInfo info);
  [DllImport("uxtheme.dll",EntryPoint="#135")]static extern int AllowDark(int mode);
  static readonly bool DarkBars=EnableDark();
  static bool EnableDark(){
   if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return false;
   try{OsInfo info=new OsInfo();info.Size=Marshal.SizeOf(typeof(OsInfo));if(RtlGetVersion(ref info)!=0||info.Major<10||info.Build<17763)return false;AllowDark(1);return true;}
   catch(EntryPointNotFoundException){return false;}catch(DllNotFoundException){return false;}
  }
  static readonly HashSet<Control> styled=new HashSet<Control>();
  static readonly HashSet<Control> kept=new HashSet<Control>();
  // Colours set on this control are intentional (muted hints, status text): Apply leaves them alone.
  public static T Keep<T>(T control) where T:Control{kept.Add(control);control.Disposed+=delegate{kept.Remove(control);};return control;}
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
  public static Image Logo(){Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("AirSpeed.sbt.png");if(stream==null)return null;using(stream)using(Image image=Image.FromStream(stream))return new Bitmap(image);}
  public static void Apply(Control control){
   bool field=control is TextBox||control is ListView||control is TreeView||control is ListBox||control is ComboBox||control is NumericUpDown;
   bool card=false;for(Control c=control;c!=null;c=c.Parent)if(c is Card){card=true;break;}
   // Inside a card the surface steps up one level, and inputs step up again.
   if(!kept.Contains(control)){control.BackColor=field?(card&&!(control is ListView)?Raised:Surface):card?Surface:Background;control.ForeColor=Text;}
   Button button=control is FlatButton?null:control as Button;if(button!=null){button.FlatStyle=FlatStyle.Flat;button.BackColor=Surface;button.FlatAppearance.BorderColor=Color.FromArgb(49,63,82);button.FlatAppearance.MouseOverBackColor=Color.FromArgb(39,63,87);}
   CheckBox check=control as CheckBox;if(check!=null)check.FlatStyle=FlatStyle.Flat;
   TextBox input=control as TextBox;if(input!=null)input.BorderStyle=BorderStyle.FixedSingle;
   if(styled.Add(control)){
    control.Disposed+=delegate{styled.Remove(control);};if(DarkBars&&(control is ListView||control is TreeView||control is TextBox||control is ComboBox))control.HandleCreated+=delegate{try{SetWindowTheme(control.Handle,"DarkMode_Explorer",null);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};
    if(button!=null)button.Paint+=delegate(object sender,PaintEventArgs e){if(!button.Enabled){e.Graphics.Clear(Surface);TextRenderer.DrawText(e.Graphics,button.Text,button.Font,button.ClientRectangle,Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}};
    Form form=control as Form;if(form!=null){form.HandleCreated+=delegate{try{int dark=1;DwmSetWindowAttribute(form.Handle,20,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};using(Stream icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("AirSpeed.sbt.ico")){if(icon!=null)form.Icon=new Icon(icon);}}
    ListView list=control as ListView;if(list!=null){list.OwnerDraw=true;list.DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e){using(Brush brush=new SolidBrush(Surface))e.Graphics.FillRectangle(brush,e.Bounds);TextRenderer.DrawText(e.Graphics,e.Header.Text,list.Font,Rectangle.Inflate(e.Bounds,-6,0),Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);};if((string)list.Tag!="progress")list.DrawSubItem+=DrawCell;list.DrawItem+=delegate(object sender,DrawListViewItemEventArgs e){if(list.View!=View.Details)e.DrawDefault=true;};}
    TabControl tabs=control as TabControl;if(tabs!=null){tabs.DrawMode=TabDrawMode.OwnerDrawFixed;tabs.Padding=new Point(18,8);tabs.DrawItem+=delegate(object sender,DrawItemEventArgs e){bool selected=e.Index==tabs.SelectedIndex;using(Brush brush=new SolidBrush(selected?Surface:Background))e.Graphics.FillRectangle(brush,e.Bounds);TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,tabs.Font,e.Bounds,selected?Text:Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);if(selected)using(Pen pen=new Pen(Accent,3))e.Graphics.DrawLine(pen,e.Bounds.Left,e.Bounds.Bottom-2,e.Bounds.Right,e.Bounds.Bottom-2);};}
   }
   if(control.ContextMenuStrip!=null){control.ContextMenuStrip.BackColor=Surface;control.ContextMenuStrip.ForeColor=Text;control.ContextMenuStrip.Renderer=new ToolStripProfessionalRenderer(new DarkMenu());}
   foreach(Control child in control.Controls)Apply(child);
  }
  public static void DrawCell(object sender,DrawListViewSubItemEventArgs e){bool selected=e.Item.Selected;using(Brush brush=new SolidBrush(selected?Color.FromArgb(37,67,94):Surface))e.Graphics.FillRectangle(brush,e.Bounds);ListView list=(ListView)sender;Rectangle text=Rectangle.Inflate(e.Bounds,-5,0);if(e.ColumnIndex==0&&list.SmallImageList!=null){int index=list.SmallImageList.Images.IndexOfKey(e.Item.ImageKey);if(index>=0)list.SmallImageList.Draw(e.Graphics,e.Bounds.Left+3,e.Bounds.Top+(e.Bounds.Height-list.SmallImageList.ImageSize.Height)/2,index);text.X+=list.SmallImageList.ImageSize.Width+4;text.Width-=list.SmallImageList.ImageSize.Width+4;}TextRenderer.DrawText(e.Graphics,e.SubItem.Text,list.Font,text,e.Item.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}
  public static DialogResult Message(string text,string caption="MM Central",MessageBoxButtons buttons=MessageBoxButtons.OK,MessageBoxIcon icon=MessageBoxIcon.None){using(Form dialog=new Form{Text=caption,Size=new Size(580,270),MinimumSize=new Size(450,220),StartPosition=FormStartPosition.CenterParent,Font=new Font("Segoe UI",10)}){TextBox content=new TextBox{Text=text,Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical};FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(6)};dialog.Controls.Add(content);dialog.Controls.Add(actions);if(buttons==MessageBoxButtons.YesNo){Button no=Ui.Button(actions,"Não",delegate{dialog.DialogResult=DialogResult.No;});Ui.Button(actions,"Sim",delegate{dialog.DialogResult=DialogResult.Yes;});dialog.CancelButton=no;dialog.AcceptButton=no;}else{Button ok=Ui.Button(actions,"OK",delegate{dialog.DialogResult=DialogResult.OK;});dialog.AcceptButton=ok;dialog.CancelButton=ok;}Apply(dialog);return dialog.ShowDialog(Form.ActiveForm);}}
  sealed class DarkMenu:ProfessionalColorTable {public override Color MenuItemSelected{get{return Background;}}public override Color ImageMarginGradientBegin{get{return Surface;}}public override Color ImageMarginGradientMiddle{get{return Surface;}}public override Color ImageMarginGradientEnd{get{return Surface;}}}
 }
}
