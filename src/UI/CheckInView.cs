using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;
using MmIe.Core.Ingest;
using MmIe.Core.Interplay;
using MmIe.Core.Modelo;

namespace AirSpeed {
 // Check-ins of this session, and the ones that an earlier session left open: one row for each clip, some of them at the same time.
 class CheckInPanel:UserControl {
  internal sealed class Job {
   public readonly RowEntry Row=new RowEntry();public TransferControl Token=new TransferControl();public IsisRecord Record;public InterplayClient Client;
   public Action<Job> Work;public volatile string Note="Na fila";public long Now,All=1;public bool Running,Ended;public volatile bool Light,Checking;public long Clock;public string Took="";public volatile Bitmap Early;public bool Final;public Exception Error;
  }
  public InterplayHub Hub;InterplayView Interplay {get{return Hub==null?null:Hub.Current;}}public event Action Added,PresetsChanged;public event Action<int> Working;public IngestSettings Settings=new IngestSettings();
  internal Func<string,bool> Confirm=delegate(string t){return Theme.Message(t,"Check-in no Interplay",MessageBoxButtons.YesNo)==DialogResult.Yes;};
  internal int OnlineSeconds=300;
  readonly RowList rows=new RowList{Dock=DockStyle.Fill,RowHeight=88,Pictures=true,Empty="Nenhum check-in nesta sessão.\nSelecione clipes de um cartão ou escolha vídeos deste computador."};
  readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=200};readonly FlatButton verify,repeat;readonly ComboBox together=new FlatCombo{Width=52,Margin=new Padding(6,5,12,0)};bool filling;
  // Waiting for the ISIS costs nothing: those clips do not hold a place, up to this number.
  const int Waits=16;
  static CheckInPanel(){int a,b;ThreadPool.GetMinThreads(out a,out b);ThreadPool.SetMinThreads(Math.Max(a,32),b);if(System.Net.ServicePointManager.DefaultConnectionLimit<8)System.Net.ServicePointManager.DefaultConnectionLimit=8;}
  // Connections made in the check-in window itself, besides the ones of the Interplay tab.
  readonly List<InterplaySession> own=new List<InterplaySession>();
  List<InterplaySession> Sessions(){List<InterplaySession> all=Hub.Sessions;foreach(InterplaySession s in own)if(!all.Exists(delegate(InterplaySession o){return o.Server.Name==s.Server.Name;}))all.Add(s);return all;}
  public CheckInPanel(){
   TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(0)};t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));t.RowStyles.Add(new RowStyle(SizeType.Percent,100));t.RowStyles.Add(new RowStyle(SizeType.Absolute,42));Controls.Add(t);
   rows.Margin=new Padding(0,6,0,0);t.Controls.Add(rows,0,0);FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0),Padding=new Padding(0,4,0,0)};t.Controls.Add(bar,0,1);
   Ui.Button(bar,"Escolher vídeos…",Choose,Tone.Success,Glyph.Plus);verify=Ui.Button(bar,"Verificar resultado",Verify,Tone.Info,Glyph.Check);repeat=Ui.Button(bar,"Repetir envio",Repeat,Tone.Warning,Glyph.Refresh);
   bar.Controls.Add(new Label{Text="Ao mesmo tempo",AutoSize=true,ForeColor=Theme.Muted,BackColor=Color.Transparent,Margin=new Padding(14,9,0,0)});bar.Controls.Add(together);for(int i=1;i<=IngestSettings.MostTogether;i++)together.Items.Add(i.ToString());
   // In a small window the bar goes on in a second line.
   t.SizeChanged+=delegate{bool narrow=t.Width<655;bar.WrapContents=narrow;t.RowStyles[1].Height=narrow?80:42;};
   Ui.Tips.SetToolTip(together,"Quantos clipes são convertidos e copiados juntos. O processador é dividido entre eles.");
   together.SelectedIndexChanged+=delegate{if(filling||Settings.Together==together.SelectedIndex+1)return;Settings.Together=together.SelectedIndex+1;IngestStore.Save(Settings);Next();};
   Ui.Tips.SetToolTip(verify,"Só consulta o Interplay. Não envia nada de novo.");Ui.Tips.SetToolTip(repeat,"Envia de novo o mesmo clipe, só quando o Interplay recusou ou a conexão não abriu. A mídia já copiada é aproveitada.");
   rows.SelectionChanged+=Buttons;rows.DoubleClick+=delegate{if(rows.Selected!=null)Details((Job)rows.Selected.Tag);};rows.Removed+=Remove;
   rows.AllowDrop=true;rows.DragEnter+=delegate(object s,DragEventArgs e){e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;};
   rows.DragDrop+=delegate(object s,DragEventArgs e){string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null)BeginInvoke(new Action(delegate{Guarded(delegate{Files(paths);});}));};
   clock.Tick+=delegate{Tick();};clock.Start();Disposed+=delegate{clock.Dispose();foreach(RowEntry r in rows.Rows)((Job)r.Tag).Token.Cancelled=true;};Buttons();
  }
  static void Guarded(Action a){try{a();}catch(Exception e){Theme.Message(e.Message,"Check-in no Interplay",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  public bool Busy {get{foreach(RowEntry r in rows.Rows)if(!((Job)r.Tag).Ended)return true;return false;}}
  Job Selected {get{return rows.Selected==null?null:(Job)rows.Selected.Tag;}}
  void Buttons(){Job j=Selected;verify.Enabled=j!=null&&j.Ended&&NativeCheckIn.CanVerify(j.Record);repeat.Enabled=j!=null&&j.Ended&&NativeCheckIn.CanRepeat(j.Record);}
  void Remove(RowEntry r){
   Job j=(Job)r.Tag;if(j.Ended||!j.Running){j.Token.Cancelled=true;if(j.Ended)Dismiss(j.Record);j.Ended=true;rows.Rows.Remove(r);rows.Sync();Buttons();return;}
   if(j.Record.Stage.StartsWith("Enviando")||j.Record.Stage.StartsWith("Check-in")){Theme.Message("O check-in deste clipe já foi enviado e não pode ser desfeito por aqui. Aguarde a conferência.","Check-in no Interplay");return;}
   j.Token.Cancelled=true;
  }
  void Choose(){using(OpenFileDialog d=new OpenFileDialog{Title="Vídeos para o Interplay",Multiselect=true,Filter="Vídeos|*.mxf;*.mp4;*.mov;*.m4v;*.mts;*.m2ts;*.avi;*.mkv;*.mpg;*.mpeg;*.3gp|Todos os arquivos|*.*"})if(d.ShowDialog(this)==DialogResult.OK)Files(d.FileNames);}
  void Files(string[] paths){
   List<CheckInClip> clips=new List<CheckInClip>();foreach(string p in paths)if(File.Exists(p))clips.Add(Clip(p));
   if(clips.Count==0)throw new InvalidOperationException("Solte arquivos de vídeo. Para um cartão inteiro, use a lista de cartões.");Ask(clips,"");
  }
  public static CheckInClip Clip(string path){return new CheckInClip{Path=path,Name=NativeCheckIn.CleanName(Path.GetFileNameWithoutExtension(path)),Bytes=new FileInfo(path).Length};}
  // Asks where the clips go. Nothing is written before the journalist allows it there.
  public void Ask(List<CheckInClip> clips,string note){
   if(Interplay==null)throw new InvalidOperationException("A aba Interplay não está disponível.");
   using(CheckInDialog d=new CheckInDialog(Interplay,clips,Sessions(),note,Settings)){
    bool send=d.ShowDialog(this)==DialogResult.OK;if(PresetsChanged!=null)PresetsChanged();if(!send)return;own.RemoveAll(delegate(InterplaySession s){return s.Server.Name==d.Session.Server.Name;});own.Add(d.Session);Interplay.SaveOptions();Enqueue(clips,IsisTransfer.Target(d.Root,d.Folder),d.Session,d.Bin);
   }
  }
  internal void Enqueue(List<CheckInClip> clips,string target,InterplaySession session,string bin){
   string tool=Interplay.Decoder();if(tool==null)throw new FileNotFoundException("FFmpeg não encontrado.");OutputProfile profile=PublishFiles.DefaultProfile();NativeCheckIn.Suitable(profile);
   List<IsisRecord> records=new List<IsisRecord>();foreach(CheckInClip c in clips){IsisRecord r=NativeCheckIn.Record(c,target,session.Server.Name,bin);r.SourceBytes=c.Bytes;records.Add(r);}
   foreach(IsisRecord each in records){
    Job j=new Job{Record=each,Client=session.Client};j.Row.Steps=Steps;j.Row.Tag=j;j.Row.Title=each.Name;j.Row.Sub=session.Server.Name+" • "+(each.Mos==""?"":"MOS "+each.Mos+" • ")+Path.GetFileName(each.SourceUri)+" • para "+Short(bin,session.Client);
    j.Work=delegate(Job x){Glance(x,tool);Engine(x,tool,profile).Run(x.Record,x.Client,OnlineSeconds);};rows.Rows.Add(j.Row);
   }
   rows.Sync();if(Added!=null)Added();Next();Tick();
  }
  static NativeCheckIn Engine(Job j,string tool,OutputProfile p){return new NativeCheckIn(new FfmpegRenderer(tool),p,j.Token,delegate(string s){j.Note=s;}){Copied=delegate{j.Light=true;}};}
  internal static string Short(string uri,InterplayClient c){string root=c.UriRaiz.TrimEnd('/')+"/";return Uri.UnescapeDataString(uri.StartsWith(root,StringComparison.OrdinalIgnoreCase)?uri.Substring(root.Length):uri).TrimEnd('/');}
  // What an earlier session left open comes back to the list, so a refused clip can be sent again without converting and copying it twice.
  public void Restore(){
   foreach(IsisRecord r in Records()){
    if(r.Hidden||r.Stage=="Online no destino"||r.Started<DateTime.UtcNow.AddDays(-30)||!NativeCheckIn.CanRepeat(r)&&!NativeCheckIn.CanVerify(r))continue;
    Job j=new Job{Record=r,Ended=true};j.Row.Steps=Steps;j.Row.Tag=j;j.Row.Title=r.Name;j.Row.Sub=r.TargetServer+" • "+(r.Mos==""?"":"MOS "+r.Mos+" • ")+Path.GetFileName(r.SourceUri)+" • "+r.Started.ToLocalTime().ToString("dd/MM HH:mm");Show(j);rows.Rows.Add(j.Row);
   }
   rows.Sync();Buttons();
  }
  static void Dismiss(IsisRecord r){if(!File.Exists(Path.Combine(IsisTransfer.DirectoryPath,r.Id+".xml")))return;r.Hidden=true;try{IsisTransfer.Save(r);}catch(IOException){}catch(UnauthorizedAccessException){}}
  void Again(Job j,Action<Job> work){
   InterplaySession open=Sessions().Find(delegate(InterplaySession s){return s.Server.Name==j.Record.TargetServer&&j.Record.Bin.StartsWith("interplay://"+s.Client.Workgroup+"/",StringComparison.OrdinalIgnoreCase);});if(open!=null)j.Client=open.Client;
   if(j.Client==null)throw new InvalidOperationException("Conecte em "+j.Record.TargetServer+" na aba Interplay e tente de novo.");
   j.Token=new TransferControl();j.Error=null;j.Note="Na fila";j.Now=0;j.Ended=false;j.Light=true;j.Checking=false;j.Row.Mark=RowMark.None;j.Row.Step=3;j.Work=work;j.Row.Percent=0;Next();Tick();Buttons();
  }
  void Verify(){Job j=Selected;if(j==null)return;OutputProfile p=PublishFiles.DefaultProfile();string tool=Interplay.Decoder();Guarded(delegate{Again(j,delegate(Job x){x.Checking=true;Engine(x,tool,p).Check(x.Record,x.Client,Math.Min(15,OnlineSeconds));});});}
  void Repeat(){
   Job j=Selected;if(j==null||!NativeCheckIn.CanRepeat(j.Record))return;
   // Another window of the program may have sent it in the meantime: the saved record decides.
   IsisRecord saved=Read(Path.Combine(IsisTransfer.DirectoryPath,j.Record.Id+".xml"));if(saved!=null&&!NativeCheckIn.CanRepeat(saved)){j.Record=saved;j.Error=null;Show(j);rows.Sync();Buttons();return;}
   if(!Confirm("Enviar de novo o check-in de “"+j.Record.Name+"”?\n\nO envio anterior não foi aceito pelo Interplay. A mídia que já está na ISIS é aproveitada."))return;
   OutputProfile p=PublishFiles.DefaultProfile();string tool=Interplay.Decoder();Guarded(delegate{Again(j,delegate(Job x){Engine(x,tool,p).Register(x.Record,x.Client,OnlineSeconds);});});
  }
  void Next(){
   int heavy=0,light=0;foreach(RowEntry r in rows.Rows){Job j=(Job)r.Tag;if(!j.Running)continue;if(j.Light)light++;else heavy++;}
   foreach(RowEntry r in rows.Rows){
    Job j=(Job)r.Tag;if(j.Ended||j.Running||light>=Waits||!j.Light&&heavy>=Math.Max(1,Settings.Together))continue;if(j.Light)light++;else heavy++;Begin(j);
   }
  }
  void Begin(Job j){
    j.Running=true;j.Clock=DateTime.UtcNow.Ticks;j.Took="";j.Note="Preparando";j.Token.Progress=delegate(long d,long t){Interlocked.Exchange(ref j.All,Math.Max(1,t));Interlocked.Exchange(ref j.Now,d);};
    BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{j.Token.Check();j.Work(j);};
    w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){w.Dispose();j.Running=false;j.Ended=true;j.Error=e.Error;j.Took=j.Checking?"":" • em "+Span(DateTime.UtcNow.Ticks-j.Clock);if(IsDisposed)return;Show(j);Log.Write("Check-in • "+j.Row.Title+": "+j.Row.Badge+" • "+j.Row.Note);rows.Sync();Buttons();Next();};
    w.RunWorkerAsync();
  }
  static readonly string[] Steps={"Converter","Montar","Copiar","Check-in","Online"};
  static string Span(long ticks){TimeSpan t=TimeSpan.FromTicks(Math.Max(0,ticks));return t.TotalMinutes<1?Math.Max(1,(int)t.TotalSeconds)+" s":(int)t.TotalMinutes+" min "+t.Seconds.ToString("00")+" s";}
  // The frame that also goes to the Interplay. It is whole when the AAF exists.
  static void Photo(Job j){
   if(j.Row.Picture==null&&j.Early!=null)j.Row.Picture=j.Early;if(j.Final||j.Record.Aaf=="")return;string path=Path.Combine(IsisTransfer.DirectoryPath,j.Record.Id+".jpg");
   // The bars above and below stay out: only the picture.
   try{if(!File.Exists(path))return;using(MemoryStream m=new MemoryStream(File.ReadAllBytes(path)))using(Image i=Image.FromStream(m)){Bitmap b=new Bitmap(256,144);using(Graphics g=Graphics.FromImage(b)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(i,new Rectangle(0,0,256,144),new Rectangle(0,i.Height*38/300,i.Width,i.Height*224/300),GraphicsUnit.Pixel);}j.Row.Picture=b;j.Final=true;}}
   catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
  }
  // A frame of the original while it is being converted. Without it the row only stays with the empty place.
  static void Glance(Job j,string tool){
   string file=Path.Combine(Path.GetTempPath(),"airspeed-"+Guid.NewGuid().ToString("N")+".png");
   Thread t=new Thread(delegate(){
    try{new FfmpegRenderer(tool).Convert(JoinPlanner.Glance(j.Record.SourceUri,0.5,file),1,j.Token,delegate{});using(MemoryStream m=new MemoryStream(File.ReadAllBytes(file)))using(Image i=Image.FromStream(m))j.Early=new Bitmap(i);}
    catch(Exception){}finally{try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}}
   }){IsBackground=true,Name="glance"};t.Start();
  }
  static void Paint2(RowEntry r,string badge,Color color,Color ink,string note){r.Percent=-1;r.Waits=false;r.Badge=badge;r.BadgeColor=color;r.NoteColor=ink;r.Note=note;}
  void Show(Job j){
   Photo(j);IsisRecord r=j.Record;string detail=(r.Detail==""?"":" • "+r.Detail)+(r.Sound==""?"":" • "+r.Sound)+(r.Headframe==""?"":" • "+r.Headframe);Exception e=j.Error;
   if(r.Stage=="Online no destino"){Paint2(j.Row,"Online",Theme.Go,Theme.GoText,"No Interplay"+detail+j.Took);j.Row.Mark=RowMark.Done;j.Row.Step=Steps.Length;}
   else if(r.RemoteUri!=""){j.Row.Mark=RowMark.Warning;j.Row.Step=4;Paint2(j.Row,"Registrado",Theme.Warning,Theme.WarningText,NativeCheckIn.Old(r)?"Mídia feita por uma versão anterior do MM Central. Se continuar offline, faça um novo check-in do vídeo.":"Check-in feito. A ISIS ainda está indexando a mídia"+detail+". Use Verificar resultado daqui a pouco.");}
   else if(r.Stage==IsisTransfer.Uncertain||r.Stage=="Enviando check-in"){j.Row.Mark=RowMark.Warning;j.Row.Step=3;Paint2(j.Row,"Sem confirmação",Theme.Warning,Theme.WarningText,e==null&&r.Detail!=""?r.Detail:"O Interplay não confirmou. Use Verificar resultado; não envie de novo.");}
   else if(e is OperationCanceledException){Paint2(j.Row,"Cancelado",Theme.Muted,Theme.Muted,"Nada foi gravado na ISIS.");j.Row.Mark=RowMark.None;j.Row.Steps=null;}
   else{j.Row.Mark=RowMark.Failed;if(r.Stage==IsisTransfer.Refused||r.Stage==IsisTransfer.NotSent||r.Stage=="Mídia no destino")j.Row.Step=3;Paint2(j.Row,r.Stage==IsisTransfer.Refused?"Recusado":r.Stage==IsisTransfer.NotSent?"Não enviado":"Falhou",Theme.Danger,Theme.DangerText,e is InterplayException&&r.Detail!=""?r.Detail:e!=null?e.Message:r.Detail!=""?r.Detail:r.Stage);}
  }
  void Details(Job j){
   IsisRecord r=j.Record;string t=r.Name+"\n\n"+(j.Ended?j.Row.Badge+": "+j.Row.Note:j.Note)+"\n\nOriginal: "+r.SourceUri+"\nPasta do Interplay: "+r.Bin+"\nMídia: "+r.Target;
   foreach(IsisFile f in r.Files)t+="\n   "+f.Track+"  "+f.Name+"  "+Ui.Size(f.Bytes);Theme.Message(t,"Check-in no Interplay");
  }
  void Tick(){
   if(together.SelectedIndex!=Settings.Together-1){filling=true;together.SelectedIndex=Math.Max(0,Math.Min(IngestSettings.MostTogether,Settings.Together)-1);filling=false;}
   Next();bool any=false;double sum=0;int working=0;
   foreach(RowEntry r in rows.Rows){
    Job j=(Job)r.Tag;if(j.Ended)continue;any=true;Photo(j);double p=j.Running?Interlocked.Read(ref j.Now)*100.0/Interlocked.Read(ref j.All):0;r.Percent=p;working++;sum+=j.Light?100:p;
    if(j.Light)r.Step=j.Checking||j.Note.StartsWith("Aguardando a mídia")?4:3;else{r.Step=p<70?0:p<86?1:2;r.Part=p<70?p/70:p<86?(p-70)/16:Math.Min(1,(p-86)/12);}
    r.Waits=j.Running&&j.Light;r.Badge=!j.Running?"Na fila":!j.Light?p.ToString("0")+"%":j.Checking?"Conferindo":r.Step==4?"Indexando":"Registrando";r.BadgeColor=Theme.Accent;r.Note=j.Token.Cancelled?"Cancelando":j.Note;r.NoteColor=null;
   }
   Taskbar.Report(rows,working==0?-1:sum/100/working);if(Working!=null)Working(working);if(any)rows.Sync();
  }
  // Clips that already went to the Interplay from this computer, also those without an answer, by name and size of the original.
  internal static Dictionary<string,DateTime> Previous(){
   Dictionary<string,DateTime> found=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
   foreach(IsisRecord r in Records()){string key=Key(r.SourceUri,r.SourceBytes);if(NativeCheckIn.CanVerify(r)&&!found.ContainsKey(key))found[key]=r.Started.ToLocalTime();}
   return found;
  }
  static readonly XmlSerializer Reader=new XmlSerializer(typeof(IsisRecord));
  static IsisRecord Read(string path){try{using(Stream s=File.OpenRead(path))return (IsisRecord)Reader.Deserialize(s);}catch(InvalidOperationException){}catch(IOException){}catch(UnauthorizedAccessException){}return null;}
  // The latest records of this computer, newest first.
  static List<IsisRecord> Records(){
   List<IsisRecord> found=new List<IsisRecord>();
   try{
    if(!Directory.Exists(IsisTransfer.DirectoryPath))return found;List<FileInfo> files=new List<FileInfo>(new DirectoryInfo(IsisTransfer.DirectoryPath).GetFiles("*.xml"));files.Sort(delegate(FileInfo a,FileInfo b){return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);});
    for(int i=0;i<files.Count&&i<400;i++){IsisRecord r=Read(files[i].FullName);if(r!=null)found.Add(r);}
   }catch(IOException){}catch(UnauthorizedAccessException){}
   return found;
  }
  internal static string Key(string path,long bytes){return Path.GetFileName(path)+"|"+bytes;}
 }

 // Names of the clips on the left, where they go on the right.
 class CheckInDialog:Form {
  readonly InterplayView view;readonly InterplaySettings options;readonly List<InterplaySession> open;readonly List<CheckInClip> clips;readonly ListView list=Ui.List();
  readonly TextBox name=new TextBox{MaxLength=120},mos=new TextBox{MaxLength=64},root=new TextBox(),folder=new TextBox{MaxLength=40},user=new TextBox(),password=new TextBox{UseSystemPasswordChar=true};
  readonly ComboBox server=new FlatCombo();readonly FolderTree bins=new FolderTree{Dock=DockStyle.Fill};readonly CheckBox allow=new FlatCheck{AutoSize=true};
  readonly Label who=Text2(),chosen=Text2(),full=Text2(),state=Text2();readonly TableLayoutPanel where;readonly FlatButton enter,go;bool filling;
  // The preset chosen here is the one of the Ingest tab; it says where the check-in goes, and the permission is still asked for.
  internal readonly PresetBar Presets;
  public InterplaySession Session;public string Bin="";
  public string Root {get{return IsisTransfer.Split(root.Text,folder.Text)[0];}}
  public string Folder {get{return IsisTransfer.Split(root.Text,folder.Text)[1];}}
  static Label Text2(){return Theme.Keep(new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,BackColor=Color.Transparent,AutoEllipsis=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0)});}
  static Label Caption(string t){Label l=Text2();l.Text=t;return l;}
  static TableLayoutPanel Grid(int columns,params float[] rows){TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=columns,RowCount=rows.Length,Margin=new Padding(0)};foreach(float h in rows)t.RowStyles.Add(h>=0?new RowStyle(SizeType.Absolute,h):new RowStyle(SizeType.Percent,100));return t;}
  static void Put(TableLayoutPanel t,Control c,int column,int row,int span){c.Dock=DockStyle.Fill;t.Controls.Add(c,column,row);if(span>1)t.SetColumnSpan(c,span);}
  public CheckInDialog(InterplayView view,List<CheckInClip> clips,List<InterplaySession> open,string note,IngestSettings settings){
   this.view=view;this.clips=clips;this.open=new List<InterplaySession>(open);options=view.Options;Text="Check-in no Interplay • "+clips.Count+(clips.Count==1?" clipe":" clipes");ClientSize=new Size(900,630);StartPosition=FormStartPosition.CenterParent;MinimizeBox=false;MaximizeBox=false;FormBorderStyle=FormBorderStyle.Sizable;MinimumSize=new Size(820,640);Font=new Font("Segoe UI",9);
   FlowLayoutPanel b=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(10,6,10,0)};
   TableLayoutPanel page=Grid(2,-1);page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));page.Padding=new Padding(12,12,12,0);Controls.Add(page);Controls.Add(b);
   Card left=new Card{Title="Clipes",Margin=new Padding(0,0,8,0)},right=new Card{Title="Destino",Margin=new Padding(0)};Put(page,left,0,0,1);Put(page,right,1,0,1);

   TableLayoutPanel l=Grid(2,-1,34,34,44);l.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,56));l.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));left.Controls.Add(l);Put(l,list,0,0,2);list.Margin=new Padding(0,0,0,8);list.MultiSelect=false;list.ShowItemToolTips=true;list.SmallImageList=new ImageList{ImageSize=new Size(1,24)};
   list.Columns.Add("Nome no Interplay",190);list.Columns.Add("MOS",80);list.Columns.Add("Situação",120);Ui.FillLast(list,110);
   Put(l,Caption("Nome"),0,1,1);Put(l,name,1,1,1);Put(l,Caption("MOS"),0,2,1);Put(l,mos,1,2,1);name.Margin=mos.Margin=new Padding(0,4,0,4);Ui.Tips.SetToolTip(mos,"Opcional. Vai para o campo Video ID do Interplay.");
   Label hint=Caption(note!=""?note:"O original só é lido. Cada clipe vira XDCAM 50 Mb/s 1080i59,94 com todos os canais de áudio.");hint.TextAlign=ContentAlignment.BottomLeft;Put(l,hint,0,3,2);
   Dictionary<string,DateTime> before=CheckInPanel.Previous();int known=0;
   foreach(CheckInClip c in clips){DateTime when;bool again=before.TryGetValue(CheckInPanel.Key(c.Path,c.Bytes),out when);if(again)known++;list.Items.Add(new ListViewItem(new string[]{c.Name,c.Mos,again?"Já enviado em "+when.ToString("dd/MM HH:mm"):"Novo"}){Tag=c,ToolTipText=c.Path,ForeColor=again?Theme.WarningText:Theme.Text});}
   if(known>0){hint.ForeColor=Theme.WarningText;hint.Text=known==1?"Um clipe já foi enviado deste computador. Continuar cria outro clipe no Interplay.":known+" clipes já foram enviados deste computador. Continuar cria outros clipes no Interplay.";}
   list.SelectedIndexChanged+=delegate{CheckInClip c=Current;filling=true;name.Text=c==null?"":c.Name;mos.Text=c==null?"":c.Mos;filling=false;name.Enabled=mos.Enabled=c!=null;};
   name.TextChanged+=delegate{if(!filling&&Current!=null){Current.Name=name.Text;list.SelectedItems[0].Text=name.Text;Fields();}};mos.TextChanged+=delegate{if(!filling&&Current!=null){Current.Mos=mos.Text;list.SelectedItems[0].SubItems[1].Text=mos.Text;}};

   where=Grid(3,38,30,34,34,34,-1,28,34,34,36,34);where.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,104));where.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));where.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,118));right.Controls.Add(where);
   Presets=new PresetBar(settings,"Salvar este destino como preset"){Fill=Keep};Label kind=Caption("Preset");Put(where,kind,0,0,1);Put(where,Presets,1,0,2);
   Put(where,who,0,1,3);int row=2;foreach(KeyValuePair<string,Control> k in new KeyValuePair<string,Control>[]{new KeyValuePair<string,Control>("Servidor",server),new KeyValuePair<string,Control>("Usuário",user),new KeyValuePair<string,Control>("Senha",password)}){Put(where,Caption(k.Key),0,row,1);k.Value.Margin=new Padding(0,4,6,4);Put(where,k.Value,1,row++,1);}
   enter=Ui.Button(null,"Conectar",Connect);where.Controls.Add(enter,2,4);password.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;enter.PerformClick();}};
   Label tree=Caption("Pasta");tree.TextAlign=ContentAlignment.TopLeft;tree.Padding=new Padding(0,6,0,0);Put(where,tree,0,5,1);Put(where,bins,1,5,2);Put(where,chosen,1,6,2);
   Put(where,Caption("Workspace"),0,7,1);root.Margin=new Padding(0,4,6,4);Put(where,root,1,7,1);where.Controls.Add(Ui.Button(null,"Escolher…",delegate{using(FolderBrowserDialog d=new FolderBrowserDialog{Description="Raiz do workspace na ISIS"})if(d.ShowDialog(this)==DialogResult.OK)root.Text=d.SelectedPath;},Tone.Secondary,Glyph.Folder),2,7);
   Put(where,Caption("Pasta de mídia"),0,8,1);folder.Margin=new Padding(0,4,6,4);Put(where,folder,1,8,1);Ui.Tips.SetToolTip(folder,"Criada dentro de Avid MediaFiles\\MXF. Use uma pasta só para o MM Central.");
   allow.Text="Autorizo gravar mídia nesta ISIS";allow.Margin=new Padding(0,8,0,0);where.Controls.Add(allow,0,10);full.TextAlign=ContentAlignment.TopLeft;full.Padding=new Padding(0,4,0,0);Put(where,full,1,9,2);Ui.Tips.SetToolTip(root,"Pode colar o caminho inteiro da pasta de mídia: ele é separado sozinho.");
   root.Leave+=delegate{string r=Root,f=Folder;if(root.Text!=r)root.Text=r;if(folder.Text!=f)folder.Text=f;};where.SetColumnSpan(allow,3);
   CancelButton=Ui.Button(b,"Cancelar",delegate{DialogResult=DialogResult.Cancel;});go=Ui.Button(b,"Fazer check-in",Accept,Tone.Success,Glyph.Send);state.Dock=DockStyle.None;state.Size=new Size(570,40);b.Controls.Add(state);
   foreach(InterplayServer s in options.Servers)server.Items.Add(s);if(server.Items.Count>0)server.SelectedIndex=Math.Max(0,server.FindStringExact(open.Count>0?open[0].Server.Name:options.LastServer));user.Text=options.LastUser;server.SelectedIndexChanged+=delegate{Opened();};
   bins.Read=delegate(Func<IList<Asset>> work,Action<IList<Asset>,Exception> done){IList<Asset> r=null;BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{r=work();};w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){w.Dispose();if(!IsDisposed)done(r,e.Error);};w.RunWorkerAsync();return w;};
   bins.Problem+=delegate(string m){Tell(m,true);};
   // Only a choice of the journalist counts: opening the tree selects its top by itself.
   bins.AfterSelect+=delegate(object s,TreeViewEventArgs e){if(e.Action==TreeViewAction.Unknown||Session==null)return;Pick(bins.Uri);};
   allow.CheckedChanged+=delegate{Fields();};root.TextChanged+=delegate{Changed();};folder.TextChanged+=delegate{Changed();};
   Presets.Chosen+=Choose;Theme.Apply(this);Choose(Presets.Current);if(list.Items.Count>0)list.Items[0].Selected=true;
  }
  CheckInClip Current {get{return list.SelectedItems.Count==0?null:(CheckInClip)list.SelectedItems[0].Tag;}}
  void Tell(string text,bool bad){state.ForeColor=bad?Theme.WarningText:Theme.Muted;state.Text=text;Ui.Tips.SetToolTip(state,text);}
  internal void Pick(string uri){Bin=uri==null||Session==null||uri=="reading"||uri.TrimEnd('/')==Session.Client.UriRaiz.TrimEnd('/')?"":uri;chosen.ForeColor=Bin==""?Theme.WarningText:Theme.GoText;chosen.Text=Bin==""?"Escolha uma pasta abaixo da raiz":"Vai para "+CheckInPanel.Short(Bin,Session.Client);Fields();}
  // Another destination asks for the permission again, and the exact folder is always on screen.
  void Changed(){allow.Checked=false;full.Text=Root==""?"Informe o workspace da ISIS":"Grava em "+Root.TrimEnd('\\','/')+"\\"+IsisTransfer.MediaFolder+"\\MXF\\"+Folder;Ui.Tips.SetToolTip(full,full.Text);Fields();}
  void Fields(){
   bool on=Session!=null;for(int i=3;i<5;i++)where.RowStyles[i].Height=on?0:34;foreach(Control c in new Control[]{user,password,enter})c.Visible=!on;foreach(Control c in where.Controls)if(c is Label&&where.GetRow(c)>2&&where.GetRow(c)<5)c.Visible=!on;
   bins.Enabled=on;go.Enabled=on&&Bin!=""&&allow.Checked&&Root!=""&&clips.TrueForAll(delegate(CheckInClip c){return NativeCheckIn.CleanName(c.Name)!="";});
  }
  string Server {get{return server.SelectedItem==null?"":server.SelectedItem.ToString();}}
  void Keep(IngestPreset p){if(Session==null||Bin=="")throw new InvalidOperationException("Conecte e escolha a pasta do Interplay antes de salvar o preset.");IsisTransfer.Target(Root,Folder);p.Server=Session.Server.Name;p.Root=Root;p.Folder=Folder;p.Bin=Bin;}
  void Choose(IngestPreset p){
   if(p!=null&&p.ChecksIn&&p.Server!=Server){int at=server.FindStringExact(p.Server);if(at>=0){server.SelectedIndex=at;return;}Opened();Tell("O servidor "+p.Server+" do preset não está cadastrado neste computador.",true);return;}
   Opened();
  }
  // Every Interplay has its own folder, workspace and media folder, and choosing another one asks for the permission again.
  void Opened(){
   string name=Server;Session=open.Find(delegate(InterplaySession s){return s.Server.Name==name;});allow.Checked=false;Tell("",false);
   CheckInPlace place=options.Places.Find(delegate(CheckInPlace p){return p.Server==name;});IngestPreset preset=Presets.Current;
   if(preset!=null&&preset.ChecksIn&&preset.Server==name)place=new CheckInPlace{Root=preset.Root,Folder=preset.Folder,Bin=preset.Bin};
   if(place==null&&(options.CheckInBin==""||Session!=null&&options.CheckInBin.StartsWith(Session.Client.UriRaiz.TrimEnd('/')+"/",StringComparison.OrdinalIgnoreCase)))place=new CheckInPlace{Root=options.CheckInRoot,Folder=options.CheckInFolder,Bin=options.CheckInBin};
   if(place==null)place=new CheckInPlace();root.Text=place.Root;folder.Text=place.Folder==""?IsisTransfer.DefaultFolder:place.Folder;
   Changed();if(Session==null){bins.Open(null,"");Bin="";who.Text="Conecte ao Interplay. A senha não é gravada.";chosen.Text="";Fields();return;}
   who.Text="Conectado a "+Session.Client.Workgroup+(String.IsNullOrEmpty(Session.Client.UsuarioAutenticado)?"":" como "+Session.Client.UsuarioAutenticado);
   bins.Open(Session.Client,Session.Client.Workgroup);string last=place.Bin;Pick(last.StartsWith(Session.Client.UriRaiz.TrimEnd('/')+"/",StringComparison.OrdinalIgnoreCase)?last:null);
  }
  void Connect(){
   InterplayServer s=server.SelectedItem as InterplayServer;if(s==null)throw new InvalidOperationException("Cadastre o servidor na engrenagem da aba Interplay.");
   string account=user.Text.Trim(),secret=password.Text;if(account==""||secret=="")throw new ArgumentException("Digite usuário e senha do Interplay.");
   enter.Enabled=server.Enabled=false;Tell("Conectando a "+s.Name+"…",false);InterplaySession made=null;BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{made=InterplayView.Enter(s,account,secret,view.Transport,view.Diagnostics);};
   w.RunWorkerCompleted+=delegate(object x,RunWorkerCompletedEventArgs e){w.Dispose();if(IsDisposed)return;password.Text="";enter.Enabled=server.Enabled=true;if(e.Error!=null){Tell(e.Error.Message,true);return;}Tell("",false);open.Add(made);options.LastServer=s.Name;options.LastUser=account;Opened();};w.RunWorkerAsync();
  }
  void Accept(){
   IsisTransfer.Target(Root,Folder);if(Session==null||Bin=="")throw new InvalidOperationException("Escolha uma pasta do Interplay.");Session.Client.CriarCheckIn().ValidarDestino(Bin);
   string name=Session.Server.Name;options.Places.RemoveAll(delegate(CheckInPlace p){return p.Server==name;});options.Places.Add(new CheckInPlace{Server=name,Root=Root,Folder=Folder,Bin=Bin});DialogResult=DialogResult.OK;
  }
 }
}
