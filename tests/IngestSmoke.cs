using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using AirSpeed;
// Whole path in the real window: insert card, copy to two disks, verify, send to Interplay, history.
// Uses temporary folders and tests/fixtures/server.py. Saves a picture of each stage.
class IngestSmoke {
 static object Field(object o,string n){return o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 static object Call(object o,string n,params object[] a){return o.GetType().GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,a);}
 static void Shot(Form form,string file){form.Refresh();using(Bitmap b=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(Graphics g=Graphics.FromImage(b))g.CopyFromScreen(form.PointToScreen(Point.Empty),Point.Empty,b.Size);b.Save(file);}Console.WriteLine("Captura: "+file);}
 static void Raise(Control c,string method,MouseEventArgs e){typeof(Control).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c,new object[]{e});}
 public static void Run(string tool,string clip,string output){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Directory.CreateDirectory(output);
  string root=Path.Combine(Path.GetTempPath(),"ingest-ui-"+Guid.NewGuid().ToString("N")),card=Path.Combine(root,"CARTAO_A"),clips=Path.Combine(card,"PRIVATE","M4ROOT","CLIP");
  Directory.CreateDirectory(clips);foreach(string d in new string[]{"RAID_JORNALISMO","BACKUP_USB"})Directory.CreateDirectory(Path.Combine(root,d));
  File.Copy(clip,Path.Combine(clips,"C0001.MP4"));File.Copy(clip,Path.Combine(clips,"C0002.MP4"));
  byte[] block=new byte[1<<20];new Random(5).NextBytes(block);using(FileStream f=File.Create(Path.Combine(clips,"C0003.MP4")))for(int i=0;i<700;i++){block[0]=(byte)i;f.Write(block,0,block.Length);}
  MainForm form=new MainForm{StartPosition=FormStartPosition.Manual,Location=Point.Empty,ClientSize=new Size(1240,790),FormBorderStyle=FormBorderStyle.None};
  Settings settings=(Settings)Field(form,"settings");settings.Profiles.Clear();
  Profile server=new Profile{Name="AirSpeed Estúdio A",Host="127.0.0.1",Port=21210,ApiPort=59461,User="anonymous",FtpPath="/",InterplayFolder="/pasta/interplay",ReadOnly=false,RefreshEnabled=false,ThumbnailDecoder=tool};settings.Profiles.Add(server);
  IngestView view=(IngestView)Field(form,"ingest");view.AutoDetect=false;view.ReloadServers();List<string> asked=new List<string>();view.Confirm=delegate(string t){asked.Add(t);return true;};
  RowList cards=(RowList)Field(view,"cards"),targets=(RowList)Field(view,"targets");ListView list=(ListView)Field(view,"clips");FlatButton start=(FlatButton)Field(view,"start"),pause=(FlatButton)Field(view,"pause");
  targets.Rows.Clear();foreach(string d in new string[]{"RAID_JORNALISMO","BACKUP_USB"})Call(view,"AddTarget",Path.Combine(root,d));((TextBox)Field(view,"operatorName")).Text="João Lima";
  int stage=0,wait=0;DateTime end=DateTime.UtcNow.AddSeconds(150);Timer timer=new Timer{Interval=60};
  Action<bool,string> check=delegate(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("ok "+what);};
  timer.Tick+=delegate{try{
   if(DateTime.UtcNow>end)throw new Exception("Tempo esgotado na etapa "+stage+": "+((Label)Field(view,"headline")).Text+" / "+((Label)Field(view,"detail")).Text);
   if(wait>0){wait--;return;}
   switch(stage){
    case 0:view.AddFolder(card);stage++;break;
    case 1:if(list.Items.Count<3)return;check(cards.Rows[0].Checked&&start.Enabled,"cartão lido e marcado sozinho");Raise(start,"OnMouseEnter",null);wait=12;stage++;break;
    case 2:Shot(form,Path.Combine(output,"1-pronto.png"));start.PerformClick();check(view.Busy,"ingest em andamento");wait=5;stage++;break;
    case 3:if(((IngestJob)Field(view,"current"))==null)throw new Exception("terminou antes da captura");pause.PerformClick();wait=12;stage++;break;
    case 4:check(pause.Text=="Continuar","pausa vira continuar");Shot(form,Path.Combine(output,"2-copiando.png"));pause.PerformClick();stage++;break;
    case 5:if(view.Busy)return;check(cards.Rows[0].Badge=="Verificado","cartão verificado: "+cards.Rows[0].Badge+" "+cards.Rows[0].Note);
     Call(view,"Toggle",list.Items[0].Tag);Call(view,"Toggle",list.Items[1].Tag);object one=list.Items[0].Tag,two=list.Items[1].Tag;one.GetType().GetField("VideoId").SetValue(one,"AUTO_UI_1");two.GetType().GetField("VideoId").SetValue(two,"AUTO_UI_2");Call(view,"ShowClips");wait=8;stage++;break;
    case 6:Shot(form,Path.Combine(output,"3-verificado.png"));((FlatButton)Field(view,"send")).PerformClick();check(asked.Count==1&&asked[0].Contains("127.0.0.1/pasta/interplay"),"confirma destino antes de enviar");wait=22;stage++;break;
    case 7:Shot(form,Path.Combine(output,"4-enviando.png"));stage++;break;
    case 8:if(view.Busy)return;check(list.Items[0].SubItems[4].Text.Contains("concluída")&&list.Items[1].SubItems[4].Text.Contains("concluída"),"dois clipes no Interplay: "+list.Items[0].SubItems[4].Text);wait=8;stage++;break;
    case 9:Shot(form,Path.Combine(output,"5-interplay.png"));((TabControl)list.Parent.Parent.Parent).SelectedIndex=1;view.AddFolder(card+Path.DirectorySeparatorChar);wait=10;stage++;break;
    case 10:check(((ListView)Field(view,"history")).Items.Count>0,"histórico gravado");Shot(form,Path.Combine(output,"6-historico.png"));
     Call(form,"Connect",server);wait=30;stage++;break;
    case 11:{ServerView sv=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];if(sv.Busy)return;
     foreach(string n in new string[]{"entrevista_01.mxf","cabeca_jornal.mxf"})Call(sv,"AddJob",new TransferJob{Local=Path.Combine(root,n),Remote="/x"+n});
     List<TransferJob> jobs=(List<TransferJob>)Field(sv,"pending");Call(sv,"TogglePause",jobs[0]);Call(sv,"TogglePause",jobs[1]);Call(sv,"Hover",((TransferJob)jobs[0]).Row,9);
     Raise((Control)Field(sv,"send"),"OnMouseEnter",null);wait=10;stage++;break;}
    case 12:Shot(form,Path.Combine(output,"7-servidores.png"));{ServerView sv=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];foreach(TransferJob j in new List<TransferJob>((List<TransferJob>)Field(sv,"pending")))Call(sv,"RemoveJob",j);}
     Directory.Delete(root,true);Console.WriteLine("UI ingest: aprovado");Environment.Exit(0);break;
   }
  }catch(Exception e){timer.Stop();Console.Error.WriteLine(e);try{Shot(form,Path.Combine(output,"erro.png"));}catch(Exception){}Environment.Exit(1);}};
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
}
