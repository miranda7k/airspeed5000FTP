using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
namespace AirSpeed {
 static class Program {
  public const string Version=Release.Version;
  [STAThread]static void Main(){Bundled.Warm();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   // An unexpected error in one screen is shown and logged instead of closing the app in the middle of a copy.
   Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){Log.Write("Erro inesperado: "+e.Exception);Theme.Message(e.Exception.Message,"Erro inesperado");};
   AppDomain.CurrentDomain.UnhandledException+=delegate(object s,UnhandledExceptionEventArgs e){Log.Write("Erro fatal: "+e.ExceptionObject);};
   PublishFiles.Sweep();try{Application.Run(new MainForm());}catch(Exception e){Theme.Message(e.Message,"MM Central");}}
 }
 class MainForm:Form {
  readonly Settings settings;readonly TabControl tabs=new DarkTabs();readonly DarkTabs modes=new DarkTabs();readonly IngestView ingest;readonly InterplayHub interplay;readonly Label empty=new Label();
  public MainForm(){settings=Settings.Load();Text="SBT • MM Central";Font=new Font("Segoe UI",9);Size=new Size(1240,820);MinimumSize=new Size(1024,700);StartPosition=FormStartPosition.CenterScreen;Fluid.Remember(this);
   TableLayoutPanel layout=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,BackColor=Color.FromArgb(242,244,247)};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,62));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(layout);
   Label title=new Label{Text="MM Central",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(18,0,0,0),Font=new Font("Segoe UI",16),ForeColor=Color.White,BackColor=Color.FromArgb(30,46,65)};Panel brand=new Panel{Dock=DockStyle.Fill};PictureBox logo=new PictureBox{Image=Theme.Logo(),SizeMode=PictureBoxSizeMode.Zoom,Dock=DockStyle.Left,Width=64,Padding=new Padding(8)};FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Right,AutoSize=true,WrapContents=false,Padding=new Padding(0,12,14,0),Visible=false};Ui.Button(bar,"Gerenciar servidores",Manage);Ui.Button(bar,"Conectar servidor",ConnectSelected);Ui.Button(bar,"Desconectar aba",Disconnect);
   modes.SelectedIndexChanged+=delegate{bar.Visible=modes.SelectedIndex==1;if(modes.SelectedIndex!=2)interplay.Pause();};brand.Controls.Add(title);brand.Controls.Add(bar);brand.Controls.Add(logo);layout.Controls.Add(brand,0,0);
   ingest=new IngestView(){Dock=DockStyle.Fill};interplay=new InterplayHub{Dock=DockStyle.Fill};interplay.Publish=ToEditor;ingest.CheckIns.Hub=interplay;TableLayoutPanel servers=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=1,ColumnCount=1};servers.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));servers.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   modes.Dock=DockStyle.Fill;TabPage first=new TabPage("Ingest"),second=new TabPage("Servidores AirSpeed"),third=new TabPage("Interplay");third.Controls.Add(interplay);first.Controls.Add(ingest);second.Controls.Add(servers);modes.TabPages.Add(first);modes.TabPages.Add(second);modes.TabPages.Add(third);layout.Controls.Add(modes,0,1);
   tabs.Dock=DockStyle.Fill;tabs.Padding=new Point(18,8);Panel workspace=new Panel{Dock=DockStyle.Fill};servers.Controls.Add(workspace,0,0);workspace.Controls.Add(tabs);empty.Text="Conecte um AirSpeed para começar.\nCada servidor terá sua própria aba, fila e log.";empty.TextAlign=ContentAlignment.MiddleCenter;empty.Dock=DockStyle.Fill;workspace.Controls.Add(empty);empty.BringToFront();
   Theme.Apply(this);Shown+=delegate{ingest.CheckIns.Restore();foreach(Profile p in settings.Profiles)if(p.AutoConnect)Open(p);};FormClosing+=delegate(object sender,FormClosingEventArgs e){if(ingest.Busy){e.Cancel=true;Theme.Message("Há uma cópia de cartão em andamento. Cancele ou aguarde antes de fechar.");return;}if(ingest.CheckIns.Busy){e.Cancel=true;Theme.Message("Há check-ins em andamento. Cancele ou aguarde antes de fechar.");return;}if(interplay.Busy){e.Cancel=true;Theme.Message("Há exportações ou transferências do Interplay em andamento. Cancele ou aguarde antes de fechar.");return;}foreach(TabPage tab in tabs.TabPages)if(((ServerView)tab.Controls[0]).Busy||((ServerView)tab.Controls[0]).HasQueue){e.Cancel=true;Theme.Message("Cancele as filas e aguarde as operações antes de fechar.");return;}};
  }
  // Material from the Interplay goes to the timeline of the AirSpeed that is open.
  string ToEditor(List<SourceMedia> media,string name,string mos,int left,int right,bool go){
   if(tabs.SelectedTab==null)return "Conecte um AirSpeed na aba Servidores AirSpeed: o material vai para o Montar e Publicar dele.";
   ServerView view=(ServerView)tabs.SelectedTab.Controls[0];string problem=view.Receive(media,name,mos,left,right);if(problem==""&&go)modes.SelectedIndex=1;return problem;
  }
  void Connect(Profile profile){modes.SelectedIndex=1;Open(profile);}
  void Open(Profile profile){foreach(TabPage page in tabs.TabPages)if(((ServerView)page.Controls[0]).Profile==profile){tabs.SelectedTab=page;return;}empty.Visible=false;TabPage tab=new TabPage(profile.Name);ServerView view=new ServerView(profile,delegate{settings.Save();});view.Dock=DockStyle.Fill;tab.Controls.Add(view);Theme.Apply(tab);tabs.TabPages.Add(tab);tabs.SelectedTab=tab;view.RefreshFiles(profile.FtpPath,null);}
  void Disconnect(){if(tabs.SelectedTab==null)return;ServerView view=(ServerView)tabs.SelectedTab.Controls[0];if(view.Busy||view.HasQueue){Theme.Message("Cancele a fila e aguarde a operação desta aba.");return;}TabPage page=tabs.SelectedTab;tabs.TabPages.Remove(page);page.Dispose();empty.Visible=tabs.TabCount==0;}
  void ConnectSelected(){using(Form f=new Form{Text="Conectar servidor",Size=new Size(400,180),StartPosition=FormStartPosition.CenterParent}){ComboBox list=new FlatCombo{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList};foreach(Profile p in settings.Profiles)list.Items.Add(p);if(list.Items.Count>0)list.SelectedIndex=0;f.Controls.Add(list);FlowLayoutPanel bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=46,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(6)};f.Controls.Add(bottom);Ui.Button(bottom,"Conectar",delegate{if(list.SelectedItem!=null){Connect((Profile)list.SelectedItem);f.Close();}});Theme.Apply(f);f.ShowDialog(this);}}
  void Manage(){using(Form f=new Form{Text="Servidores AirSpeed",Size=new Size(540,400),StartPosition=FormStartPosition.CenterParent}){ListBox list=new ListBox{Dock=DockStyle.Fill};FlowLayoutPanel buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=45};f.Controls.Add(list);f.Controls.Add(buttons);Action reload=delegate{list.Items.Clear();foreach(Profile p in settings.Profiles)list.Items.Add(p);};reload();
    Ui.Button(buttons,"Adicionar",delegate{Profile p=ProfileDialog.Edit(f,null);if(p!=null){settings.Profiles.Add(p);settings.Save();reload();}});
    Ui.Button(buttons,"Editar",delegate{Profile p=list.SelectedItem as Profile;if(p==null)return;foreach(TabPage t in tabs.TabPages)if(((ServerView)t.Controls[0]).Profile==p){Theme.Message("Desconecte este servidor antes de editar o perfil.");return;}Profile updated=ProfileDialog.Edit(f,p);if(updated!=null){settings.Profiles[settings.Profiles.IndexOf(p)]=updated;settings.Save();reload();}});
    Ui.Button(buttons,"Remover",delegate{Profile p=list.SelectedItem as Profile;if(p==null)return;foreach(TabPage t in tabs.TabPages)if(((ServerView)t.Controls[0]).Profile==p){Theme.Message("Desconecte este servidor antes de remover o perfil.");return;}if(Theme.Message("Remover o perfil "+p.Name+"?","Perfis",MessageBoxButtons.YesNo)==DialogResult.Yes){settings.Profiles.Remove(p);settings.Save();reload();}});
    Ui.Button(buttons,"Conectar",delegate{Profile p=list.SelectedItem as Profile;if(p!=null){Connect(p);f.Close();}});Theme.Apply(f);f.ShowDialog(this);}}
 }
 static class Ui {
  // Every button in the app comes from here, so look, timing and error handling stay identical.
  sealed class Look {public Tone Tone;public Glyph Icon;public Look(Tone tone,Glyph icon){Tone=tone;Icon=icon;}}
  static readonly Dictionary<string,Look> Known=new Dictionary<string,Look>{
   {"Atualizar",new Look(Tone.Info,Glyph.Refresh)},
   {"Download",new Look(Tone.Info,Glyph.Download)},
   {"Upload",new Look(Tone.Success,Glyph.Upload)},
   {"Cancelar fila",new Look(Tone.Danger,Glyph.Close)},
   {"Cancelar",new Look(Tone.Secondary,Glyph.Close)},
   {"Adicionar",new Look(Tone.Success,Glyph.Plus)},
   {"Editar",new Look(Tone.Info,Glyph.Edit)},
   {"Remover",new Look(Tone.Danger,Glyph.Remove)},
   {"Gerenciar servidores",new Look(Tone.Secondary,Glyph.Gear)},
   {"Conectar servidor",new Look(Tone.Success,Glyph.Play)},
   {"Conectar",new Look(Tone.Success,Glyph.Play)},
   {"Desconectar aba",new Look(Tone.Danger,Glyph.Close)},
   {"Limpar finalizados",new Look(Tone.Secondary,Glyph.Check)},
   {"Remover pendentes",new Look(Tone.Danger,Glyph.Remove)},
   {"Verificar agora",new Look(Tone.Info,Glyph.Refresh)},
   {"Diagnosticar",new Look(Tone.Secondary,Glyph.Gear)},
   {"Rearmar falhas",new Look(Tone.Warning,Glyph.Refresh)},
   {"Nova regra",new Look(Tone.Success,Glyph.Plus)},
   {"Editar regra",new Look(Tone.Info,Glyph.Edit)},
   {"Incluir existentes",new Look(Tone.Secondary,Glyph.Plus)},
   {"Remover regra",new Look(Tone.Danger,Glyph.Remove)},
   {"Escolher pasta…",new Look(Tone.Secondary,Glyph.Folder)},
   {"Salvar neste AirSpeed",new Look(Tone.Primary,Glyph.Check)},
   {"Salvar",new Look(Tone.Primary,Glyph.Check)},
   {"Prévia FTP",new Look(Tone.Info,Glyph.Play)},
   {"Decodificador…",new Look(Tone.Secondary,Glyph.Gear)},
   {"Sim",new Look(Tone.Primary,Glyph.Check)},
   {"OK",new Look(Tone.Primary,Glyph.Check)},
   {"Fechar",new Look(Tone.Secondary,Glyph.Close)},
  };
  public static FlatButton Button(Control parent,string text,Action click){Look look;return Known.TryGetValue(text,out look)?Button(parent,text,click,look.Tone,look.Icon):Button(parent,text,click,Tone.Secondary,Glyph.None);}
  public static FlatButton Button(Control parent,string text,Action click,Tone tone,Glyph icon){FlatButton b=new FlatButton{Text=text,AutoSize=true,Tone=tone,Icon=icon};b.Click+=delegate{try{click();}catch(Exception e){Theme.Message(e.Message,"MM Central",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};if(parent!=null)parent.Controls.Add(b);return b;}
  public static FlatButton Tool(Control parent,Glyph icon,string tip,Action click){FlatButton b=Button(parent,tip,click,Tone.Ghost,icon);b.AutoSize=false;b.IconOnly=true;b.Size=new Size(34,34);Tips.SetToolTip(b,tip);return b;}
  public static readonly ToolTip Tips=new ToolTip();
  public static ListView List(){return new SmoothList{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,BorderStyle=BorderStyle.None};}
  public static void FillLast(ListView list,int minimum){Fill(list,-1,minimum);}
  // One column takes the free width, so no bare header strip shows at the end of the row. index -1 is the last one.
  public static void Fill(ListView list,int index,int minimum){Action fit=delegate{int at=index<0?list.Columns.Count-1:index;if(at<0||at>=list.Columns.Count)return;int used=0;for(int i=0;i<list.Columns.Count;i++)if(i!=at)used+=list.Columns[i].Width;int width=Math.Max(minimum,list.ClientSize.Width-used);if(list.Columns[at].Width!=width)list.Columns[at].Width=width;};list.SizeChanged+=delegate{fit();};fit();}
  public static string Size(long? value){if(!value.HasValue)return "—";double n=value.Value;string[] units={"B","KB","MB","GB","TB"};int i=0;while(n>=1024&&i<4){n/=1024;i++;}return n.ToString(i==0?"0":"0.##")+" "+units[i];}
 }
 enum QueueState { Pending, Running, Pausing, Paused, Cancelling, Completed, Failed, Cancelled }
 class TransferJob {public QueueState State=QueueState.Pending;public int Priority=1;public long Sequence;public bool Restart,OwnsPartial;public TransferControl Control;public BackgroundWorker Worker;public string TargetKey;public string Local,Remote,Partial;public AutomationRecord Automatic;public bool Upload;public bool OverwriteAllowed;public long Offset;public long? Expected;public DateTime LocalTime;public ListViewItem Row;public int Percent;public long Bytes;public double Seconds;}
 partial class ServerView:UserControl {
  public readonly Profile Profile;readonly Action save;readonly ListView files=Ui.List(),details=Ui.List(),jobs=Ui.List();readonly TextBox log=new TextBox(),search=new TextBox();readonly Label status=new Label(),location=new Label();readonly CheckBox readOnly=new FlatCheck(),live=new FlatCheck();readonly DarkProgress progress=new DarkProgress();readonly Button send,renameClip;
  readonly TabControl sections;readonly List<ClipRow> rows=new List<ClipRow>();readonly Dictionary<string,ClipData> cache=new Dictionary<string,ClipData>();readonly List<TransferJob> pending=new List<TransferJob>(),active=new List<TransferJob>();readonly IClipAssociation association=new AirSpeedAssociation();BackgroundWorker worker;TransferControl control;BackgroundWorker inventoryWorker;TransferControl inventoryControl;bool transferring{get{return active.Count>0;}}DateTime nextInventory=DateTime.UtcNow.AddSeconds(30);string lastInventorySummary="";string current;TreeNode currentNode;public bool Busy{get{return publishing||worker!=null||inventoryWorker!=null||active.Count>0;}}
  public bool HasQueue{get{return pending.Count>0||active.Count>0;}}
  public ServerView(Profile p,Action persist){Profile=p;p.ListFallbackEndpoint="";save=persist;current=p.FtpPath;BackColor=Color.White;
   TableLayoutPanel page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(10)};page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));page.RowStyles.Add(new RowStyle(SizeType.Absolute,46));page.RowStyles.Add(new RowStyle(SizeType.Absolute,32));page.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.RowStyles.Add(new RowStyle(SizeType.Absolute,Grip.Thick));page.RowStyles.Add(new RowStyle(SizeType.Absolute,217));page.RowStyles.Add(new RowStyle(SizeType.Absolute,28));TabControl sections=this.sections=new DarkTabs{Dock=DockStyle.Fill};TabPage library=new TabPage("Arquivos"),automation=new TabPage("Automação");library.Controls.Add(page);automation.Controls.Add(BuildAutomation());sections.TabPages.Add(library);sections.TabPages.Add(automation);sections.TabPages.Add(BuildPublish());Controls.Add(sections);
   FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Fill};page.Controls.Add(actions,0,0);Ui.Button(actions,"Atualizar",delegate{RefreshFiles(current,currentNode);});Ui.Button(actions,"Download",Download);send=Ui.Button(actions,"Upload",Upload);Ui.Button(actions,"Cancelar fila",Cancel);renameClip=Ui.Button(actions,"Nome do clipe…",RenameClip,Tone.Info,Glyph.Edit);renameClip.Enabled=!p.ReadOnly;Ui.Tips.SetToolTip(renameClip,"Alterar o nome do clipe selecionado no AirSpeed. O MOS não muda.");
   readOnly.Text="Somente leitura";readOnly.Checked=p.ReadOnly;readOnly.AutoSize=true;readOnly.Padding=new Padding(8,5,0,0);actions.Controls.Add(readOnly);send.Enabled=!p.ReadOnly;readOnly.CheckedChanged+=delegate{Profile.ReadOnly=readOnly.Checked;send.Enabled=renameClip.Enabled=!Profile.ReadOnly;save();};
   live.Text="Atualizar a cada";live.Checked=p.RefreshEnabled;live.AutoSize=true;live.Padding=new Padding(8,5,0,0);NumericUpDown interval=new NumericUpDown{Minimum=10,Maximum=3600,Value=Math.Max(10,Math.Min(3600,p.RefreshSeconds)),Width=60,Margin=new Padding(3,6,3,3)};actions.Controls.Add(live);actions.Controls.Add(interval);actions.Controls.Add(new Label{Text="s",AutoSize=true,Padding=new Padding(0,8,0,0)});live.CheckedChanged+=delegate{Profile.RefreshEnabled=live.Checked;nextInventory=DateTime.UtcNow;try{save();}catch(Exception ex){Write(ex.Message);}};interval.ValueChanged+=delegate{Profile.RefreshSeconds=(int)interval.Value;nextInventory=DateTime.UtcNow.AddSeconds(Profile.RefreshSeconds);try{save();}catch(Exception ex){Write(ex.Message);}};
   TableLayoutPanel nav=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3};nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,55));nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,200));page.Controls.Add(nav,0,1);location.Text=p.Host+":"+p.Port+"  "+current;location.Dock=DockStyle.Fill;location.AutoEllipsis=true;nav.Controls.Add(location);nav.Controls.Add(new Label{Text="Buscar",Dock=DockStyle.Fill});search.Dock=DockStyle.Fill;search.TextChanged+=delegate{Render();};nav.Controls.Add(search);
   TableLayoutPanel body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1};body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,Grip.Thick));body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,310));body.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.Controls.Add(body,0,2);Grip.Column(body,1,2,220,380,"servidor.detalhes");
   Card inventory=new Card{Title="Arquivos",Dock=DockStyle.Fill};inventory.Controls.Add(files);body.Controls.Add(inventory,0,0);Card metadata=new Card{Title="Detalhes do clipe",Dock=DockStyle.Fill};metadata.Controls.Add(BuildThumbnailDetails());body.Controls.Add(metadata,2,0);details.Columns.Add("Campo",115);details.Columns.Add("Valor",500);
   files.Columns.Add("Nome",235);files.Columns.Add("MOS",95);files.Columns.Add("Tamanho",90);files.Columns.Add("Criação",145);files.Columns.Add("Tipo",135);files.Columns.Add("Gravação / API",190);files.Columns[5].DisplayIndex=1;foreach(string field in new string[]{"Len","ModificationDate","Codec","TransferStatus","IngestStatus","Protect"}){ColumnHeader h=files.Columns.Add(field,0);h.Tag=field;}
   Ui.Fill(files,0,180);Ui.Fill(details,1,120);files.ShowItemToolTips=true;files.SelectedIndexChanged+=delegate{ShowDetails();};files.ColumnClick+=delegate(object sender,ColumnClickEventArgs e){RowSorter old=files.ListViewItemSorter as RowSorter;files.ListViewItemSorter=new RowSorter(e.Column,old!=null&&old.Column==e.Column?!old.Ascending:true);files.Sort();};ContextMenuStrip menu=new ContextMenuStrip();for(int i=6;i<files.Columns.Count;i++){ColumnHeader column=files.Columns[i];ToolStripMenuItem item=new ToolStripMenuItem(column.Text){CheckOnClick=true};item.CheckedChanged+=delegate(object sender,EventArgs e){ToolStripMenuItem selected=(ToolStripMenuItem)sender;column.Width=selected.Checked?140:0;Ui.Fill(files,0,180);};menu.Items.Add(item);}files.ContextMenuStrip=menu;
   currentNode=new TreeNode(p.FtpPath);
   TabControl lower=new DarkTabs{Dock=DockStyle.Fill};page.Controls.Add(lower,0,4);Grip.Row(page,3,4,120,180,"servidor.fila");TabPage queueTab=new TabPage("Fila de transferências"),logTab=new TabPage("Log do servidor");lower.TabPages.Add(queueTab);lower.TabPages.Add(logTab);queueTab.Controls.Add(BuildQueue());log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.Dock=DockStyle.Fill;logTab.Controls.Add(log);
   TableLayoutPanel footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2};footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,210));status.Dock=DockStyle.Fill;progress.Dock=DockStyle.Fill;footer.Controls.Add(status);footer.Controls.Add(progress);page.Controls.Add(footer,0,5);Fluid.Wrap(actions,page,0);Theme.Apply(this);Write("MM Central v"+Program.Version+". Pronto. API GetClipData pode limpar a lista de mudanças do servidor.");
  }
  void Write(string message){if(log.TextLength>200000){log.Select(0,50000);log.SelectedText="";}string text="["+Profile.Name+"] "+message;log.AppendText(DateTime.Now.ToString("HH:mm:ss")+" "+text+Environment.NewLine);Log.Write(text);}
  void Start(Action<BackgroundWorker,TransferControl> work,Action<Exception> finish){if(worker!=null||inventoryWorker!=null){Theme.Message("Esta aba está ocupada; as outras abas continuam disponíveis.");return;}control=new TransferControl();TransferControl token=control;worker=new BackgroundWorker{WorkerReportsProgress=true};worker.DoWork+=delegate(object sender,DoWorkEventArgs e){work((BackgroundWorker)sender,token);};worker.ProgressChanged+=delegate(object sender,ProgressChangedEventArgs e){Action update=e.UserState as Action;if(update!=null)update();};worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){worker.Dispose();worker=null;control=null;finish(e.Error);if(pending.Count>0)NextJob();};worker.RunWorkerAsync();}
  void PauseOnLoginFailure(Exception error){if(error==null||!FtpDiagnostics.Authentication(error))return;live.Checked=false;Cancel();Write("Login recusado: atualização periódica, automação e fila pausadas. Confira o perfil antes de tentar novamente.");}
  void DelayInventoryRetry(){nextInventory=DateTime.UtcNow.AddSeconds(Math.Max(30,Math.Max(Profile.RefreshSeconds,Profile.PollSeconds)));nextPoll=nextInventory;}
  void BackgroundTick(){
   NextJob();
   if(inventoryWorker!=null)return;
   if(!Busy&&Profile.AutomationEnabled&&DateTime.UtcNow>=nextPoll){CheckAutomation();return;}
   if(Profile.RefreshEnabled&&DateTime.UtcNow>=nextInventory&&worker==null)RefreshFiles(current,currentNode);
  }
  void ApplyInventory(string path,IEnumerable<FileEntry> list,IEnumerable<ClipData> clips){
   if(path!=current)return;rows.Clear();cache.Clear();foreach(FileEntry file in list)rows.Add(new ClipRow{File=file});foreach(ClipData clip in clips)cache[clip.Id]=clip;
   currentNode.Nodes.Clear();foreach(ClipRow row in rows)if(row.File.Directory){TreeNode child=currentNode.Nodes.Add(row.File.Name);child.Tag=row.File.Path;}currentNode.Expand();Render();ShowDetails();int count=0,matched=0;foreach(ClipRow row in rows)if(!row.File.Directory){count++;if(row.Clip!=null)matched++;}string summary="Inventário: "+count+" arquivos FTP, "+cache.Count+" clipes API, "+matched+" arquivos associados à API, "+(count-matched)+" sem associação.";if(summary!=lastInventorySummary){Write(summary);lastInventorySummary=summary;}nextInventory=DateTime.UtcNow.AddSeconds(Math.Max(10,Profile.RefreshSeconds));
  }
  public void RefreshFiles(string path,TreeNode node){
   if(inventoryWorker!=null||worker!=null)return;string previousPath=current;TreeNode previousNode=currentNode;current=path;currentNode=node??currentNode;location.Text=Profile.Host+":"+Profile.Port+"  "+current;
   if(!transferring)status.Text="Atualizando inventário…";
   List<FileEntry> snapshot=null;List<ClipData> clips=new List<ClipData>();List<string> warnings=new List<string>();inventoryControl=new TransferControl();TransferControl token=inventoryControl;inventoryWorker=new BackgroundWorker();
   inventoryWorker.DoWork+=delegate{snapshot=new FtpClient(Profile).List(path);token.Check();try{using(ClipApi api=new ClipApi(Profile)){api.Connect();ClipLoader.Load(snapshot,api.Get,delegate{return ClipXml.CollectIds(api.List);},clips.Add,warnings.Add,token.Check);}}catch(Exception ex){token.Check();warnings.Add("API: "+ex.Message);}token.Check();};
   inventoryWorker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){inventoryWorker.Dispose();inventoryWorker=null;inventoryControl=null;nextInventory=DateTime.UtcNow.AddSeconds(Math.Max(10,Profile.RefreshSeconds));
    if(e.Error!=null){DelayInventoryRetry();current=previousPath;currentNode=previousNode;location.Text=Profile.Host+":"+Profile.Port+"  "+current;PauseOnLoginFailure(e.Error);Write("Atualização: "+FtpDiagnostics.Describe(e.Error));if(!transferring)status.Text="Falha na atualização; última lista preservada.";}
    else{ApplyInventory(path,snapshot,clips);foreach(string warning in warnings)Write(warning);if(!transferring)status.Text=DateTime.Now.ToString("HH:mm:ss")+" • "+rows.Count+" entradas FTP • "+cache.Count+" clipes API";}
    if(pending.Count>0)NextJob();
   };inventoryWorker.RunWorkerAsync();
  }
  void Render(){string selected=files.SelectedItems.Count>0?files.SelectedItems[0].Name:null;files.BeginUpdate();files.Items.Clear();ClipJoin.Reconcile(rows,cache.Values,association);List<ClipRow> visible=new List<ClipRow>();visible.AddRange(rows);HashSet<string> matched=new HashSet<string>();foreach(ClipRow row in rows)if(row.Clip!=null)matched.Add(row.Clip.Id);foreach(ClipData clip in cache.Values){ClipRow recording=new ClipRow{Clip=clip};if(!matched.Contains(clip.Id)&&AutomationPlanner.Busy(recording))visible.Add(recording);}

   foreach(ClipRow row in visible){if(row.File!=null&&row.File.Directory)continue;if(row.Name.IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)<0&&(row.File==null||row.File.Name.IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)<0)&&row.VideoId.IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)<0)continue;List<string> values=new List<string>{Shown(row),row.VideoId,Ui.Size(row.File==null?null:row.File.Size),row.Creation,row.Type,row.RecordingState};for(int i=6;i<files.Columns.Count;i++)values.Add(row.Clip==null?"":row.Clip.Get((string)files.Columns[i].Tag));ListViewItem item=new ListViewItem(values.ToArray());item.Tag=row;item.Name=row.File==null?"api:"+row.Clip.Id:row.File.Path;item.ForeColor=row.Clip==null?Theme.Muted:Theme.Text;item.ToolTipText=(row.File!=null?"Arquivo FTP: "+row.File.Name+". ":"")+"O tamanho do MXF exportado pode diferir do tamanho no AirSpeed (reempacotamento e Mark IN/OUT)."+(row.Clip==null?" "+row.Association+" na API.":"");if(row.File!=null&&!row.File.Directory){string thumbnailKey=Thumbnails.Key(Profile,row);if(thumbnailIcons.Images.ContainsKey(thumbnailKey))item.ImageKey=thumbnailKey;}files.Items.Add(item);if(item.Name==selected)item.Selected=true;}files.EndUpdate();}
  // Without a name in the API, the file name is shown instead; the grey text of the row tells them apart.
  static string Shown(ClipRow row){return row.File!=null&&(row.Clip==null||String.IsNullOrWhiteSpace(row.Clip.Get("Name")))?row.File.Name:row.Name;}
  void RenameClip(){
   if(Profile.ReadOnly){Theme.Message("Desmarque Somente leitura para alterar nomes.");return;}
   ClipRow row=files.SelectedItems.Count==1?(ClipRow)files.SelectedItems[0].Tag:null;
   if(row==null||row.Clip==null){Theme.Message("Selecione um clipe que a API do AirSpeed reconhece.");return;}
   string name=AskName(row.Clip.Get("Name"),row.VideoId);if(name==null)return;
   ClipData updated=null;string id=row.Clip.Id,mos=row.VideoId;
   Start(delegate(BackgroundWorker w,TransferControl token){updated=ClipNaming.Apply(Profile,id,name,token);},delegate(Exception error){
    if(error!=null){Write("Nome do MOS "+mos+" não alterado: "+error.Message);Theme.Message("O nome não foi alterado.\n"+error.Message);return;}
    cache[id]=updated;Render();ShowDetails();Write("MOS "+mos+": nome alterado para “"+updated.Get("Name")+"”.");status.Text="Nome do MOS "+mos+" alterado.";
   });
  }
  internal Func<string,string,string> AskName=delegate(string current,string mos){
   using(Form f=new Form{Text="Nome do clipe • MOS "+mos,ClientSize=new Size(440,118),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=new Font("Segoe UI",9)}){
    TextBox box=new TextBox{Text=current,Dock=DockStyle.Top,MaxLength=128};Panel body=new Panel{Dock=DockStyle.Fill,Padding=new Padding(16,18,16,0)};body.Controls.Add(box);f.Controls.Add(body);
    FlowLayoutPanel bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=52,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(8)};f.Controls.Add(bottom);
    FlatButton no=Ui.Button(bottom,"Cancelar",delegate{f.DialogResult=DialogResult.Cancel;}),yes=Ui.Button(bottom,"Gravar no AirSpeed",delegate{ClipNaming.Clean(box.Text);f.DialogResult=DialogResult.OK;},Tone.Primary,Glyph.Check);
    f.AcceptButton=yes;f.CancelButton=no;Theme.Apply(f);return f.ShowDialog()==DialogResult.OK?box.Text:null;
   }
  };
  void ShowDetails(){ShowThumbnail();details.Items.Clear();if(files.SelectedItems.Count==0)return;ClipRow row=(ClipRow)files.SelectedItems[0].Tag;details.Items.Add(new ListViewItem(new string[]{"Associação",row.Association}));if(row.File!=null){details.Items.Add(new ListViewItem(new string[]{"Arquivo FTP",row.File.Name}));details.Items.Add(new ListViewItem(new string[]{"Caminho FTP",row.File.Path}));details.Items.Add(new ListViewItem(new string[]{"Tamanho FTP",Ui.Size(row.File.Size)+(row.File.Size.HasValue?" ("+row.File.Size.Value+" bytes)":"")}));details.Items.Add(new ListViewItem(new string[]{"Tipo",row.Type}));}if(row.Clip==null){details.Items.Add(new ListViewItem(new string[]{"API",row.Association}));return;}details.Items.Add(new ListViewItem(new string[]{"ID interno",row.Clip.Id}));List<string> keys=new List<string>(row.Clip.Fields.Keys);keys.Sort(StringComparer.OrdinalIgnoreCase);foreach(string key in keys)details.Items.Add(new ListViewItem(new string[]{key,row.Clip.Fields[key]}));}
  void Download(){List<ClipRow> selected=new List<ClipRow>();foreach(ListViewItem item in files.SelectedItems){ClipRow row=(ClipRow)item.Tag;if(row.File!=null&&!row.File.Directory)selected.Add(row);}if(selected.Count==0)return;
   using(FolderBrowserDialog dialog=new FolderBrowserDialog()){if(dialog.ShowDialog()!=DialogResult.OK)return;List<string> reserved=new List<string>();foreach(ListViewItem queued in jobs.Items)if(!Terminal(((TransferJob)queued.Tag).State))reserved.Add(((TransferJob)queued.Tag).Local);foreach(ClipRow row in selected){string local=DownloadNames.Destination(dialog.SelectedPath,row,reserved);bool overwrite=File.Exists(local);if(overwrite&&Theme.Message("Substituir "+Path.GetFileName(local)+"?","Download",MessageBoxButtons.YesNo)!=DialogResult.Yes)continue;long offset=0;if(File.Exists(local+".airspeed-part")){if(Theme.Message("Retomar parcial de "+row.File.Name+"? Confirme que a origem não mudou.","REST",MessageBoxButtons.YesNo)!=DialogResult.Yes)continue;offset=new FileInfo(local+".airspeed-part").Length;}reserved.Add(local);if(row.Clip==null||String.IsNullOrWhiteSpace(row.Clip.Get("Name")))Write("Nome da API indisponível; download usará o nome FTP: "+row.File.Name);AddJob(new TransferJob{Local=local,Remote=row.File.Path,Expected=row.File.Size,Offset=offset,OverwriteAllowed=overwrite});}}NextJob();}
  void Upload(){if(Profile.ReadOnly){Theme.Message("Desmarque Somente leitura para habilitar upload.");return;}if(worker!=null||inventoryWorker!=null){Theme.Message("Aguarde a consulta atual antes de enviar.");return;}
   using(OpenFileDialog dialog=new OpenFileDialog{Title="Selecionar um arquivo para "+Profile.Name,Filter="MXF (*.mxf)|*.mxf|Todos os arquivos (*.*)|*.*",Multiselect=false,CheckFileExists=true}){
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;string local=dialog.FileName;FileInfo file=new FileInfo(local);long length=file.Length;DateTime modified=file.LastWriteTimeUtc;List<FileEntry> destination=null;
    Start(delegate(BackgroundWorker w,TransferControl token){destination=new FtpClient(Profile).List(Profile.FtpPath);token.Check();},delegate(Exception error){if(error!=null){PauseOnLoginFailure(error);Write("Não foi possível conferir destino: "+FtpDiagnostics.Describe(error));return;}if(Profile.ReadOnly)return;bool exists=destination.Exists(delegate(FileEntry entry){return String.Equals(entry.Name,file.Name,StringComparison.OrdinalIgnoreCase);});string text="Enviar "+file.Name+" ("+Ui.Size(length)+") para "+Profile.Name+" • "+Profile.Host+Profile.FtpPath+"?"+(exists?"\nO arquivo já existe no AirSpeed e será substituído.":"\nO envio também substituirá um arquivo com esse nome criado antes de começar.")+"\nConfirme que o material é compatível com a importação do AirSpeed.";if(Theme.Message(text,"Upload de um arquivo",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;AddJob(new TransferJob{Upload=true,Local=local,Remote=Profile.FtpPath.TrimEnd('/')+"/"+file.Name,Expected=length,LocalTime=modified});NextJob();});
   }
  }

 }
 class RowSorter:IComparer {public int Column;public bool Ascending;public RowSorter(int column,bool ascending){Column=column;Ascending=ascending;}public int Compare(object x,object y){ListViewItem a=(ListViewItem)x,b=(ListViewItem)y;ClipRow ar=(ClipRow)a.Tag,br=(ClipRow)b.Tag;int result=Column==2?Nullable.Compare<long>(ar.File==null?null:ar.File.Size,br.File==null?null:br.File.Size):String.Compare(a.SubItems[Column].Text,b.SubItems[Column].Text,StringComparison.OrdinalIgnoreCase);return Ascending?result:-result;}}
}
