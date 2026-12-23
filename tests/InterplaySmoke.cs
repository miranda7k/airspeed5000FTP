using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using AirSpeed;
using MmIe.Core.Interplay;

// The Interplay tab from login to export, against made-up servers. interplay <ffmpeg> <folder for screenshots>
class InterplaySmoke {
 static object Field(object o,string n){return o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 static object Call(object o,string n,params object[] a){return o.GetType().GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,a);}
 static void Shot(Form form,string file){form.Refresh();using(Bitmap b=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(Graphics g=Graphics.FromImage(b))g.CopyFromScreen(form.PointToScreen(Point.Empty),Point.Empty,b.Size);b.Save(file);}}
 static bool Pick(ListView list,string name){foreach(ListViewItem i in list.Items)if(i.Text==name){list.SelectedItems.Clear();i.Selected=true;return true;}return false;}
 public static void Run(string tool,string output){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Directory.CreateDirectory(output);
  string root=Path.Combine(Path.GetTempPath(),"interplay-ui-"+Guid.NewGuid().ToString("N")),isis=Path.Combine(root,"ISIS_B");Directory.CreateDirectory(isis);
  MainForm form=new MainForm{StartPosition=FormStartPosition.Manual,Location=Point.Empty,ClientSize=new Size(1280,820),FormBorderStyle=FormBorderStyle.None};
  ((Settings)Field(form,"settings")).Profiles.Clear();InterplayView view=(InterplayView)Field(form,"interplay");view.Remember=false;view.Decoder=delegate{return tool;};view.Options=new InterplaySettings{Paths=FakeInterplay.Media(tool,root),Servers=InterplayServer.Parse("Engine A; ws-a; ws-a2\nEngine B; ws-b\nEngine C; ws-a; ws-a")};view.ShowServers();
  List<string> hosts=new List<string>(),asked=new List<string>();view.Transport=delegate(string host){hosts.Add(host);if(host=="ws-a")throw new ConexaoException("sem resposta");return new TransporteMock(FakeInterplay.Folder);};List<string> told=new List<string>();view.Tell=delegate(string t){told.Add(t);};view.Confirm=delegate(string t){asked.Add(t);return true;};
  ListView list=(ListView)Field(view,"list");ClipPlayer player=(ClipPlayer)Field(view,"player");RowList tasks=(RowList)Field(view,"tasks");Label state=(Label)Field(view,"state");FolderTree tree=(FolderTree)Field(view,"tree");TextBox password=(TextBox)Field(view,"password");
  FlatButton connect=(FlatButton)Field(view,"connect"),edit=(FlatButton)Field(view,"edit");TabControl modes=(TabControl)Field(form,"modes");string file=Path.Combine(root,"saida.mp4");
  int stage=0,wait=0;double from=0;DateTime end=DateTime.UtcNow.AddSeconds(120);Timer timer=new Timer{Interval=60};
  Action<bool,string> check=delegate(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("ok "+what);};
  timer.Tick+=delegate{try{
   if(DateTime.UtcNow>end)throw new Exception("Tempo esgotado na etapa "+stage+": "+state.Text+" / "+((Label)Field(view,"facts")).Text+" / "+((Label)Field(view,"place")).Text);
   if(wait>0){wait--;return;}
   switch(stage){
    case 0:modes.SelectedIndex=2;((ComboBox)Field(view,"server")).SelectedIndex=2;((TextBox)Field(view,"user")).Text="teste";password.Text="teste";connect.PerformClick();stage=200;break;
    case 200:if(!connect.Enabled)return;check(told.Count==1&&told[0].Contains("Reserva")&&told[0].Contains("ws-a")&&told[0].Contains("lookups"),"falha de conexão mostra as duas máquinas");hosts.Clear();((ComboBox)Field(view,"server")).SelectedIndex=0;stage=201;break;
    case 201:check(!edit.Enabled,"sem material não há ações");((TextBox)Field(view,"user")).Text="teste";password.Text="errada";connect.PerformClick();stage=1;break;
    case 1:if(!connect.Enabled)return;check(connect.Text=="Conectar"&&password.Text==""&&hosts.Count==2,"senha errada recusada uma vez: "+state.Text);password.Text="teste";connect.PerformClick();stage++;break;
    case 2:if(connect.Text!="Desconectar")return;check(state.Text.Contains("reserva ws-a2"),"conectou pela reserva");check(password.Text=="","senha apagada da tela");stage++;break;
    case 3:if(list.Items.Count==0||tree.Nodes[0].Nodes.Count==0||(tree.Nodes[0].Nodes[0].Tag as string)=="reading")return;foreach(TreeNode n in tree.Nodes[0].Nodes)if(n.Text=="Projects")n.Expand();wait=10;stage++;break;
    case 4:foreach(TreeNode p in tree.Nodes[0].Nodes)if(p.Text=="Projects")foreach(TreeNode n in p.Nodes)if(n.Text=="Jornalismo")tree.SelectedNode=n;wait=10;stage++;break;
    case 5:check(Pick(list,"VT MATERIA 01"),"materiais da pasta na lista");stage++;break;
    case 6:if(!player.Ready)return;check(edit.Enabled&&Math.Abs(player.Total-56)<.2,"master clip aberto no player");player.Go(12);wait=25;stage++;break;
    case 7:check(list.Columns[0].Text.Contains("▲"),"ordem visível no cabeçalho");player.MarkIn();player.Go(20);player.MarkOut();player.Go(14);wait=25;stage++;break;
    case 8:check(Math.Abs(player.From-12)<.05&&Math.Abs(player.To-20)<.1,"entrada e saída marcadas");Shot(form,Path.Combine(output,"1-material.png"));player.Toggle();stage++;break;
    case 9:if(!player.Playing||player.Position<16)return;check(true,"reproduzindo a mídia da ISIS");Shot(form,Path.Combine(output,"2-tocando.png"));modes.SelectedIndex=0;check(!player.Playing,"trocar de aba pausa");modes.SelectedIndex=2;view.ExportTo(file);stage++;break;
    case 10:if(view.Busy)return;check(File.Exists(file)&&tasks.Rows[0].Badge=="Concluída","trecho exportado: "+tasks.Rows[0].Badge+" "+tasks.Rows[0].Note);
     if(player.Playing)player.Toggle();player.Go(20);player.Toggle();from=player.Position;wait=5;stage++;break;
    case 11:check(player.Position<from,"depois da saída volta para a entrada");player.Stop();Pick(list,"SEQ SEM MIXDOWN");stage++;break;
    case 12:if(((Label)Field(view,"title")).Text!="SEQ SEM MIXDOWN"||!player.Ready)return;check(((Label)Field(view,"facts")).Text.Contains("3 cortes"),"sequence com cortes aberta");player.Go(30);player.MarkOut();player.Go(40);player.MarkIn();check(Math.Abs(player.From-40)<.05&&player.To==player.Total,"entrada depois da saída libera a saída");player.Whole();player.Go(17);wait=25;stage++;break;
    case 13:{Shot(form,Path.Combine(output,"3-sequence.png"));((TextBox)Field(view,"search")).Text="MATERIA";Call(view,"Search");stage=130;break;}
    case 130:if(!((Label)Field(view,"place")).Text.StartsWith("Busca “"))return;check(list.Items.Count>0&&list.Items.Count<8&&Array.TrueForAll(new List<ListViewItem>(System.Linq.Enumerable.Cast<ListViewItem>(list.Items)).ToArray(),delegate(ListViewItem i){return i.Text.Contains("MATERIA");}),"busca traz só o que foi procurado: "+list.Items.Count);stage=133;wait=5;break;
    case 133:Shot(form,Path.Combine(output,"3b-busca.png"));Call(view,"Back");stage=131;break;
    case 131:if(!((Label)Field(view,"place")).Text.EndsWith("materiais")||((Label)Field(view,"place")).Text.StartsWith("Busca"))return;check(list.Items.Count==8,"volta da busca para a pasta");stage=132;break;
    case 132:{Pick(list,"VT MATERIA 01");List<MmIe.Core.Modelo.Asset> chosen=new List<MmIe.Core.Modelo.Asset>();chosen.Add((MmIe.Core.Modelo.Asset)list.SelectedItems[0].Tag);
     view.TransferTo(chosen,isis,"MMCENTRAL",null,"");check(asked.Count==1&&asked[0].Contains("MMCENTRAL"),"transferência pede confirmação");stage=14;break;}
    case 14:if(view.Busy)return;check(Directory.GetFiles(IsisTransfer.Target(isis,"MMCENTRAL")).Length==5&&tasks.Rows[1].Badge=="Concluída","mídia copiada para a outra ISIS: "+tasks.Rows[1].Note);wait=8;stage++;break;
    case 15:{Shot(form,Path.Combine(output,"4-transferida.png"));IsisDialog d=new IsisDialog(view.Options,1,(InterplaySession)Field(view,"session")){StartPosition=FormStartPosition.Manual,Location=Point.Empty,FormBorderStyle=FormBorderStyle.None,TopMost=true};timer.Stop();d.Show(form);d.Refresh();Application.DoEvents();timer.Start();
     check(!((Control)Field(d,"go")).Enabled,"gravar na outra ISIS começa bloqueado");Shot(d,Path.Combine(output,"5-destino.png"));d.Close();d.Dispose();
     string problem=null;try{Call(view,"SendToEditor");}catch(TargetInvocationException e){problem=e.InnerException.Message;}check(problem!=null&&problem.Contains("AirSpeed"),"sem AirSpeed aberto explica o que falta");
     Call(form,"Connect",new Profile{Name="AirSpeed Estúdio A",Host="127.0.0.1",Port=1,ApiPort=2,User="anonymous",FtpPath="/",RefreshEnabled=false,ThumbnailDecoder=tool});modes.SelectedIndex=2;wait=20;stage++;break;}
    case 16:if(!player.Ready)return;check(((Label)Field(view,"title")).Text=="VT MATERIA 01","clipe reaberto");edit.PerformClick();check(modes.SelectedIndex==1,"foi para o AirSpeed");wait=40;stage++;break;
    case 17:{ServerView sv=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];TimelineView t=(TimelineView)Field(sv,"timeline");check(t.Clips.Count==1&&((TextBox)Field(sv,"clipName")).Text=="VT MATERIA 01"&&((TextBox)Field(sv,"videoId")).Text!="","material no Montar e Publicar com nome e MOS "+((TextBox)Field(sv,"videoId")).Text);
     Shot(form,Path.Combine(output,"6-montar.png"));modes.SelectedIndex=2;connect.PerformClick();check(connect.Text=="Conectar"&&list.Items.Count==0,"desconectado");
     foreach(string x in Directory.GetFiles(IsisTransfer.DirectoryPath,"*.xml"))if(File.ReadAllText(x).Contains(isis))File.Delete(x);
     timer.Stop();Directory.Delete(root,true);Console.WriteLine("UI Interplay: aprovado");Quit.Now(0);break;}
   }
  }catch(Exception e){timer.Stop();Console.Error.WriteLine(e);try{Shot(form,Path.Combine(output,"erro.png"));Directory.Delete(root,true);}catch(Exception){}Quit.Now(1);}};
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
}
