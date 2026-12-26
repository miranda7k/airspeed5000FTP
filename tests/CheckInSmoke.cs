using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using AirSpeed;
using MmIe.Core.Interplay;

// From the clip list of a copied card to the Interplay, in the real window. checkin <ffmpeg> <video> <folder for screenshots>
class CheckInSmoke {
 static object Field(object o,string n){return o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 static object Call(object o,string n,params object[] a){return o.GetType().GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,a);}
 static void Shot(Form form,string file){form.Refresh();using(Bitmap b=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(Graphics g=Graphics.FromImage(b))g.CopyFromScreen(form.PointToScreen(Point.Empty),Point.Empty,b.Size);b.Save(file);}}
 public static void Run(string tool,string clip,string output){
  NativeCheckIn.IndexerDelay=0;
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Directory.CreateDirectory(output);
  string root=Path.Combine(Path.GetTempPath(),"checkin-ui-"+Guid.NewGuid().ToString("N")),card=Path.Combine(root,"CARTAO_A"),clips=Path.Combine(card,"PRIVATE","M4ROOT","CLIP"),isis=Path.Combine(root,"ISIS"),copy=Path.Combine(root,"COPIA");
  Directory.CreateDirectory(clips);Directory.CreateDirectory(isis);Directory.CreateDirectory(copy);for(int i=1;i<4;i++)File.Copy(clip,Path.Combine(clips,"C000"+i+".MP4"));
  FakeInterplayServer server=new FakeInterplayServer(21235){Sounds=NativeCheckIn.Sounds};MainForm form=new MainForm{StartPosition=FormStartPosition.Manual,Location=Point.Empty,ClientSize=new Size(1240,790),FormBorderStyle=FormBorderStyle.None};
  ((Settings)Field(form,"settings")).Profiles.Clear();InterplayView view=((InterplayHub)Field(form,"interplay")).Current;view.Remember=false;view.Decoder=delegate{return tool;};view.Options=new InterplaySettings{Servers=InterplayServer.Parse("Jornalismo; localhost:21235"),CheckInRoot=isis};view.ShowServers();
  IngestView ingest=(IngestView)Field(form,"ingest");ingest.AutoDetect=false;ingest.Confirm=delegate{return true;};CheckInPanel panel=ingest.CheckIns;panel.Settings.Presets.Clear();panel.Settings.Preset="";ingest.Presets.Reload();panel.OnlineSeconds=8;List<string> asked=new List<string>();panel.Confirm=delegate(string t){asked.Add(t);return true;};
  RowList cards=(RowList)Field(ingest,"cards"),targets=(RowList)Field(ingest,"targets"),rows=(RowList)Field(panel,"rows");ListView list=(ListView)Field(ingest,"clips");FlatButton send=(FlatButton)Field(ingest,"send"),verify=(FlatButton)Field(panel,"verify"),repeat=(FlatButton)Field(panel,"repeat");
  targets.Rows.Clear();Call(ingest,"AddTarget",copy);TabControl lower=(TabControl)Field(ingest,"lower");
  CheckInDialog d=null;string note="";List<CheckInClip> chosen=null;string bin=null;object kept=null;int stage=0,wait=0;DateTime end=DateTime.UtcNow.AddSeconds(150);Timer timer=new Timer{Interval=60};
  Action<bool,string> check=delegate(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("ok "+what);};
  timer.Tick+=delegate{try{
   if(DateTime.UtcNow>end)throw new Exception("Tempo esgotado na etapa "+stage);
   if(wait>0){wait--;return;}
   switch(stage){
    case 0:rows.Rows.Clear();check(!send.Enabled,"sem clipes não há check-in");ingest.AddFolder(card);stage++;break;
    case 1:if(list.Items.Count<3)return;chosen=ingest.ToCheckIn(out note);check(send.Enabled&&chosen.Count==3&&note!=""&&chosen[0].Path.StartsWith(card),"antes da cópia lê do cartão e avisa");cards.Rows[0].Checked=true;ingest.Start();stage++;break;
    case 2:if(ingest.Busy)return;list.Items[0].Selected=list.Items[1].Selected=true;chosen=ingest.ToCheckIn(out note);check(chosen.Count==2&&note==""&&chosen[0].Path.StartsWith(copy)&&chosen[0].Name=="C0001","depois da cópia usa a cópia verificada: "+chosen.Count+" "+chosen[0].Path+" "+chosen[0].Name+" "+note);wait=10;stage++;break;
    case 3:Shot(form,Path.Combine(output,"1-clipes.png"));d=new CheckInDialog(view,chosen,new List<InterplaySession>(),note,((CheckInPanel)panel).Settings){StartPosition=FormStartPosition.Manual,Location=Point.Empty,FormBorderStyle=FormBorderStyle.None,TopMost=true};d.Show(form);wait=10;stage++;break;
    case 4:check(!((Control)Field(d,"go")).Enabled,"começa bloqueado");Shot(d,Path.Combine(output,"2-entrar.png"));((TextBox)Field(d,"user")).Text="teste";((TextBox)Field(d,"password")).Text="errada";((FlatButton)Field(d,"enter")).PerformClick();stage=40;break;
    case 40:if(!((Control)Field(d,"enter")).Enabled)return;check(d.Session==null&&((Label)Field(d,"state")).Text!=""&&((TextBox)Field(d,"password")).Text=="","senha errada recusada: "+((Label)Field(d,"state")).Text);((TextBox)Field(d,"password")).Text="teste";((FlatButton)Field(d,"enter")).PerformClick();stage=5;break;
    case 5:if(d.Session==null)return;check(((Label)Field(d,"state")).Text=="","conectado");((TextBox)Field(d,"name")).Text="VENDAS DE DROGAS";((TextBox)Field(d,"mos")).Text="787879";stage++;break;
    case 6:{TreeView t=(TreeView)Field(d,"bins");if(t.Nodes.Count==0||t.Nodes[0].Nodes.Count==0||(t.Nodes[0].Nodes[0].Tag as string)=="reading"||t.Nodes[0].Nodes[0].Tag==null)return;foreach(TreeNode n in t.Nodes[0].Nodes)if(n.Text=="Projects")n.Expand();wait=12;stage++;break;}
    case 7:((CheckBox)Field(d,"allow")).Checked=true;check(!((Control)Field(d,"go")).Enabled,"sem pasta do Interplay continua bloqueado");bin=d.Session.Client.Caminho("Projects/Jornalismo");{TreeView t=(TreeView)Field(d,"bins");foreach(TreeNode p in t.Nodes[0].Nodes)if(p.Text=="Projects")foreach(TreeNode n in p.Nodes)if(n.Text=="Jornalismo")t.SelectedNode=n;}d.Pick(bin);wait=8;stage++;break;
    case 8:check(((Control)Field(d,"go")).Enabled&&chosen[0].Name=="VENDAS DE DROGAS"&&chosen[0].Mos=="787879"&&chosen[1].Name=="C0002","pronto para enviar, com nome e MOS");d.Presets.AskName=delegate{return " Jornal  da noite ";};((FlatButton)Field(d.Presets,"save")).PerformClick();{IngestPreset p=d.Presets.Current;check(p!=null&&p.Name=="Jornal da noite"&&p.Bin==bin&&p.Folder=="MMCentral"&&p.Root==isis&&!((CheckBox)Field(d,"allow")).Checked,"preset guarda o destino e a autorização é pedida de novo");}((CheckBox)Field(d,"allow")).Checked=true;wait=12;stage=80;break;
    case 80:check(d.Bin==bin&&((Control)Field(d,"go")).Enabled,"o preset preenche o destino");Shot(d,Path.Combine(output,"3-destino.png"));
     ((TextBox)Field(d,"folder")).Text="TROCADA";((ComboBox)Field(d.Presets,"list")).SelectedIndex=0;((ComboBox)Field(d.Presets,"list")).SelectedIndex=1;check(d.Folder=="MMCentral"&&d.Bin==bin&&!((Control)Field(d,"go")).Enabled,"escolher o preset volta ao destino dele, sem autorizar sozinho");
     Call(ingest,"FromCheckIn");{IngestPreset p=ingest.Presets.Current;check(p!=null&&p.Destinations.Count==1&&p.Destinations[0]==copy&&((Label)Field(ingest,"plan")).Text.Contains("Projects/Jornalismo"),"a aba Ingest completa o preset: "+((Label)Field(ingest,"plan")).Text);}
     ((TextBox)Field(d,"folder")).Text="OUTRA";check(!((Control)Field(d,"go")).Enabled,"mudar o destino pede nova autorização");((TextBox)Field(d,"folder")).Text="MMCENTRAL";
     ((TextBox)Field(d,"root")).Text=isis+"\\Avid MediaFiles\\MXF\\MMCentral";check(d.Root==isis&&d.Folder=="MMCentral"&&((Label)Field(d,"full")).Text.EndsWith("MXF\\MMCentral"),"caminho inteiro colado mostra a pasta exata");
     {InterplaySession s=d.Session;d.Close();d.Dispose();Func<int> now=delegate{return rows.Rows.FindAll(delegate(RowEntry x){return ((CheckInPanel.Job)x.Tag).Running;}).Count;};
      panel.Settings.Together=1;panel.Enqueue(chosen,IsisTransfer.Target(isis,"MMCENTRAL"),s,bin);ComboBox many=(ComboBox)Field(panel,"together");check(now()==1&&many.SelectedIndex==0,"um por vez quando pedido");many.SelectedIndex=3;check(now()==2&&panel.Settings.Together==4,"quatro por vez começa o seguinte na hora");}check(lower.SelectedIndex==2&&panel.Busy&&rows.Rows.Count==2,"fila aparece na aba de check-in");wait=14;stage=9;break;
    case 9:Shot(form,Path.Combine(output,"4-convertendo.png"));stage++;break;
    case 10:if(panel.Busy)return;check(rows.Rows[0].Badge=="Online"&&rows.Rows[1].Badge=="Online"&&server.CheckIns==2,"dois clipes online: "+rows.Rows[0].Note);
     server.Refuse="OTHER ERROR";panel.Enqueue(new List<CheckInClip>{CheckInPanel.Clip(clip)},IsisTransfer.Target(isis,"MMCENTRAL"),(InterplaySession)new InterplaySession{Client=((CheckInPanel.Job)rows.Rows[0].Tag).Client,Server=view.Options.Servers[0]},bin);stage++;break;
    case 11:if(panel.Busy)return;server.Refuse=null;rows.Selected=rows.Rows[2];check(rows.Rows[2].Badge=="Recusado"&&rows.Rows[2].Note.Contains("detalhe do servidor")&&repeat.Enabled&&!verify.Enabled,"recusa mostra o motivo e libera repetir");wait=6;stage++;break;
    case 12:Shot(form,Path.Combine(output,"5-recusado.png"));
     // As after closing and opening the program: the refused clip comes back and is sent through the connection that is open now.
     {InterplayClient connected=((CheckInPanel.Job)rows.Rows[2].Tag).Client;rows.Rows.RemoveAt(2);panel.Restore();rows.Rows.RemoveAll(delegate(RowEntry x){return !((CheckInPanel.Job)x.Tag).Record.Target.StartsWith(root);});rows.Selected=null;
     check(rows.Rows.Count==3&&rows.Rows[2].Badge=="Recusado"&&rows.Rows[2].Note.Contains("detalhe do servidor")&&((CheckInPanel.Job)rows.Rows[2].Tag).Client==null,"recusado volta depois de reabrir");rows.Selected=rows.Rows[2];check(repeat.Enabled&&!verify.Enabled,"e pode ser repetido");
     ((List<InterplaySession>)Field(panel,"own")).Add(new InterplaySession{Client=connected,Server=view.Options.Servers[0]});}
     repeat.PerformClick();check(asked.Count==1,"repetir pede confirmação");server.Drop=false;stage++;break;
    case 13:if(panel.Busy)return;check(rows.Rows[2].Badge=="Online"&&server.CheckIns==4,"repetido com sucesso");server.Drop=true;panel.Enqueue(new List<CheckInClip>{CheckInPanel.Clip(clip)},IsisTransfer.Target(isis,"MMCENTRAL"),new InterplaySession{Client=((CheckInPanel.Job)rows.Rows[0].Tag).Client,Server=view.Options.Servers[0]},bin);stage++;break;
    case 14:if(panel.Busy)return;server.Drop=false;rows.Selected=rows.Rows[3];check(rows.Rows[3].Badge=="Sem confirmação"&&verify.Enabled&&!repeat.Enabled,"resposta perdida só libera verificar");verify.PerformClick();stage++;break;
    case 15:if(panel.Busy)return;check(server.CheckIns==5&&rows.Rows[3].Badge=="Sem confirmação","verificar não envia de novo: "+rows.Rows[3].Note);
     {InterplayClient live=((CheckInPanel.Job)rows.Rows[0].Tag).Client;System.Reflection.FieldInfo open=view.GetType().GetField("session",BindingFlags.NonPublic|BindingFlags.Instance);object before=open.GetValue(view);open.SetValue(view,new InterplaySession{Client=live,Server=view.Options.Servers[0]});
     MmIe.Core.Modelo.Asset one=null;foreach(MmIe.Core.Modelo.Asset x in live.ListarPasta(bin))if(x.Tipo==MmIe.Core.Modelo.TipoAsset.MasterClip)one=x;view.SaveAafTo(one,Path.Combine(root,"modelo.aaf"),delegate(Exception x){if(x!=null)throw x;note="salvo";});open.SetValue(view,before);}
     wait=6;stage=150;break;
    case 150:if(note!="salvo")return;check(Convert.ToBase64String(File.ReadAllBytes(Path.Combine(root,"modelo.aaf")))==Convert.ToBase64String(server.Aaf)&&server.CheckIns==5,"AAF do Interplay salvo inteiro, só com leitura");stage=16;break;
    case 16:Shot(form,Path.Combine(output,"6-resultado.png"));form.ClientSize=new Size(1024,700);wait=8;stage=160;break;
    case 160:Shot(form,Path.Combine(output,"7-pequena.png"));{Control many=(Control)Field(panel,"together");check(many.Right<=many.Parent.Width&&many.Bottom<=many.Parent.Height,"tudo aparece na janela pequena");}form.ClientSize=new Size(1240,790);
     // One material to another ISIS, registered there: the server plays both sides.
     {InterplayClient live=((CheckInPanel.Job)rows.Rows[0].Tag).Client;string other=Path.Combine(root,"ISIS B");Directory.CreateDirectory(other);view.Options.Paths=FakeInterplay.Media(tool,Path.Combine(root,"origem"));view.Confirm=delegate{return true;};
     System.Reflection.FieldInfo open=view.GetType().GetField("session",BindingFlags.NonPublic|BindingFlags.Instance);kept=open.GetValue(view);InterplaySession s=new InterplaySession{Client=live,Server=view.Options.Servers[0]};open.SetValue(view,s);
     view.TransferTo(new List<MmIe.Core.Modelo.Asset>{FakeInterplay.Named(live,"VT MATERIA 01")},other,"MMCENTRAL",s,bin);((TabControl)Field(form,"modes")).SelectedIndex=2;}stage=161;break;
    case 161:if(view.Busy)return;{RowEntry x=((RowList)Field(view,"tasks")).Rows[0];check(x.Badge=="Concluída"&&x.Mark==RowMark.Done&&x.Step==5&&x.Note.StartsWith("Online no destino")&&server.CheckIns==6,"transferência entre ISIS registrada e online: "+x.Badge+" "+x.Note);}wait=10;stage=162;break;
    case 162:Shot(form,Path.Combine(output,"8-outra-isis.png"));view.GetType().GetField("session",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,kept);Call(panel,"Remove",rows.Rows[3]);panel.Restore();check(rows.Rows.FindAll(delegate(RowEntry x){return ((CheckInPanel.Job)x.Tag).Record.Target.StartsWith(root);}).Count==3,"tirado da lista não volta");check(CheckInPanel.Previous().ContainsKey(CheckInPanel.Key(chosen[0].Path,chosen[0].Bytes)),"clipe já enviado é reconhecido");
     foreach(string x in Directory.GetFiles(IsisTransfer.DirectoryPath,"*.xml"))if(File.ReadAllText(x).Contains(root)){File.Delete(x);File.Delete(Path.ChangeExtension(x,".aaf"));}
     panel.Settings.Presets.Clear();panel.Settings.Preset="";IngestStore.Save(panel.Settings);timer.Stop();server.Dispose();Directory.Delete(root,true);Console.WriteLine("UI check-in: aprovado");Quit.Now(0);break;
   }
  }catch(Exception e){timer.Stop();Console.Error.WriteLine(e);try{Shot(d!=null&&!d.IsDisposed?(Form)d:form,Path.Combine(output,"erro.png"));Directory.Delete(root,true);}catch(Exception){}Quit.Now(1);}};
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
}
