using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AirSpeed {
 class RowEntry {
  public string Title="",Sub="",Note="",Badge="";
  public Color BadgeColor=Theme.Muted;public Color? NoteColor;
  public bool HasCheck,Checked,Removable=true;
  public double Percent=-1;public object Tag;
  internal double Shown;internal readonly Ease Hover=new Ease(.07);
 }
 // Cards and destinations: tall rows with a state badge, a progress line and a remove cross.
 class RowList:Control {
  public readonly List<RowEntry> Rows=new List<RowEntry>();
  public string Empty="";public event Action SelectionChanged,CheckedChanged;public event Action<RowEntry> Removed;
  const int RowHeight=76,Gap=6;int scroll;RowEntry selected,hot;bool hotCross;
  public RowList(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);TabStop=true;}
  public RowEntry Selected {get{return selected;}set{if(selected==value)return;selected=value;Invalidate();if(SelectionChanged!=null)SelectionChanged();}}
  int MaxScroll {get{return Math.Max(0,Rows.Count*(RowHeight+Gap)-Gap-Height);}}
  Rectangle Bounds2(int i){return new Rectangle(0,i*(RowHeight+Gap)-scroll,Width-(MaxScroll>0?8:0),RowHeight);}
  Rectangle Cross(Rectangle r){return new Rectangle(r.Right-26,r.Y+6,20,20);}
  Rectangle Box(Rectangle r){return new Rectangle(r.X+10,r.Y+11,16,16);}
  RowEntry At(Point p){for(int i=0;i<Rows.Count;i++)if(Bounds2(i).Contains(p))return Rows[i];return null;}
  void Animate(){Motion.Run(this,delegate(double dt){
   if(IsDisposed)return false;bool more=false;
   foreach(RowEntry r in Rows){more|=r.Hover.Step(dt);double target=Math.Max(0,r.Percent);if(Math.Abs(target-r.Shown)>.05){r.Shown+=(target-r.Shown)*(1-Math.Exp(-dt/.12));more=true;}else r.Shown=target;}
   Invalidate();return more;});}
  // Call after changing rows.
  public void Sync(){if(selected!=null&&!Rows.Contains(selected))Selected=null;scroll=Math.Max(0,Math.Min(scroll,MaxScroll));Animate();}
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
     RowEntry r=Rows[i];Rectangle b=Bounds2(i);if(b.Bottom<0||b.Top>Height)continue;bool on=r==selected;
     g.SmoothingMode=SmoothingMode.AntiAlias;RectangleF box=new RectangleF(b.X+.5f,b.Y+.5f,b.Width-1,b.Height-1);
     Color fill=Ink.Mix(Theme.Raised,on?Ink.Mix(Theme.RaisedHover,Theme.Accent,.12):Theme.RaisedHover,on?1:r.Hover.Value);
     Ink.Fill(g,box,6,fill);Ink.Stroke(g,box,6,on?Ink.Mix(Theme.Border,Theme.Accent,Focused?.9:.6):Theme.Border,1);
     int left=b.X+12,right=b.Right-12;
     if(r.HasCheck){Rectangle c=Box(b);DrawCheck(g,c,r.Checked);left=c.Right+8;}
     if(r.Removable){Rectangle x=Cross(b);bool h=hotCross&&hot==r;if(h)Ink.Fill(g,x,4,Ink.Mix(fill,Theme.Danger,.75));Icons.Draw(g,Glyph.Close,RectangleF.Inflate(x,-3,-3),h?Color.White:Theme.Muted);right=x.Left-6;}
     g.SmoothingMode=SmoothingMode.Default;
     if(r.Badge!=""){Size s=TextRenderer.MeasureText(r.Badge,small);Rectangle p=new Rectangle(right-s.Width-6,b.Y+9,s.Width+6,19);g.SmoothingMode=SmoothingMode.AntiAlias;Ink.Fill(g,p,4,Ink.Mix(fill,r.BadgeColor,.22));g.SmoothingMode=SmoothingMode.Default;TextRenderer.DrawText(g,r.Badge,small,p,Ink.Mix(r.BadgeColor,Color.White,.3),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);right=p.Left-6;}
     TextRenderer.DrawText(g,r.Title,strong,new Rectangle(left,b.Y+8,Math.Max(0,right-left),22),Theme.Text,Line);
     TextRenderer.DrawText(g,r.Sub,small,new Rectangle(b.X+10,b.Y+31,b.Width-20,18),Theme.Muted,Line);
     TextRenderer.DrawText(g,r.Note,small,new Rectangle(b.X+10,b.Y+49,b.Width-20,18),r.NoteColor??Theme.Muted,Line);
     if(r.Percent>=0){RectangleF bar=new RectangleF(b.X+12,b.Bottom-6,b.Width-24,3);g.SmoothingMode=SmoothingMode.AntiAlias;Ink.Fill(g,bar,1.5f,Theme.Well);bar.Width=(float)(bar.Width*Math.Min(100,r.Shown)/100);if(bar.Width>1)Ink.Fill(g,bar,1.5f,r.BadgeColor);}
    }
   if(MaxScroll>0){g.SmoothingMode=SmoothingMode.AntiAlias;float all=Rows.Count*(RowHeight+Gap)-Gap,h=Math.Max(24,Height*Height/all);Ink.Fill(g,new RectangleF(Width-4,(Height-h)*scroll/MaxScroll,4,h),2,Theme.BorderHover);}
  }
  public static void DrawCheck(Graphics g,Rectangle c,bool value){
   SmoothingMode old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;RectangleF r=new RectangleF(c.X+.5f,c.Y+.5f,c.Width-1,c.Height-1);
   Ink.Fill(g,r,3,value?Theme.Go:Theme.Well);Ink.Stroke(g,r,3,value?Theme.Go:Theme.BorderHover,1);if(value)Icons.Draw(g,Glyph.Check,RectangleF.Inflate(r,-2,-2),Color.White);g.SmoothingMode=old;
  }
 }
}
