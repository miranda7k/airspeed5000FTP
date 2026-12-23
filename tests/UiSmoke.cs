using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using AirSpeed;
// Runs in a dedicated process. Uses synthetic localhost fixtures, never real servers.
// Hides every window before ending the process: Environment.Exit still lets a visible window paint while the runtime is being torn down.
static class Quit {public static void Now(int code){foreach(System.Windows.Forms.Form f in new System.Collections.ArrayList(System.Windows.Forms.Application.OpenForms))f.Hide();System.Environment.Exit(code);}}
class UiSmoke {
 static void Publish(string tool,string path){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,FtpPath="/",RefreshEnabled=false,ThumbnailDecoder=tool};
  Form form=new Form{Width=1100,Height=780};
  ServerView view=new ServerView(profile,delegate{}){Dock=DockStyle.Fill};
  form.Controls.Add(view);
  TabControl tabs=(TabControl)view.Controls[0];tabs.SelectedIndex=2;
  int confirmations=0;
  TransferControl token=new TransferControl();
  HashSet<string> previous=PublicationCheck.Find(profile,"VIDEO0_88",token,DateTime.UtcNow.AddSeconds(30));
  if(!previous.Contains("0_88"))throw new Exception("ID preexistente não detectado");
  RenderJob duplicate=new RenderJob{Profile=PublishFiles.LoadProfile(profile),VideoId="VIDEO0_88"};
  duplicate.Profile.TimeoutSeconds=4;duplicate.Profile.RetrySeconds=1;
  bool timedOut=false;
  try{PublicationCheck.Wait(profile,duplicate,previous,token);}catch(TimeoutException){timedOut=true;}
  if(!timedOut)throw new Exception("ID antigo foi aceito como novo");
  view.ConfirmPublication=delegate(string text){
   if(text.Contains("substituição caso")){
    if(!text.Contains("/SYNTH01.mxf")||!text.Contains("127.0.0.1:21210"))throw new Exception("Destino incorreto");
    confirmations++;
   }
   return true;
  };
  view.AddClip(new FfmpegRenderer(tool).Source(path,new TransferControl()));
  ((TextBox)Field(view,"videoId")).Text="SYNTH01";
  bool blocked=false;
  try{Call(view,"BeginPublication");}catch(TargetInvocationException ex){blocked=ex.InnerException is InvalidOperationException;}
  if(!blocked)throw new Exception("Somente leitura ignorado");
  profile.ReadOnly=false;
  Timer timer=new Timer{Interval=250};DateTime deadline=DateTime.UtcNow.AddSeconds(90);
  timer.Tick+=delegate{
   string result=((Label)Field(view,"publishStatus")).Text;
   if(DateTime.UtcNow>deadline){Console.Error.WriteLine("Timeout: "+result);Quit.Now(1);}
   if((bool)Field(view,"publishing"))return;
   Console.WriteLine(result);
   Quit.Now(confirmations==1&&result.Contains("0_9901")&&File.ReadAllText(PublishFiles.Local(profile,".log")).Contains("SYNTH01")?0:1);
  };
  form.Shown+=delegate{Call(view,"BeginPublication");timer.Start();};Application.Run(form);
 }
 // Renders the publish tab with real clips and saves a PNG, to review layout and drawing.
 static void Screenshot(string tool,string output,string[] paths){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,FtpPath="/active/clips",RefreshEnabled=false,ThumbnailDecoder=tool,Name="AirSpeed Estúdio A"};
  Form form=new Form{ClientSize=new System.Drawing.Size(1280,820),Text="SBT • MM Central",Font=new System.Drawing.Font("Segoe UI",9),StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(0,0),FormBorderStyle=FormBorderStyle.None};
  ServerView view=new ServerView(profile,delegate{}){Dock=DockStyle.Fill};
  form.Controls.Add(view);Theme.Apply(form);
  TabControl tabs=(TabControl)view.Controls[0];tabs.SelectedIndex=2;
  ((TextBox)Field(view,"videoId")).Text="787879";((TextBox)Field(view,"clipName")).Text="VENDAS DE DROGAS";((TabControl)Field(view,"panels")).SelectedIndex=Environment.GetEnvironmentVariable("SHOT_PANEL")=="frame"?1:0;
  TimelineView timeline=(TimelineView)Field(view,"timeline");
  Timer timer=new Timer{Interval=200};int ticks=0;
  timer.Tick+=delegate{
   ticks++;
   if(ticks==2){FfmpegRenderer r=new FfmpegRenderer(tool);foreach(string p in paths){SourceMedia m=r.Source(p,new TransferControl());view.AddClip(m);}
    if(timeline.Clips.Count>2){timeline.Clips[2].Media.In=1;timeline.Clips[2].Media.Out=4;timeline.Commit(true);}timeline.Selected=1;if(Environment.GetEnvironmentVariable("SHOT_PANEL")=="frame"){((Slider)Field(view,"zoom")).Value=140;((Slider)Field(view,"panX")).Value=35;Call(view,"ReadFrame");}}
   if(ticks==25){timeline.Playhead=timeline.StartOf(1)+1.4;Call(view,"SeekProgram",timeline.Playhead);}
   if(ticks==32&&Environment.GetEnvironmentVariable("SHOT_PLAY")=="1")Call(view,"TogglePlay");
   if(ticks==45){
    System.Drawing.Point origin=form.PointToScreen(System.Drawing.Point.Empty);
    using(System.Drawing.Bitmap shot=new System.Drawing.Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(System.Drawing.Graphics g=System.Drawing.Graphics.FromImage(shot))g.CopyFromScreen(origin,System.Drawing.Point.Empty,shot.Size);shot.Save(output);}
    Console.WriteLine("Captura: "+output+" • "+timeline.Clips.Count+" clipes");Quit.Now(0);
   }
  };
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
 static object Field(object owner,string name){return owner.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);}
 static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,args);}
 [STAThread]static void Main(string[] args){if(args.Length==4&&args[0]=="checkin"){CheckInSmoke.Run(args[1],args[2],args[3]);return;}if(args.Length==3&&args[0]=="interplay"){InterplaySmoke.Run(args[1],args[2]);return;}if(args.Length==4&&args[0]=="ingest"){IngestSmoke.Run(args[1],args[2],args[3]);return;}if(args.Length==3&&args[0]=="publish"){Publish(args[1],args[2]);return;}if(args.Length>3&&args[0]=="screenshot"){string[] files=new string[args.Length-3];Array.Copy(args,3,files,0,files.Length);Screenshot(args[1],args[2],files);return;}if(args.Length==3&&args[0]=="thumbnail"){ThumbnailSmoke.Run(args[1],args[2]);return;}if(args.Length>0&&args[0]=="queue"){QueueSmoke.Run();return;}if(args.Length>0&&args[0]=="clip-info"){ClipInfoAutomationSmoke.Run();return;}if(args.Length>0&&args[0]=="automation-recovery"){AutomationRecoverySmoke.Run();return;}if(args.Length>0&&args[0]=="auth"){AuthSmoke.Run();return;}if(args.Length>0&&args[0]=="live"){LiveSmoke.Run();return;}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();TabControl tabs=(TabControl)Field(form,"tabs");bool integration=args.Length>0;bool preview=args.Length>0&&args[0]=="preview";int stage=0;string autoSavedPath=null;string autoFolder=Path.Combine(Path.GetTempPath(),"airspeed-auto-ui-"+Guid.NewGuid());TransferJob job=null,bad=null,after=null,conflict=null;DateTime deadline=DateTime.UtcNow.AddSeconds(preview?300:60);
  if(integration)for(int i=0;i<2;i++){Profile profile=new Profile();profile.Name="Fixture "+i;profile.Host="127.0.0.1";profile.Port=21210;profile.ApiPort=59452;profile.User="anonymous";profile.FtpPath="/";Call(form,"Connect",profile);}if(integration)tabs.SelectedIndex=0;
  Timer timer=new Timer();timer.Interval=100;timer.Tick+=delegate{try{
   if(DateTime.UtcNow>deadline)throw new Exception("Timeout UI smoke");
   if(!integration){Console.WriteLine("UI smoke: janela principal abriu");Quit.Now(0);}
   if(tabs.TabCount!=2)throw new Exception("Esperadas duas abas");ServerView view=(ServerView)tabs.TabPages[0].Controls[0];if(view.Busy)return;
   if(job==null){ListView list=(ListView)Field(view,"files");bool metadata=false;foreach(ListViewItem item in list.Items)if(((ClipRow)item.Tag).Clip!=null){item.Selected=true;metadata=true;break;}if(!metadata)throw new Exception("Sem metadados da fixture");bool correctName=false;foreach(ListViewItem item in list.Items){ClipRow data=(ClipRow)item.Tag;if(data.File!=null&&data.File.Name=="0_88.mxf")correctName=item.SubItems[0].Text=="Jornal da noite 0_88"&&item.SubItems[1].Text=="VIDEO0_88"&&item.SubItems[4].Text=="MXF · IMX-50";}if(!correctName)throw new Exception("Nome/ID/tipo incorretos quando GetClipList falha");job=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf"),Expected=500000};bad=new TransferJob{Remote="/missing.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf")};after=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf")};conflict=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf")};File.WriteAllText(conflict.Local,"preservar");Call(view,"AddJob",job);Call(view,"AddJob",bad);Call(view,"AddJob",conflict);Call(view,"AddJob",after);Call(view,"NextJob");return;}
   if(job.Row.SubItems[2].Text!="Concluído"||job.Percent!=100||job.Bytes!=1048576||job.Seconds<=0)throw new Exception("Monitor de transferência não concluiu corretamente");
   ServerView other=(ServerView)tabs.TabPages[1].Controls[0];if(other.Busy)return;if(((ListView)Field(other,"files")).Items.Count<2)throw new Exception("Segunda aba sem listagem");if(((ListView)Field(view,"details")).Items.Count<5)throw new Exception("Painel de detalhes não preencheu");if(!bad.Row.SubItems[2].Text.StartsWith("Falhou:")||File.Exists(bad.Local)||after.Row.SubItems[2].Text!="Concluído"||after.Bytes!=1048576)throw new Exception("Fila não se recuperou da falha ou total desconhecido");if(!conflict.Row.SubItems[2].Text.StartsWith("Falhou:")||File.ReadAllText(conflict.Local)!="preservar")throw new Exception("Arquivo local sobrescrito sem autorização");if(stage==0){Directory.CreateDirectory(autoFolder);view.Profile.Rules.Add(new DownloadRule{Label="SH e SD — fixture",Pattern="VIDEO0_88",Destination=autoFolder,Enabled=true,IncludeExisting=true});((CheckBox)Field(view,"monitor")).Checked=true;Call(view,"RefreshAutomation");Call(view,"CheckAutomation");stage=1;return;}
   if(stage==1){if(view.Profile.AutomationHistory.Count==1)autoSavedPath=view.Profile.AutomationHistory[0].Local;if(view.Profile.AutomationHistory.Count!=1||view.Profile.AutomationHistory[0].State!="Concluído"||new FileInfo(autoSavedPath).Length!=1048576||Path.GetFileName(autoSavedPath)!="Jornal da noite 0_88.mxf")throw new Exception("Automação não concluiu download com nome da API");if(other.Profile.AutomationHistory.Count!=0||other.Profile.Rules.Count!=0)throw new Exception("Regras vazaram para outro servidor");Call(view,"CheckAutomation");stage=2;return;}
   if(stage==2){if(view.Profile.AutomationHistory.Count!=1||view.Profile.AutomationHistory[0].Attempts!=1)throw new Exception("Automação repetiu clipe concluído");((CheckBox)Field(view,"monitor")).Checked=false;other.Profile.Rules.Add(new DownloadRule{Pattern="VIDEO0_88",Destination=autoFolder,Enabled=true,IncludeExisting=true});((CheckBox)Field(other,"monitor")).Checked=true;Call(other,"CheckAutomation");stage=3;return;}
   if(stage==3){if(other.Profile.AutomationHistory.Count!=1||other.Profile.AutomationHistory[0].State!="Falhou"||new FileInfo(autoSavedPath).Length!=1048576)throw new Exception("Automação sobrescreveu destino ou ignorou conflito");((CheckBox)Field(other,"monitor")).Checked=false;view.RefreshFiles("/missing-folder",null);stage=4;return;}
   if(stage==4){if((string)Field(view,"current")!="/"||!((ListView)Field(view,"files")).Items.ContainsKey("/0_88.mxf"))throw new Exception("Falha de atualização perdeu pasta/lista anterior");File.Delete(conflict.Local);File.Delete(job.Local);File.Delete(after.Local);Directory.Delete(autoFolder,true);Console.WriteLine("UI smoke: abas, metadados, transferências, automação, deduplicação, isolamento e conflito aprovados");stage=5;if(preview){timer.Stop();return;}Quit.Now(0);}
  }catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);
 }
}
// A slow data transfer must not freeze discovery of newly recorded clips.
class LiveSmoke {
 // Renders the publish tab with real clips and saves a PNG, to review layout and drawing.
 static void Screenshot(string tool,string output,string[] paths){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,FtpPath="/active/clips",RefreshEnabled=false,ThumbnailDecoder=tool,Name="AirSpeed Estúdio A"};
  Form form=new Form{ClientSize=new System.Drawing.Size(1280,820),Text="SBT • MM Central",Font=new System.Drawing.Font("Segoe UI",9),StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(0,0),FormBorderStyle=FormBorderStyle.None};
  ServerView view=new ServerView(profile,delegate{}){Dock=DockStyle.Fill};
  form.Controls.Add(view);Theme.Apply(form);
  TabControl tabs=(TabControl)view.Controls[0];tabs.SelectedIndex=2;
  ((TextBox)Field(view,"videoId")).Text="JN_ENCHENTE_01";
  TimelineView timeline=(TimelineView)Field(view,"timeline");
  Timer timer=new Timer{Interval=200};int ticks=0;
  timer.Tick+=delegate{
   ticks++;
   if(ticks==2){FfmpegRenderer r=new FfmpegRenderer(tool);foreach(string p in paths){SourceMedia m=r.Source(p,new TransferControl());view.AddClip(m);}
    if(timeline.Clips.Count>2){timeline.Clips[2].Media.In=1;timeline.Clips[2].Media.Out=4;timeline.Commit(true);}timeline.Selected=1;}
   if(ticks==25){timeline.Playhead=timeline.StartOf(1)+1.4;Call(view,"SeekProgram",timeline.Playhead);}
   if(ticks==32&&Environment.GetEnvironmentVariable("SHOT_PLAY")=="1")Call(view,"TogglePlay");
   if(ticks==45){
    System.Drawing.Point origin=form.PointToScreen(System.Drawing.Point.Empty);
    using(System.Drawing.Bitmap shot=new System.Drawing.Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(System.Drawing.Graphics g=System.Drawing.Graphics.FromImage(shot))g.CopyFromScreen(origin,System.Drawing.Point.Empty,shot.Size);shot.Save(output);}
    Console.WriteLine("Captura: "+output+" • "+timeline.Clips.Count+" clipes");Quit.Now(0);
   }
  };
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
 static object Field(object owner,string name){return owner.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);}
 static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,args);}
 public static void Run(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();Profile profile=new Profile{Host="127.0.0.1",Port=21216,ApiPort=59451,User="anonymous",FtpPath="/",RefreshEnabled=true,RefreshSeconds=10};Call(form,"Connect",profile);ServerView view=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];TransferJob job=null;bool discovered=false;string upload=Path.Combine(Path.GetTempPath(),"airspeed-live-upload-"+Guid.NewGuid());DateTime deadline=DateTime.UtcNow.AddSeconds(60);Timer timer=new Timer{Interval=100};
  timer.Tick+=delegate{try{if(DateTime.UtcNow>deadline)throw new Exception("Timeout live refresh");ListView list=(ListView)Field(view,"files");
   if(job==null){if(view.Busy)return;foreach(ListViewItem item in list.Items)if(item.Name=="/0_88.mxf")item.Selected=true;File.WriteAllBytes(upload,new byte[]{1,2,3});new FtpClient(new Profile{Host="127.0.0.1",Port=21210,User="anonymous"}).Upload(upload,"/0_777.mxf",new TransferControl());job=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-live-download-"+Guid.NewGuid()+".mxf")};Call(view,"AddJob",job);Call(view,"NextJob");view.GetType().GetField("nextInventory",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,DateTime.MinValue);return;}
   bool ftpNew=false,apiNew=false;foreach(ListViewItem item in list.Items){ClipRow row=(ClipRow)item.Tag;if(row.Clip!=null&&row.Clip.Id=="0_777")ftpNew=row.File!=null&&item.SubItems[5].Text=="Gravando";if(row.Clip!=null&&row.Clip.Id=="0_778")apiNew=row.File==null&&item.SubItems[5].Text.Contains("aguardando FTP");}
   if(ftpNew&&apiNew&&!discovered){if(job.Row.SubItems[2].Text!="Em andamento")throw new Exception("Novos clipes só apareceram depois do download");if(list.SelectedItems.Count!=1||list.SelectedItems[0].Name!="/0_88.mxf")throw new Exception("Atualização perdeu seleção");discovered=true;}
   if(!view.Busy&&job.Row.SubItems[2].Text=="Concluído"){if(!discovered||job.Bytes!=1048576)throw new Exception("Atualização concorrente falhou");File.Delete(upload);File.Delete(job.Local);Console.WriteLine("UI live: clipes FTP/API em gravação apareceram durante download, seleção preservada");Quit.Now(0);}
  }catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);
 }
}
class AuthSmoke {
 public static void Run(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();Profile profile=new Profile{Host="127.0.0.1",Port=21217,User="anonymous",FtpPath="/",RefreshEnabled=true,AutomationEnabled=true};typeof(MainForm).GetMethod("Connect",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(form,new object[]{profile});TabControl tabs=(TabControl)typeof(MainForm).GetField("tabs",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);ServerView view=(ServerView)tabs.TabPages[0].Controls[0];DateTime deadline=DateTime.UtcNow.AddSeconds(10);Timer timer=new Timer{Interval=100};timer.Tick+=delegate{try{if(DateTime.UtcNow>deadline)throw new Exception("Timeout autenticação");if(view.Busy)return;if(profile.RefreshEnabled||profile.AutomationEnabled)throw new Exception("Login recusado não pausou consultas");TextBox log=(TextBox)typeof(ServerView).GetField("log",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(view);if(!log.Text.Contains("530")||!log.Text.Contains("Login recusado"))throw new Exception("Sem diagnóstico de autenticação");Console.WriteLine("UI auth: 530 identificado; consultas e fila pausadas sem repetir login");Quit.Now(0);}catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);}
}
// Combined reproduction of the reported log: MLSD EOF and unrecognized GetClipList.
class AutomationRecoverySmoke {
 // Renders the publish tab with real clips and saves a PNG, to review layout and drawing.
 static void Screenshot(string tool,string output,string[] paths){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,FtpPath="/active/clips",RefreshEnabled=false,ThumbnailDecoder=tool,Name="AirSpeed Estúdio A"};
  Form form=new Form{ClientSize=new System.Drawing.Size(1280,820),Text="SBT • MM Central",Font=new System.Drawing.Font("Segoe UI",9),StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(0,0),FormBorderStyle=FormBorderStyle.None};
  ServerView view=new ServerView(profile,delegate{}){Dock=DockStyle.Fill};
  form.Controls.Add(view);Theme.Apply(form);
  TabControl tabs=(TabControl)view.Controls[0];tabs.SelectedIndex=2;
  ((TextBox)Field(view,"videoId")).Text="JN_ENCHENTE_01";
  TimelineView timeline=(TimelineView)Field(view,"timeline");
  Timer timer=new Timer{Interval=200};int ticks=0;
  timer.Tick+=delegate{
   ticks++;
   if(ticks==2){FfmpegRenderer r=new FfmpegRenderer(tool);foreach(string p in paths){SourceMedia m=r.Source(p,new TransferControl());view.AddClip(m);}
    if(timeline.Clips.Count>2){timeline.Clips[2].Media.In=1;timeline.Clips[2].Media.Out=4;timeline.Commit(true);}timeline.Selected=1;}
   if(ticks==25){timeline.Playhead=timeline.StartOf(1)+1.4;Call(view,"SeekProgram",timeline.Playhead);}
   if(ticks==32&&Environment.GetEnvironmentVariable("SHOT_PLAY")=="1")Call(view,"TogglePlay");
   if(ticks==45){
    System.Drawing.Point origin=form.PointToScreen(System.Drawing.Point.Empty);
    using(System.Drawing.Bitmap shot=new System.Drawing.Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(System.Drawing.Graphics g=System.Drawing.Graphics.FromImage(shot))g.CopyFromScreen(origin,System.Drawing.Point.Empty,shot.Size);shot.Save(output);}
    Console.WriteLine("Captura: "+output+" • "+timeline.Clips.Count+" clipes");Quit.Now(0);
   }
  };
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
 static object Field(object owner,string name){return owner.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);}
 static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,args);}
 public static void Run(){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();string folder=Path.Combine(Path.GetTempPath(),"airspeed-recovery-"+Guid.NewGuid());Directory.CreateDirectory(folder);
  Profile profile=new Profile{Host="127.0.0.1",Port=21220,ApiPort=59453,User="anonymous",FtpPath="/",RefreshEnabled=false,AutomationEnabled=true};profile.Rules.Add(new DownloadRule{Enabled=true,IncludeExisting=true,Pattern="VIDEO0_88",Destination=folder});
  Call(form,"Connect",profile);ServerView view=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];Timer timer=new Timer{Interval=100};DateTime deadline=DateTime.UtcNow.AddSeconds(30);int stage=0;
  timer.Tick+=delegate{try{
   if(DateTime.UtcNow>deadline)throw new Exception("Timeout automação com fallback");if(view.Busy)return;
   if(stage==0){Call(view,"CheckAutomation");stage=1;return;}
   string expected=Path.Combine(folder,"Jornal da noite 0_88.mxf");if(profile.AutomationHistory.Count!=1||profile.AutomationHistory[0].State!="Concluído"||profile.AutomationHistory[0].Local!=expected||new FileInfo(expected).Length!=1048576)throw new Exception("Automação não baixou após falhas de MLSD/GetClipList");
   TextBox log=(TextBox)Field(view,"log");if(!log.Text.Contains("GetClipList indisponível")||!log.Text.Contains("UnexpectedList")||String.IsNullOrEmpty(profile.ListFallbackEndpoint))throw new Exception("Reprodução não exercitou os dois erros");
   if(stage==1){Call(view,"CheckAutomation");stage=2;return;}
   if(profile.AutomationHistory[0].Attempts!=1)throw new Exception("Fallback duplicou download");((CheckBox)Field(view,"monitor")).Checked=false;Directory.Delete(folder,true);Console.WriteLine("UI automation recovery: MLSD EOF + XML GetClipList desconhecido; LIST/GetClipData baixaram pelo nome uma única vez");Quit.Now(0);
  }catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);
 }
}
// Matches the ClipInfo/NumClips/TotalClips shape observed in the operational log.
class ClipInfoAutomationSmoke {
 // Renders the publish tab with real clips and saves a PNG, to review layout and drawing.
 static void Screenshot(string tool,string output,string[] paths){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,FtpPath="/active/clips",RefreshEnabled=false,ThumbnailDecoder=tool,Name="AirSpeed Estúdio A"};
  Form form=new Form{ClientSize=new System.Drawing.Size(1280,820),Text="SBT • MM Central",Font=new System.Drawing.Font("Segoe UI",9),StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(0,0),FormBorderStyle=FormBorderStyle.None};
  ServerView view=new ServerView(profile,delegate{}){Dock=DockStyle.Fill};
  form.Controls.Add(view);Theme.Apply(form);
  TabControl tabs=(TabControl)view.Controls[0];tabs.SelectedIndex=2;
  ((TextBox)Field(view,"videoId")).Text="JN_ENCHENTE_01";
  TimelineView timeline=(TimelineView)Field(view,"timeline");
  Timer timer=new Timer{Interval=200};int ticks=0;
  timer.Tick+=delegate{
   ticks++;
   if(ticks==2){FfmpegRenderer r=new FfmpegRenderer(tool);foreach(string p in paths){SourceMedia m=r.Source(p,new TransferControl());view.AddClip(m);}
    if(timeline.Clips.Count>2){timeline.Clips[2].Media.In=1;timeline.Clips[2].Media.Out=4;timeline.Commit(true);}timeline.Selected=1;}
   if(ticks==25){timeline.Playhead=timeline.StartOf(1)+1.4;Call(view,"SeekProgram",timeline.Playhead);}
   if(ticks==32&&Environment.GetEnvironmentVariable("SHOT_PLAY")=="1")Call(view,"TogglePlay");
   if(ticks==45){
    System.Drawing.Point origin=form.PointToScreen(System.Drawing.Point.Empty);
    using(System.Drawing.Bitmap shot=new System.Drawing.Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(System.Drawing.Graphics g=System.Drawing.Graphics.FromImage(shot))g.CopyFromScreen(origin,System.Drawing.Point.Empty,shot.Size);shot.Save(output);}
    Console.WriteLine("Captura: "+output+" • "+timeline.Clips.Count+" clipes");Quit.Now(0);
   }
  };
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
 static object Field(object owner,string name){return owner.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);}
 static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,args);}
 public static void Run(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();string folder=Path.Combine(Path.GetTempPath(),"airspeed-clipinfo-"+Guid.NewGuid());Directory.CreateDirectory(folder);
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,ApiPort=59454,User="anonymous",FtpPath="/",RefreshEnabled=false,AutomationEnabled=false};DownloadRule rule=new DownloadRule{Label="SH existentes",Enabled=true,Pattern="SH*EXIB",Destination=folder};profile.Rules.Add(rule);
  Call(form,"Connect",profile);ServerView view=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];Timer timer=new Timer{Interval=100};DateTime deadline=DateTime.UtcNow.AddSeconds(60);int stage=0;
  timer.Tick+=delegate{try{if(DateTime.UtcNow>deadline)throw new Exception("Timeout ClipInfo automação");if(view.Busy)return;
   if(stage==0){ListView list=(ListView)Field(view,"files");bool found=false;foreach(ListViewItem item in list.Items){ClipRow row=(ClipRow)item.Tag;if(row.File!=null&&row.File.Name=="Programa de sabado.mxf")found=row.Clip!=null&&row.VideoId=="SH0010SWPRODBL03EXIB"&&row.Name=="Programa de sabado";}if(!found)throw new Exception("GetClipList/ClipInfo não completou associação do arquivo sem ID no nome FTP");Call(view,"DiagnoseAutomation");stage=1;return;}
   if(stage==1){if(rule.Initialized||profile.AutomationHistory.Count!=0||Directory.GetFiles(folder).Length!=0)throw new Exception("Diagnosticar modificou baseline/histórico ou baixou arquivo");ListView diagnostics=(ListView)Field(view,"diagnosticList");bool explained=false;foreach(ListViewItem item in diagnostics.Items){AutomationDecision d=(AutomationDecision)item.Tag;if(d.VideoId=="SH0010SWPRODBL03EXIB")explained=d.State=="Existente excluído";}if(!explained)throw new Exception("Diagnóstico não explicou exclusão do clipe existente");((TabControl)view.Controls[0]).SelectedIndex=1;ListView rules=(ListView)Field(view,"ruleList");IntPtr handle=rules.Handle;rules.Items[0].Selected=true;Call(view,"IncludeExistingForSelectedRule");if(!rule.IncludeExisting)throw new Exception("Incluir existentes não aplicou à regra selecionada");((CheckBox)Field(view,"monitor")).Checked=true;Call(view,"CheckAutomation");stage=2;return;}
   if(stage==2){string target=Path.Combine(folder,"Programa de sabado.mxf");if(profile.AutomationHistory.Count!=1||profile.AutomationHistory[0].State!="Concluído"||new FileInfo(target).Length!=4096)throw new Exception("Clipe existente não foi baixado após habilitar inclusão");Call(view,"CheckAutomation");stage=3;return;}
   if(profile.AutomationHistory.Count!=1||profile.AutomationHistory[0].Attempts!=1)throw new Exception("Consulta repetiu clipe concluído");TextBox log=(TextBox)Field(view,"log");if(log.Text.Contains("GetClipList indisponível"))throw new Exception("Formato ClipInfo ainda recusado");((CheckBox)Field(view,"monitor")).Checked=false;Directory.Delete(folder,true);Console.WriteLine("UI ClipInfo: paginação curta, associação via lista, diagnóstico sem download, inclusão de existente e download pelo nome aprovados");Quit.Now(0);
  }catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);
 }
}
class QueueSmoke {
 // Renders the publish tab with real clips and saves a PNG, to review layout and drawing.
 static void Screenshot(string tool,string output,string[] paths){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,FtpPath="/active/clips",RefreshEnabled=false,ThumbnailDecoder=tool,Name="AirSpeed Estúdio A"};
  Form form=new Form{ClientSize=new System.Drawing.Size(1280,820),Text="SBT • MM Central",Font=new System.Drawing.Font("Segoe UI",9),StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(0,0),FormBorderStyle=FormBorderStyle.None};
  ServerView view=new ServerView(profile,delegate{}){Dock=DockStyle.Fill};
  form.Controls.Add(view);Theme.Apply(form);
  TabControl tabs=(TabControl)view.Controls[0];tabs.SelectedIndex=2;
  ((TextBox)Field(view,"videoId")).Text="JN_ENCHENTE_01";
  TimelineView timeline=(TimelineView)Field(view,"timeline");
  Timer timer=new Timer{Interval=200};int ticks=0;
  timer.Tick+=delegate{
   ticks++;
   if(ticks==2){FfmpegRenderer r=new FfmpegRenderer(tool);foreach(string p in paths){SourceMedia m=r.Source(p,new TransferControl());view.AddClip(m);}
    if(timeline.Clips.Count>2){timeline.Clips[2].Media.In=1;timeline.Clips[2].Media.Out=4;timeline.Commit(true);}timeline.Selected=1;}
   if(ticks==25){timeline.Playhead=timeline.StartOf(1)+1.4;Call(view,"SeekProgram",timeline.Playhead);}
   if(ticks==32&&Environment.GetEnvironmentVariable("SHOT_PLAY")=="1")Call(view,"TogglePlay");
   if(ticks==45){
    System.Drawing.Point origin=form.PointToScreen(System.Drawing.Point.Empty);
    using(System.Drawing.Bitmap shot=new System.Drawing.Bitmap(form.ClientSize.Width,form.ClientSize.Height)){using(System.Drawing.Graphics g=System.Drawing.Graphics.FromImage(shot))g.CopyFromScreen(origin,System.Drawing.Point.Empty,shot.Size);shot.Save(output);}
    Console.WriteLine("Captura: "+output+" • "+timeline.Clips.Count+" clipes");Quit.Now(0);
   }
  };
  form.Shown+=delegate{timer.Start();};Application.Run(form);
 }
 static object Field(object owner,string name){return owner.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);}
 static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,args);}
 static void ClickCell(ServerView view,TransferJob job,int column){ListView list=(ListView)Field(view,"jobs");job.Row.EnsureVisible();System.Drawing.Rectangle r=job.Row.SubItems[column].Bounds;typeof(Control).GetMethod("OnMouseClick",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(list,new object[]{new MouseEventArgs(MouseButtons.Left,1,r.Left+r.Width/2,r.Top+r.Height/2,0)});}
 static TransferJob Job(string folder,string name){return new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(folder,name+".mxf"),Expected=1048576};}
 public static void Run(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();string folder=Path.Combine(Path.GetTempPath(),"airspeed-queue-"+Guid.NewGuid());Directory.CreateDirectory(folder);
  Profile profile=new Profile{Name="Fila teste",Host="127.0.0.1",Port=21216,ApiPort=59451,User="anonymous",FtpPath="/",RefreshEnabled=false,ParallelTransfers=2};Call(form,"Connect",profile);ServerView view=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];Timer timer=new Timer{Interval=100};DateTime deadline=DateTime.UtcNow.AddSeconds(100);int stage=0;TransferJob a=Job(folder,"a"),b=Job(folder,"b"),c=Job(folder,"c"),d=Job(folder,"d"),e=Job(folder,"e"),f=Job(folder,"f");ServerView other=null;List<TransferJob> many=new List<TransferJob>();
  timer.Tick+=delegate{try{
   if(DateTime.UtcNow>deadline)throw new Exception("Timeout fila: etapa "+stage);
   if(stage==0){if(view.Busy)return;foreach(TransferJob job in new TransferJob[]{a,b,c,d,e})Call(view,"AddJob",job);typeof(ServerView).GetField("scheduling",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,true);ClickCell(view,c,8);ClickCell(view,d,10);typeof(ServerView).GetField("scheduling",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,false);Call(view,"SetPriority",b,2);Call(view,"NextJob");if(a.State!=QueueState.Running||b.State!=QueueState.Running||e.State!=QueueState.Pending||c.State!=QueueState.Paused||d.Row.ListView!=null)throw new Exception("Concorrência/pendentes inválidos");ListView jobs=(ListView)Field(view,"jobs");if(jobs.Items[0].Tag!=a&&jobs.Items[0].Tag!=b)throw new Exception("Ativos fora do topo");stage=1;return;}
   if(stage==1){if(a.Bytes==0||b.Bytes==0)return;Call(view,"CancelJob",b);Call(view,"RemoveJob",e);stage=10;return;}
   if(stage==10){if(b.State!=QueueState.Cancelled)return;if(a.State!=QueueState.Running)throw new Exception("Cancelar um item parou outro download");Call(view,"TogglePause",a);stage=2;return;}
   if(stage==2){if(view.Busy)return;if(a.State!=QueueState.Paused||b.State!=QueueState.Cancelled||File.Exists(a.Local)||File.Exists(b.Local)||!File.Exists(a.Local+".airspeed-part"))throw new Exception("Pausa/cancelamento não preservou parcial sem publicar destino");Call(view,"ClearFinished");if(b.Row.ListView!=null||a.Row.ListView==null||c.Row.ListView==null)throw new Exception("Limpeza removeu item pausado");Call(view,"RemoveJob",c);Call(view,"TogglePause",a);Call(view,"AddJob",f);Call(view,"NextJob");if(a.State!=QueueState.Running||f.State!=QueueState.Running)throw new Exception("Retomada não liberou concorrência");stage=3;return;}
   if(stage==3){if(view.Busy)return;if(a.State!=QueueState.Completed||f.State!=QueueState.Completed||new FileInfo(a.Local).Length!=1048576||new FileInfo(f.Local).Length!=1048576)throw new Exception("Retomada gerou arquivo incorreto");byte[] data=File.ReadAllBytes(a.Local);foreach(byte value in data)if(value!=(byte)'x')throw new Exception("Conteúdo da retomada difere da origem");Call(view,"ClearFinished");if(((ListView)Field(view,"jobs")).Items.Count!=0)throw new Exception("Limpeza não esvaziou finalizados");profile.ParallelTransfers=1;TransferJob low=Job(folder,"low"),high=Job(folder,"high");Call(view,"AddJob",low);Call(view,"AddJob",high);Call(view,"SetPriority",high,2);Call(view,"NextJob");if(high.State!=QueueState.Running||low.State!=QueueState.Pending)throw new Exception("Prioridade alta não passou à frente");Call(view,"Cancel");stage=4;return;}
   if(stage==4){if(view.Busy)return;profile.ParallelTransfers=4;for(int i=0;i<4;i++){TransferJob job=Job(folder,"global"+i);many.Add(job);Call(view,"AddJob",job);}Call(view,"NextJob");Profile p=new Profile{Name="Outro",Host="127.0.0.1",Port=21216,ApiPort=59451,User="anonymous",FtpPath="/",RefreshEnabled=false,ParallelTransfers=4};other=new ServerView(p,delegate{});form.Controls.Add(other);other.Visible=false;for(int i=4;i<6;i++){TransferJob job=Job(folder,"global"+i);many.Add(job);Call(other,"AddJob",job);}Call(other,"NextJob");int running=0;foreach(TransferJob job in many)if(job.State==QueueState.Running)running++;if(running!=4||many[4].State!=QueueState.Pending)throw new Exception("Limite global de quatro ignorado");Call(view,"Cancel");stage=5;return;}
   if(stage==5){if(view.Busy)return;Call(other,"NextJob");if(many[4].State!=QueueState.Running||many[5].State!=QueueState.Running)throw new Exception("Vagas canceladas não liberadas ao outro servidor");Call(other,"Cancel");stage=6;return;}
   if(other.Busy)return;other.Dispose();Directory.Delete(folder,true);Console.WriteLine("UI queue: concorrência, prioridade, pausa/reinício byte a byte, cancelamento individual, remoção, limpeza e limite global aprovados");Quit.Now(0);
  }catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);
 }
}
class ThumbnailSmoke {
 static object Field(object o,string n){return o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}static object Call(object o,string n,params object[] args){return o.GetType().GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,args);}
 public static void Run(string decoder,string source){Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){Console.Error.WriteLine(e.Exception);Quit.Now(1);};Application.EnableVisualStyles();MainForm form=new MainForm();Profile p=new Profile{Name="Prévia teste",Host="127.0.0.1",Port=21210,ApiPort=59451,User="anonymous",FtpPath="/",ThumbnailDecoder=decoder,RefreshEnabled=false};new FtpClient(p).Upload(source,"/0_901.mxf",new TransferControl());Call(form,"Connect",p);ServerView view=(ServerView)((TabControl)Field(form,"tabs")).TabPages[0].Controls[0];Timer timer=new Timer{Interval=100};DateTime deadline=DateTime.UtcNow.AddSeconds(40);int stage=0,ticks=0;ClipRow clip=null;string key=null;ServerView slow=null;
  timer.Tick+=delegate{try{if(DateTime.UtcNow>deadline)throw new Exception("Timeout thumbnail UI: "+stage);
   if(stage==0){if(view.Busy)return;ListView list=(ListView)Field(view,"files");ListViewItem item=list.Items["/0_901.mxf"];item.Selected=true;clip=(ClipRow)item.Tag;key=Thumbnails.Key(p,clip);Call(view,"ShowDetails");Call(view,"LoadThumbnail");stage=1;return;}
   if(stage==1){if(view.Busy)return;PictureBox image=(PictureBox)Field(view,"thumbnail");if(image.Image==null||image.Image.Width!=320||!File.Exists(Thumbnails.Cached(key)))throw new Exception("Prévia não apareceu no painel");ListView list=(ListView)Field(view,"files");if(list.Items["/0_901.mxf"].ImageKey!=key||((ListView)Field(view,"jobs")).Items.Count!=0)throw new Exception("Miniatura ausente ou prévia virou download completo");list.Items["/0_901.mxf"].Selected=false;list.Items["/0_88.mxf"].Selected=true;Call(view,"ShowDetails");if(image.Image!=null)throw new Exception("Seleção nova mostrou thumbnail do clipe anterior");list.Items["/0_88.mxf"].Selected=false;list.Items["/0_901.mxf"].Selected=true;Call(view,"ShowDetails");if(image.Image==null||view.Busy)throw new Exception("Cache não abriu imediatamente");
    Profile limited=new Profile{Name="Prévia lenta",Host="127.0.0.1",Port=21216,User="anonymous",FtpPath="/",ThumbnailDecoder=decoder,RefreshEnabled=false};slow=new ServerView(limited,delegate{});form.Controls.Add(slow);ListView slowList=(ListView)Field(slow,"files");IntPtr handle=slowList.Handle;ListViewItem remote=new ListViewItem(new string[]{"Clip","","","","",""}){Tag=clip};slowList.Items.Add(remote);remote.Selected=true;Call(slow,"ShowDetails");Call(slow,"LoadThumbnail");stage=2;return;
   }
   if(stage==2){if(++ticks<4)return;Call(slow,"Cancel");stage=3;return;}
   if(slow.Busy)return;if(((PictureBox)Field(slow,"thumbnail")).Image!=null||Directory.GetFiles(Thumbnails.CacheDirectory,"*.part").Length!=0)throw new Exception("Cancelamento deixou imagem ou trecho parcial");slow.Dispose();File.Delete(Thumbnails.Cached(key));Console.WriteLine("UI thumbnail: prévia remota antes do download, miniatura por linha, cache, troca de seleção e cancelamento aprovados");Quit.Now(0);
  }catch(Exception ex){Console.Error.WriteLine(ex);Quit.Now(1);}};timer.Start();Application.Run(form);
 }
}
