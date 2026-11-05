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
  public DarkTabs(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Theme.Background);for(int i=0;i<TabCount;i++){Rectangle bounds=GetTabRect(i);bool selected=i==SelectedIndex;using(Brush brush=new SolidBrush(selected?Theme.Surface:Theme.Background))e.Graphics.FillRectangle(brush,bounds);TextRenderer.DrawText(e.Graphics,TabPages[i].Text,Font,bounds,selected?Theme.Text:Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);if(selected)using(Pen pen=new Pen(Theme.Accent,3))e.Graphics.DrawLine(pen,bounds.Left,bounds.Bottom-2,bounds.Right,bounds.Bottom-2);}}
 }
 class DarkProgress:Control {
  int value,phase;ProgressBarStyle style;readonly Timer timer=new Timer();
  public DarkProgress(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);timer.Interval=50;timer.Tick+=delegate{phase=(phase+6)%Math.Max(1,Width);Invalidate();};}
  public int Value{get{return value;}set{this.value=Math.Max(0,Math.Min(100,value));Invalidate();}}
  public ProgressBarStyle Style{get{return style;}set{style=value;if(value==ProgressBarStyle.Marquee)timer.Start();else timer.Stop();Invalidate();}}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Theme.Background);Rectangle bounds=new Rectangle(0,Math.Max(0,Height/2-3),Width,6);using(Brush brush=new SolidBrush(Theme.Surface))e.Graphics.FillRectangle(brush,bounds);Rectangle fill=bounds;fill.Width=style==ProgressBarStyle.Marquee?Math.Min(60,Width):Width*value/100;fill.X=style==ProgressBarStyle.Marquee?phase:0;using(Brush brush=new SolidBrush(Theme.Accent))e.Graphics.FillRectangle(brush,fill);}
  protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
 }
 static class Theme {
  public static readonly Color Background=Color.FromArgb(17,22,30), Surface=Color.FromArgb(25,33,45), Text=Color.FromArgb(228,235,245), Muted=Color.FromArgb(155,171,193), Accent=Color.FromArgb(66,155,220);
  [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]static extern int SetWindowTheme(IntPtr handle,string app,string id);
  static readonly HashSet<Control> styled=new HashSet<Control>();
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
  public static Image Logo(){Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("AirSpeed.sbt.png");if(stream==null)return null;using(stream)using(Image image=Image.FromStream(stream))return new Bitmap(image);}
  public static void Apply(Control control){
   control.BackColor=control is TextBox||control is ListView||control is TreeView||control is ListBox||control is ComboBox?Surface:Background;control.ForeColor=Text;
   Button button=control as Button;if(button!=null){button.FlatStyle=FlatStyle.Flat;button.BackColor=Surface;button.FlatAppearance.BorderColor=Color.FromArgb(49,63,82);button.FlatAppearance.MouseOverBackColor=Color.FromArgb(39,63,87);}
   CheckBox check=control as CheckBox;if(check!=null)check.FlatStyle=FlatStyle.Flat;
   TextBox input=control as TextBox;if(input!=null)input.BorderStyle=BorderStyle.FixedSingle;
   if(styled.Add(control)){
    control.Disposed+=delegate{styled.Remove(control);};if(Environment.OSVersion.Platform==PlatformID.Win32NT&&Environment.OSVersion.Version.Major>=10&&(control is ListView||control is TreeView||control is TextBox||control is ComboBox))control.HandleCreated+=delegate{try{SetWindowTheme(control.Handle,"DarkMode_Explorer",null);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};
    if(button!=null)button.Paint+=delegate(object sender,PaintEventArgs e){if(!button.Enabled){e.Graphics.Clear(Surface);TextRenderer.DrawText(e.Graphics,button.Text,button.Font,button.ClientRectangle,Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}};
    Form form=control as Form;if(form!=null){form.HandleCreated+=delegate{try{int dark=1;DwmSetWindowAttribute(form.Handle,20,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};using(Stream icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("AirSpeed.sbt.ico")){if(icon!=null)form.Icon=new Icon(icon);}}
    ListView list=control as ListView;if(list!=null){list.OwnerDraw=true;list.DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e){using(Brush brush=new SolidBrush(Surface))e.Graphics.FillRectangle(brush,e.Bounds);TextRenderer.DrawText(e.Graphics,e.Header.Text,list.Font,Rectangle.Inflate(e.Bounds,-6,0),Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);};if((string)list.Tag!="progress")list.DrawSubItem+=DrawCell;list.DrawItem+=delegate(object sender,DrawListViewItemEventArgs e){if(list.View!=View.Details)e.DrawDefault=true;};}
    TabControl tabs=control as TabControl;if(tabs!=null){tabs.DrawMode=TabDrawMode.OwnerDrawFixed;tabs.Padding=new Point(18,8);tabs.DrawItem+=delegate(object sender,DrawItemEventArgs e){bool selected=e.Index==tabs.SelectedIndex;using(Brush brush=new SolidBrush(selected?Surface:Background))e.Graphics.FillRectangle(brush,e.Bounds);TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,tabs.Font,e.Bounds,selected?Text:Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);if(selected)using(Pen pen=new Pen(Accent,3))e.Graphics.DrawLine(pen,e.Bounds.Left,e.Bounds.Bottom-2,e.Bounds.Right,e.Bounds.Bottom-2);};}
   }
   if(control.ContextMenuStrip!=null){control.ContextMenuStrip.BackColor=Surface;control.ContextMenuStrip.ForeColor=Text;control.ContextMenuStrip.Renderer=new ToolStripProfessionalRenderer(new DarkMenu());}
   foreach(Control child in control.Controls)Apply(child);
  }
  public static void DrawCell(object sender,DrawListViewSubItemEventArgs e){bool selected=e.Item.Selected;using(Brush brush=new SolidBrush(selected?Color.FromArgb(37,67,94):Surface))e.Graphics.FillRectangle(brush,e.Bounds);ListView list=(ListView)sender;Rectangle text=Rectangle.Inflate(e.Bounds,-5,0);if(e.ColumnIndex==0&&list.SmallImageList!=null){int index=list.SmallImageList.Images.IndexOfKey(e.Item.ImageKey);if(index>=0)list.SmallImageList.Draw(e.Graphics,e.Bounds.Left+3,e.Bounds.Top+(e.Bounds.Height-list.SmallImageList.ImageSize.Height)/2,index);text.X+=list.SmallImageList.ImageSize.Width+4;text.Width-=list.SmallImageList.ImageSize.Width+4;}TextRenderer.DrawText(e.Graphics,e.SubItem.Text,list.Font,text,e.Item.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}
  public static DialogResult Message(string text,string caption="AirSpeed FTP",MessageBoxButtons buttons=MessageBoxButtons.OK,MessageBoxIcon icon=MessageBoxIcon.None){using(Form dialog=new Form{Text=caption,Size=new Size(580,270),MinimumSize=new Size(450,220),StartPosition=FormStartPosition.CenterParent,Font=new Font("Segoe UI",10)}){TextBox content=new TextBox{Text=text,Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical};FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(6)};dialog.Controls.Add(content);dialog.Controls.Add(actions);if(buttons==MessageBoxButtons.YesNo){Button no=Ui.Button(actions,"Não",delegate{dialog.DialogResult=DialogResult.No;});Ui.Button(actions,"Sim",delegate{dialog.DialogResult=DialogResult.Yes;});dialog.CancelButton=no;dialog.AcceptButton=no;}else{Button ok=Ui.Button(actions,"OK",delegate{dialog.DialogResult=DialogResult.OK;});dialog.AcceptButton=ok;dialog.CancelButton=ok;}Apply(dialog);return dialog.ShowDialog(Form.ActiveForm);}}
  sealed class DarkMenu:ProfessionalColorTable {public override Color MenuItemSelected{get{return Background;}}public override Color ImageMarginGradientBegin{get{return Surface;}}public override Color ImageMarginGradientMiddle{get{return Surface;}}public override Color ImageMarginGradientEnd{get{return Surface;}}}
 }
}
