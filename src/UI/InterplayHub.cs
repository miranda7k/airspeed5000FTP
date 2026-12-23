using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MmIe.Core;

namespace AirSpeed {
 // Several Interplays open at the same time, each one in its own tab. All of them send material to the same timeline.
 class InterplayHub:UserControl {
  public const int Most=8;
  readonly DarkTabs tabs=new DarkTabs{Dock=DockStyle.Fill};readonly FlatButton add,close;
  readonly Diagnostico diagnostics=new Diagnostico(Path.Combine(Path.GetDirectoryName(Settings.Location),"interplay-diagnostico.txt"));
  public InterplayHub(){
   Controls.Add(tabs);FlowLayoutPanel bar=new FlowLayoutPanel{Size=new Size(10,10),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,Margin=new Padding(0),Anchor=AnchorStyles.Top|AnchorStyles.Right};Controls.Add(bar);bar.BringToFront();
   add=Ui.Button(bar,"Outro Interplay",delegate{Add();},Tone.Ghost,Glyph.Plus);add.Margin=new Padding(0);Ui.Tips.SetToolTip(add,"Conecta a mais um Interplay sem sair deste");
   close=Ui.Tool(bar,Glyph.Close,"Fechar esta conexão",CloseCurrent);close.Margin=new Padding(0);
   EventHandler place=delegate{bar.Location=new Point(Math.Max(0,ClientSize.Width-bar.Width-10),0);};SizeChanged+=place;bar.SizeChanged+=place;
   tabs.SelectedIndexChanged+=delegate{foreach(InterplayView v in Views)if(v!=Current)v.Pause();};
   Add();
  }
  public List<InterplayView> Views {get{List<InterplayView> l=new List<InterplayView>();foreach(TabPage p in tabs.TabPages)l.Add((InterplayView)p.Controls[0]);return l;}}
  public InterplayView Current {get{return tabs.SelectedTab==null?null:(InterplayView)tabs.SelectedTab.Controls[0];}}
  public bool Busy {get{return Views.Exists(delegate(InterplayView v){return v.Busy;});}}
  public void Pause(){foreach(InterplayView v in Views)v.Pause();}
  // The open one first: it is the one the user is looking at.
  public List<InterplaySession> Sessions {get{List<InterplaySession> l=new List<InterplaySession>();if(Current!=null&&Current.Session!=null)l.Add(Current.Session);foreach(InterplayView v in Views)if(v.Session!=null&&!l.Contains(v.Session))l.Add(v.Session);return l;}}
  Func<List<SourceMedia>,string,string,int,int,bool,string> publish;
  public Func<List<SourceMedia>,string,string,int,int,bool,string> Publish {set{publish=value;foreach(InterplayView v in Views)v.Publish=value;}}
  public InterplayView Add(){
   if(tabs.TabCount>=Most)throw new InvalidOperationException("São no máximo "+Most+" conexões ao mesmo tempo.");
   InterplayView first=tabs.TabCount==0?null:(InterplayView)tabs.TabPages[0].Controls[0],v=new InterplayView(diagnostics,first){Dock=DockStyle.Fill};v.Publish=publish;
   TabPage page=new TabPage("Nova conexão");page.Controls.Add(v);
   v.SessionChanged+=delegate{page.Text=v.Session==null?"Nova conexão":v.Session.Server.Name;tabs.Invalidate();Buttons();};
   v.ServersChanged+=delegate{foreach(InterplayView o in Views)if(o!=v)o.ShowServers();};
   // A server that is not open yet is the likely choice.
   List<string> open=new List<string>();foreach(InterplaySession s in tabs.TabCount==0?new List<InterplaySession>():Sessions)open.Add(s.Server.Name);v.Suggest(open);
   Theme.Apply(page);tabs.TabPages.Add(page);tabs.SelectedTab=page;Buttons();return v;
  }
  internal void CloseCurrent(){
   InterplayView v=Current;if(v==null||tabs.TabCount<2)return;if(v.Busy)throw new InvalidOperationException("Aguarde as tarefas desta conexão terminarem.");
   // Material already on the timeline is read from the ISIS and does not depend on the connection.
   TabPage page=tabs.SelectedTab;v.Pause();int at=tabs.SelectedIndex;tabs.SelectedIndex=at>0?at-1:1;tabs.TabPages.Remove(page);page.Dispose();Buttons();
  }
  void Buttons(){close.Enabled=tabs.TabCount>1;add.Enabled=tabs.TabCount<Most;}
 }
}
