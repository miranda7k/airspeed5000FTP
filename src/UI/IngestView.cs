using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AirSpeed {
 // Main tab: copies cards to any mounted disk or network share, with verification.
 // Works with no server connected. Everything here runs on the UI thread except the worker bodies.
 class IngestView:UserControl {
  class Clip {public CardRow Card;public string Relative;public long Size;}
  class CardRow {
   public VolumeInfo Volume;public string Root;public CardScan Scan;public string Error;public bool Gone,Waiting;
   public IngestJob Job;public IngestRecord Before;public TransferControl ScanToken=new TransferControl();
   public readonly RowEntry Row=new RowEntry{HasCheck=true};public readonly List<Clip> Clips=new List<Clip>();
  }
  readonly IngestSettings options=IngestStore.Options();
  readonly RowList cards=new RowList{Dock=DockStyle.Fill,Empty="Insira um cartão no leitor.\nEle aparece aqui sozinho."},targets=new RowList{Dock=DockStyle.Fill,Empty="Adicione um ou mais destinos.\nUse dois discos para ter backup."};
  readonly ListView clips=Ui.List(),history=Ui.List();
  readonly Label headline=new Label(),detail=new Label(),preview=new Label(),clipStatus=new Label();
  readonly DarkProgress progress=new DarkProgress{Dock=DockStyle.Fill};readonly StepTrack steps=new StepTrack("Copiar","Verificar","Relatório"){Dock=DockStyle.Fill};
  readonly TextBox operatorName=new TextBox(),camera=new TextBox(),notes=new TextBox(),template=new TextBox();readonly NumericUpDown counter=new NumericUpDown{Minimum=1,Maximum=9999};readonly ComboBox mode=new FlatCombo{DropDownStyle=ComboBoxStyle.DropDownList};
  FlatButton start,pause,cancel;readonly List<Control> locked=new List<Control>();
  readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=200};
  // Replaced in tests so no dialog blocks them.
  public Func<string,bool> Confirm=delegate(string text){return Theme.Message(text,"Ingest",MessageBoxButtons.YesNo)==DialogResult.Yes;};
  BackgroundWorker worker,volumes;TransferControl token;IngestEngine engine;IngestJob current;CardRow currentCard;IngestEngine.FolderCheck check;
  readonly Dictionary<string,long> free=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
  readonly Queue<KeyValuePair<double,long>> samples=new Queue<KeyValuePair<double,long>>();readonly Stopwatch watch=Stopwatch.StartNew();DateTime nextVolumes=DateTime.MinValue;string volumeWarning="";
  List<IngestRecord> records=new List<IngestRecord>();
  public bool AutoDetect=true;
  public bool Busy {get{return worker!=null;}}
  internal readonly CheckInPanel CheckIns=new CheckInPanel{Dock=DockStyle.Fill};DarkTabs lower;FlatButton send;readonly Label sending=Hint(""),plan=Hint("");internal PresetBar Presets;

  public IngestView(){
   TableLayoutPanel page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=1,Padding=new Padding(10)};
   foreach(float w in new float[]{248,Grip.Thick,0,Grip.Thick,272})page.ColumnStyles.Add(w>0?new ColumnStyle(SizeType.Absolute,w):new ColumnStyle(SizeType.Percent,100));page.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   Controls.Add(page);page.Controls.Add(BuildCards(),0,0);page.Controls.Add(BuildCenter(),2,0);page.Controls.Add(BuildTargets(),4,0);Grip.Column(page,1,0,190,440,"ingest.cartoes");Grip.Column(page,3,4,240,440,"ingest.destinos");
   operatorName.Text=options.Operator;camera.Text=options.Camera;template.Text=options.Template;counter.Value=Math.Max(1,Math.Min(9999,options.Counter));mode.SelectedIndex=options.Mode=="Fast"?0:options.Mode=="Double"?2:1;
   foreach(string path in options.Destinations)AddTarget(path);
   foreach(Control c in new Control[]{operatorName,camera,template})c.TextChanged+=delegate{ShowPreview();};counter.ValueChanged+=delegate{ShowPreview();};
   CheckIns.Settings=options;CheckIns.PresetsChanged+=FromCheckIn;ShowPlan();
   LoadHistory();
   clock.Tick+=delegate{Tick();};clock.Start();
   Disposed+=delegate{clock.Dispose();foreach(RowEntry r in cards.Rows)((CardRow)r.Tag).ScanToken.Cancelled=true;if(token!=null)token.Cancelled=true;};
   Refresh2();
  }
  static TableLayoutPanel Stack(params float[] rows){TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=rows.Length,Margin=new Padding(0)};t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foreach(float h in rows)t.RowStyles.Add(h>0?new RowStyle(SizeType.Absolute,h):new RowStyle(SizeType.Percent,100));return t;}
  static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};}
  static Label Hint(string text){return Theme.Keep(new Label{Text=text,Dock=DockStyle.Fill,ForeColor=Theme.Muted,BackColor=Color.Transparent,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0)});}

  Control BuildCards(){
   Card card=new Card{Title="Cartões",Dock=DockStyle.Fill,Margin=new Padding(0)};TableLayoutPanel t=Stack(0,42);card.Controls.Add(t);t.Controls.Add(cards,0,0);
   FlowLayoutPanel bar=Bar();t.Controls.Add(bar,0,1);bar.Padding=new Padding(0,4,0,0);
   Ui.Button(bar,"Escolher pasta…",delegate{string p=Browse("Pasta ou cartão de origem");if(p!=null)AddFolder(p);},Tone.Info,Glyph.Folder);
   Ui.Tool(bar,Glyph.Refresh,"Ler os cartões de novo",Rescan);
   cards.SelectionChanged+=delegate{ShowClips();ShowPreview();};cards.CheckedChanged+=Refresh2;cards.Removed+=RemoveCard;cards.AllowDrop=true;Drop(cards,AddFolder);return card;
  }
  Control BuildTargets(){
   TableLayoutPanel side=Stack(114,0,296);side.Margin=new Padding(0);
   Card kind=new Card{Title="Preset",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};side.Controls.Add(kind,0,0);TableLayoutPanel k=Stack(36,0);kind.Controls.Add(k);
   Presets=new PresetBar(options,"Salvar destinos, verificação, câmera e modelo como preset"){Dock=DockStyle.Fill,Fill=Keep};k.Controls.Add(Presets,0,0);k.Controls.Add(plan,0,1);locked.Add(Presets);Presets.Chosen+=Apply;
   Card card=new Card{Title="Destinos",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};side.Controls.Add(card,0,1);
   TableLayoutPanel t=Stack(0,42);card.Controls.Add(t);t.Controls.Add(targets,0,0);FlowLayoutPanel bar=Bar();bar.Padding=new Padding(0,4,0,0);t.Controls.Add(bar,0,1);
   locked.Add(Ui.Button(bar,"Adicionar destino",delegate{string p=Browse("Disco ou pasta que recebe a cópia");if(p!=null){AddTarget(p);SaveOptions();Refresh2();}},Tone.Success,Glyph.Plus));
   targets.Removed+=delegate(RowEntry r){if(worker!=null)return;targets.Rows.Remove(r);targets.Sync();SaveOptions();Refresh2();};targets.AllowDrop=true;Drop(targets,delegate(string p){if(worker==null){AddTarget(p);SaveOptions();Refresh2();}});
   Card form=new Card{Title="Pasta e verificação",Dock=DockStyle.Fill,Margin=new Padding(0)};side.Controls.Add(form,0,2);
   TableLayoutPanel f=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=8,Margin=new Padding(0)};f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,88));f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));for(int i=0;i<6;i++)f.RowStyles.Add(new RowStyle(SizeType.Absolute,32));f.RowStyles.Add(new RowStyle(SizeType.Absolute,20));f.RowStyles.Add(new RowStyle(SizeType.Percent,100));form.Controls.Add(f);
   mode.Items.AddRange(new object[]{"Rápida (sem verificar)","Segura (relê destino)","Dupla (relê cartão também)"});
   string[] names={"Verificação","Operador","Câmera","Observações","Modelo","Contador"};Control[] fields={mode,operatorName,camera,notes,template,counter};
   for(int i=0;i<names.Length;i++){f.Controls.Add(Hint(names[i]),0,i);fields[i].Dock=DockStyle.Fill;fields[i].Margin=new Padding(0,3,0,3);f.Controls.Add(fields[i],1,i);locked.Add(fields[i]);}
   Ui.Tips.SetToolTip(template,"Campos: {data} {hora} {contador} {cartao} {operador} {camera}. Use \\ para criar subpasta.");Ui.Tips.SetToolTip(mode,"Segura: lê cada arquivo de volta do disco e compara com o cartão (xxHash64).");
   Label title=Hint("O próximo cartão vai para");f.Controls.Add(title,0,6);f.SetColumnSpan(title,2);
   preview.Dock=DockStyle.Fill;preview.Margin=new Padding(0);preview.ForeColor=Theme.GoText;preview.BackColor=Color.Transparent;Theme.Keep(preview);f.Controls.Add(preview,0,7);f.SetColumnSpan(preview,2);
   mode.SelectedIndexChanged+=delegate{Refresh2();};return side;
  }
  Control BuildCenter(){
   TableLayoutPanel t=Stack(212,0);Card top=new Card{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};t.Controls.Add(top,0,0);
   TableLayoutPanel s=Stack(30,24,22,46,0);top.Controls.Add(s);
   headline.Dock=DockStyle.Fill;headline.Margin=new Padding(0);headline.Font=new Font("Segoe UI Semibold",13);headline.AutoEllipsis=true;headline.UseMnemonic=false;s.Controls.Add(headline,0,0);
   detail.Dock=DockStyle.Fill;detail.Margin=new Padding(0);detail.ForeColor=Theme.Muted;detail.BackColor=Color.Transparent;detail.AutoEllipsis=true;detail.UseMnemonic=false;Theme.Keep(detail);s.Controls.Add(detail,0,1);
   progress.Margin=new Padding(0);s.Controls.Add(progress,0,2);steps.Margin=new Padding(0,4,0,0);s.Controls.Add(steps,0,3);
   FlowLayoutPanel bar=Bar();bar.Padding=new Padding(0,6,0,0);s.Controls.Add(bar,0,4);
   start=Ui.Button(bar,"Iniciar ingest",Start,Tone.Success,Glyph.Play);start.Solid=true;
   pause=Ui.Button(bar,"Pausar",TogglePause,Tone.Warning,Glyph.Pause);
   cancel=Ui.Button(bar,"Cancelar ingest",delegate{if(token!=null&&Confirm("Cancelar a cópia?\nO que já foi copiado fica no destino e pode ser retomado.")){if(engine!=null)engine.Paused=false;if(token!=null)token.Cancelled=true;}},Tone.Danger,Glyph.Stop);

   lower=new DarkTabs{Dock=DockStyle.Fill,Margin=new Padding(0)};t.Controls.Add(lower,0,1);TabPage a=new TabPage("Clipes do cartão"),b=new TabPage("Histórico"),i=new TabPage("Check-in no Interplay");lower.TabPages.Add(a);lower.TabPages.Add(b);lower.TabPages.Add(i);i.Controls.Add(CheckIns);CheckIns.Added+=delegate{lower.SelectedTab=i;};CheckIns.Working+=delegate(int n){lower.Rename(i,"Check-in no Interplay"+(n>0?" ("+n+")":""));};
   TableLayoutPanel c=Stack(0,42);a.Controls.Add(c);c.Controls.Add(clips,0,0);clips.Margin=new Padding(0,6,0,0);
   TableLayoutPanel cb=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0),Padding=new Padding(0,4,0,0)};cb.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));cb.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));cb.RowStyles.Add(new RowStyle(SizeType.Percent,100));c.Controls.Add(cb,0,1);
   send=Ui.Button(null,"Check-in no Interplay…",SendClips,Tone.Info,Glyph.Send);cb.Controls.Add(send,0,0);sending.Padding=new Padding(6,0,0,0);cb.Controls.Add(sending,1,0);clips.SelectedIndexChanged+=delegate{ShowSending();};
   foreach(KeyValuePair<string,int> k in new KeyValuePair<string,int>[]{new KeyValuePair<string,int>("Clipe",200),new KeyValuePair<string,int>("Tamanho",80),new KeyValuePair<string,int>("Cópia",150),new KeyValuePair<string,int>("Pasta no cartão",200)})clips.Columns.Add(k.Key,k.Value);
   clips.ShowItemToolTips=true;Ui.FillLast(clips,140);clips.SmallImageList=new ImageList{ImageSize=new Size(1,24)};
   TableLayoutPanel h=Stack(0,42);b.Controls.Add(h);h.Controls.Add(history,0,0);history.Margin=new Padding(0,6,0,0);
   foreach(KeyValuePair<string,int> k in new KeyValuePair<string,int>[]{new KeyValuePair<string,int>("Data",112),new KeyValuePair<string,int>("Cartão",110),new KeyValuePair<string,int>("Resultado",140),new KeyValuePair<string,int>("Arquivos",62),new KeyValuePair<string,int>("Tamanho",74),new KeyValuePair<string,int>("Destinos",220)})history.Columns.Add(k.Key,k.Value);Ui.FillLast(history,160);
   FlowLayoutPanel hb=Bar();hb.Padding=new Padding(0,4,0,0);h.Controls.Add(hb,0,1);Ui.Button(hb,"Abrir pasta",OpenRecord,Tone.Secondary,Glyph.Folder);Ui.Button(hb,"Conferir uma cópia…",CheckFolder,Tone.Info,Glyph.Check);Ui.Button(hb,"Exportar CSV",ExportCsv,Tone.Secondary,Glyph.Download);
   return t;
  }
  string Browse(string text){using(FolderBrowserDialog d=new FolderBrowserDialog{Description=text})return d.ShowDialog(this)==DialogResult.OK?d.SelectedPath:null;}
  static void Drop(Control control,Action<string> add){
   control.DragEnter+=delegate(object s,DragEventArgs e){e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;};
   control.DragDrop+=delegate(object s,DragEventArgs e){string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null)foreach(string p in paths)if(Directory.Exists(p))add(p);};
  }
  // Runs work off the UI thread; done always comes back on it.
  static BackgroundWorker Work(Action work,Action<Exception> done){BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{work();};w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){w.Dispose();done(e.Error);};w.RunWorkerAsync();return w;}

  // ---- Cards -------------------------------------------------------------------------------------
  void Tick(){
   if(AutoDetect&&volumes==null&&DateTime.UtcNow>=nextVolumes)PollVolumes();
   if(worker!=null)Progress();
  }
  void PollVolumes(){
   List<VolumeInfo> found=null;Dictionary<string,long> room=new Dictionary<string,long>();List<string> roots=new List<string>();foreach(RowEntry r in targets.Rows)roots.Add((string)r.Tag);
   volumes=Work(delegate{found=Volumes.Cards();foreach(string r in roots)room[r]=Directory.Exists(r)?Volumes.Free(r):-2;},delegate(Exception e){
    volumes=null;nextVolumes=DateTime.UtcNow.AddSeconds(3);if(IsDisposed)return;
    if(e!=null){if(volumeWarning!=e.Message){volumeWarning=e.Message;Log.Write("Leitura de volumes: "+e.Message);}return;}
    foreach(KeyValuePair<string,long> k in room)free[k.Key]=k.Value;ApplyVolumes(found);
   });
  }
  void ApplyVolumes(List<VolumeInfo> found){
   foreach(RowEntry r in new List<RowEntry>(cards.Rows)){
    CardRow c=(CardRow)r.Tag;if(c.Volume==null||c.Gone||c==currentCard)continue;
    if(found.Exists(delegate(VolumeInfo v){return v.Key==c.Volume.Key;}))continue;
    c.Gone=true;c.ScanToken.Cancelled=true;c.Waiting=false;
    // A copied card stays listed after it is removed: its result can still be read.
    if(c.Job==null)cards.Rows.Remove(r);else r.Checked=false;
   }
   foreach(VolumeInfo v in found){
    // A destination drive is never offered as a card.
    bool target=false;foreach(RowEntry r in targets.Rows)if(String.Equals(Path.GetPathRoot((string)r.Tag),v.Root,StringComparison.OrdinalIgnoreCase))target=true;
    if(target||cards.Rows.Exists(delegate(RowEntry r){CardRow c=(CardRow)r.Tag;return !c.Gone&&(c.Volume!=null?c.Volume.Key==v.Key:String.Equals(c.Root,v.Root,StringComparison.OrdinalIgnoreCase));}))continue;
    AddCard(v.Root,v);
   }
   cards.Sync();Refresh2();
  }
  public void AddFolder(string path){
   foreach(RowEntry r in cards.Rows){CardRow c=(CardRow)r.Tag;if(!c.Gone&&String.Equals(c.Root.TrimEnd('\\'),path.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)){cards.Selected=r;return;}}
   AddCard(path,null);
  }
  void AddCard(string root,VolumeInfo volume){CardRow c=new CardRow{Root=root,Volume=volume};c.Row.Tag=c;c.Row.Title=volume!=null&&!String.IsNullOrEmpty(volume.Label)?volume.Label:CardScan.NameOf(root);cards.Rows.Add(c.Row);cards.Sync();if(cards.Selected==null)cards.Selected=c.Row;ReadCard(c);}
  void ReadCard(CardRow c){
   c.ScanToken.Cancelled=true;TransferControl t=c.ScanToken=new TransferControl();c.Scan=null;c.Error=null;c.Clips.Clear();CardScan scan=null;
   Work(delegate{scan=CardScan.Read(c.Root,t);},delegate(Exception e){
    if(IsDisposed||t.Cancelled||c.ScanToken!=t)return;
    if(e!=null)c.Error=e.Message;else{
     c.Scan=scan;c.Before=Find(scan.Fingerprint);
     // Cards are ticked when they hold camera media that this computer has not copied yet.
     c.Row.Checked=c.Before==null&&scan.Files.Count>0&&(c.Volume==null||scan.Camera!=""||scan.Clips.Count>0);
     Dictionary<string,long> sizes=new Dictionary<string,long>();foreach(CardFile f in scan.Files)sizes[f.Relative]=f.Size;
     foreach(string name in scan.Clips)c.Clips.Add(new Clip{Card=c,Relative=name,Size=sizes[name]});
    }
    if(cards.Selected==c.Row)ShowClips();ShowPreview();Refresh2();
   });Refresh2();
  }
  IngestRecord Find(string fingerprint){if(fingerprint=="")return null;for(int i=records.Count-1;i>=0;i--)if(records[i].Complete&&records[i].Fingerprint==fingerprint)return records[i];return null;}
  void Rescan(){if(worker!=null)throw new InvalidOperationException("Aguarde o ingest terminar.");foreach(RowEntry r in new List<RowEntry>(cards.Rows)){CardRow c=(CardRow)r.Tag;if((c.Job==null||!c.Job.Ok)&&!c.Gone)ReadCard(c);}nextVolumes=DateTime.MinValue;}
  void RemoveCard(RowEntry r){
   CardRow c=(CardRow)r.Tag;if(c==currentCard||c.Waiting)return;
   c.ScanToken.Cancelled=true;
   // A mounted card would come straight back, so it only leaves the list unticked.
   if(c.Volume!=null&&!c.Gone&&c.Job==null){r.Checked=false;Refresh2();return;}
   cards.Rows.Remove(r);cards.Sync();ShowClips();Refresh2();
  }
  void AddTarget(string path){foreach(RowEntry r in targets.Rows)if(String.Equals(((string)r.Tag).TrimEnd('\\'),path.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return;string name=Path.GetFileName(path.TrimEnd('\\','/'));targets.Rows.Add(new RowEntry{Title=name==""?path:name,Sub=path,Tag=path});targets.Sync();nextVolumes=DateTime.MinValue;}
  // ---- Presets -----------------------------------------------------------------------------------
  void Keep(IngestPreset p){p.Destinations.Clear();foreach(RowEntry r in targets.Rows)p.Destinations.Add((string)r.Tag);p.Camera=camera.Text.Trim();p.Template=template.Text.Trim()==""?IngestNames.Default:template.Text.Trim();p.Mode=Mode.ToString();}
  void Apply(IngestPreset p){
   if(p!=null&&p.Copies&&worker==null){
    targets.Rows.Clear();foreach(string d in p.Destinations)AddTarget(d);targets.Sync();camera.Text=p.Camera;template.Text=p.Template;mode.SelectedIndex=p.Mode=="Fast"?0:p.Mode=="Double"?2:1;
   }
   SaveOptions();ShowPlan();ShowPreview();Refresh2();
  }
  // A preset born in the check-in window also keeps what this tab shows; another one chosen there is used here as well.
  void FromCheckIn(){
   IngestPreset before=Presets.Current;Presets.Reload();IngestPreset p=Presets.Current;
   if(p!=null&&!p.Copies){Keep(p);SaveOptions();}else if(p!=before&&p!=null&&worker==null){Apply(p);return;}
   ShowPlan();
  }
  void ShowPlan(){
   IngestPreset p=Presets.Current;plan.Text=p==null?(options.Presets.Count==0?"Use + para guardar o que está na tela":"Escolha um preset ou preencha abaixo"):p.ChecksIn?"Check-in em "+p.Server+" • "+p.Place:"Check-in: salve na janela de envio";Ui.Tips.SetToolTip(plan,plan.Text);
  }
  void SaveOptions(){options.Destinations.Clear();foreach(RowEntry r in targets.Rows)options.Destinations.Add((string)r.Tag);options.Operator=operatorName.Text.Trim();options.Camera=camera.Text.Trim();options.Template=template.Text.Trim();options.Counter=(int)counter.Value;options.Mode=Mode.ToString();IngestStore.Save(options);}
  IngestMode Mode {get{return mode.SelectedIndex==0?IngestMode.Fast:mode.SelectedIndex==2?IngestMode.Double:IngestMode.Safe;}}
  string CameraOf(CardScan scan){return camera.Text.Trim()!=""?camera.Text.Trim():scan==null?"":scan.Camera;}
  static bool Resumes(CardRow c){return c!=null&&c.Job!=null&&!c.Job.Ok&&c.Job.Folder!=""&&c.Scan!=null&&c.Job.Card.Fingerprint==c.Scan.Fingerprint;}
  string FolderFor(CardRow c,int number){
   // Repeating a card that stopped half way goes back to the same folder and resumes.
   if(Resumes(c))return c.Job.Folder;
   return IngestNames.Folder(template.Text,c==null?"CARTAO":c.Scan==null?c.Row.Title:c.Scan.Name,operatorName.Text,CameraOf(c==null?null:c.Scan),number,DateTime.Now);
  }
  void ShowPreview(){try{preview.ForeColor=Theme.GoText;preview.Text=FolderFor(cards.Selected==null?null:(CardRow)cards.Selected.Tag,(int)counter.Value);}catch(FormatException e){preview.ForeColor=Theme.WarningText;preview.Text=e.Message;}}

  // ---- Ingest ------------------------------------------------------------------------------------
  public void Start(){
   if(worker!=null)return;
   List<CardRow> todo=new List<CardRow>();foreach(RowEntry r in cards.Rows){CardRow c=(CardRow)r.Tag;if(r.Checked&&!c.Gone&&c.Scan!=null)todo.Add(c);}
   if(todo.Count==0)throw new InvalidOperationException("Marque ao menos um cartão já lido.");
   if(targets.Rows.Count==0)throw new InvalidOperationException("Adicione ao menos um destino.");
   StringBuilder ask=new StringBuilder();
   foreach(CardRow c in todo)if(c.Before!=null)ask.AppendLine(c.Scan.Name+" já foi copiado em "+c.Before.When.ToString("dd/MM/yyyy HH:mm")+" para "+(c.Before.Destinations.Count>0?c.Before.Destinations[0].Path:c.Before.Folder)+".");
   if(ask.Length>0)ask.AppendLine("Copiar de novo?");
   if(ask.Length>0&&!Confirm(ask.ToString()))return;
   List<IngestJob> jobs=new List<IngestJob>();int number=(int)counter.Value;
   foreach(CardRow c in todo){
    bool again=Resumes(c);
    IngestJob j=new IngestJob{Card=c.Scan,Mode=Mode,Folder=FolderFor(c,number),Operator=operatorName.Text.Trim(),Camera=CameraOf(c.Scan),Notes=notes.Text.Trim()};if(!again)number++;
    foreach(RowEntry r in targets.Rows)j.Targets.Add(new IngestTarget{Root=(string)r.Tag});jobs.Add(j);
   }
   SaveOptions();for(int i=0;i<todo.Count;i++){todo[i].Job=jobs[i];todo[i].Waiting=true;}
   token=new TransferControl();engine=new IngestEngine(token);steps.Reset();
   RunNext(todo,0);
  }
  // One card at a time: two cards on the same disk would only fight for it.
  void RunNext(List<CardRow> todo,int index){
   if(index>=todo.Count||token.Cancelled){
    foreach(CardRow c in todo)if(c.Waiting){c.Waiting=false;c.Job=null;}
    bool stopped=token.Cancelled;token=null;engine=null;current=null;currentCard=null;progress.Value=stopped?0:100;
    ShowPreview();Refresh2();return;
   }
   CardRow card=todo[index];IngestJob job=card.Job;current=job;currentCard=card;card.Waiting=false;samples.Clear();IngestEngine run=engine;TransferControl t=token;
   worker=Work(delegate{
    // Read the list again: the card may have changed since it was inserted.
    CardScan fresh=CardScan.Read(card.Root,t);if(fresh.Fingerprint!=job.Card.Fingerprint)job.Card=fresh;run.Run(job);
   },delegate(Exception e){
    worker=null;if(IsDisposed)return;card.Scan=job.Card;
    bool wrote=false;foreach(IngestTarget x in job.Targets)if(x.Copied>0)wrote=true;
    if(e!=null&&!(e is OperationCanceledException)){job.Phase=IngestPhase.Failed;job.Message=e.Message;}else if(e!=null)job.Phase=IngestPhase.Cancelled;
    if(e==null||wrote)try{IngestStore.Add(IngestStore.Record(job));LoadHistory();}catch(Exception x){Log.Write("Histórico do ingest não gravado: "+x.Message);}
    // Nothing was written: the number and the folder stay free for the next try.
    if(!wrote&&e!=null){job.Folder="";}
    else if(counter.Value<counter.Maximum&&job.Folder==NumberedFolder(job))counter.Value++;
    try{SaveOptions();}catch(IOException x){Log.Write("Opções do ingest não salvas: "+x.Message);}
    if(job.Ok){card.Row.Checked=false;card.Before=Find(job.Card.Fingerprint);}
    Log.Write("Ingest "+job.Card.Name+": "+job.Outcome+(job.Message!=""?" • "+job.Message:""));
    Refresh2();RunNext(todo,index+1);
   });
   Refresh2();
  }
  string NumberedFolder(IngestJob j){try{return IngestNames.Folder(template.Text,j.Card.Name,operatorName.Text,j.Camera,(int)counter.Value,j.Started.ToLocalTime());}catch(FormatException){return "";}}
  void TogglePause(){if(engine==null)return;engine.Paused=!engine.Paused;Refresh2();}
  static int PercentOf(IngestJob j,IngestTarget t){if(j.Card.Bytes==0)return j.Phase==IngestPhase.Done?100:0;long done=Interlocked.Read(ref t.Copied)+(j.Mode==IngestMode.Fast?0:Interlocked.Read(ref t.Verified));return (int)Math.Min(100,done*100/(j.Card.Bytes*(j.Mode==IngestMode.Fast?1:2)));}
  static long Units(IngestJob j){return j.Card.Bytes*(j.Mode==IngestMode.Fast?1:j.Mode==IngestMode.Safe?2:3);}
  static long DoneOf(IngestJob j){long copied=0,verified=0;foreach(IngestTarget t in j.Targets){copied+=Interlocked.Read(ref t.Copied);verified+=Interlocked.Read(ref t.Verified);}int n=Math.Max(1,j.Targets.Count);return copied/n+(j.Mode==IngestMode.Fast?0:verified/n)+(j.Mode==IngestMode.Double?Interlocked.Read(ref j.Reread):0);}

  void Progress(){
   if(check!=null){long total=Math.Max(1,check.Total);progress.Value=(int)(Interlocked.Read(ref check.Done)*100/total);return;}
   if(worker!=null&&current!=null){
    IngestJob j=current;long done=DoneOf(j),total=Math.Max(1,Units(j));progress.Value=(int)(done*100/total);
    double now=watch.Elapsed.TotalSeconds;samples.Enqueue(new KeyValuePair<double,long>(now,done));while(samples.Count>1&&now-samples.Peek().Key>4)samples.Dequeue();
    double span=now-samples.Peek().Key,speed=span>.5?(done-samples.Peek().Value)/span:0;
    string phase=engine!=null&&engine.Paused?"Pausado":j.Phase==IngestPhase.Verifying?(j.Mode==IngestMode.Fast?"Conferindo tamanhos":"Verificando"):j.Phase==IngestPhase.Rereading?"Relendo o cartão":j.Phase==IngestPhase.Writing?"Gravando relatório":"Copiando";
    headline.Text=phase+" "+j.Card.Name+" • "+Math.Min(100,done*100/total)+"%";
    detail.Text=(speed>0&&!engine.Paused?Ui.Size((long)speed)+"/s • faltam "+TimeSpan.FromSeconds(Math.Min(359999,(total-done)/speed)).ToString(@"hh\:mm\:ss")+" • ":"")+j.Current;
    int at=j.Phase==IngestPhase.Verifying||j.Phase==IngestPhase.Rereading?1:j.Phase==IngestPhase.Writing?2:0;if(steps.State(at)!=StepState.Active)steps.Set(at,StepState.Active);
    ShowRows();ShowClipStates();
   }
  }
  // ---- Everything the rows and buttons show ------------------------------------------------------
  void ShowRows(){
   foreach(RowEntry r in cards.Rows){
    CardRow c=(CardRow)r.Tag;IngestJob j=c.Job;r.Percent=-1;r.NoteColor=null;r.Badge="";r.BadgeColor=Theme.Muted;
    if(c.Scan!=null){r.Title=c.Scan.Name;r.Sub=Ui.Size(c.Scan.Bytes)+" • "+c.Scan.Files.Count+" arquivos • "+c.Scan.Clips.Count+" clipes";r.Note=c.Scan.Camera!=""?c.Scan.Camera+" • "+c.Root:c.Root;}
    else{r.Sub=c.Root;r.Note=c.Error??"Lendo a estrutura…";if(c.Error!=null){r.NoteColor=Theme.DangerText;r.Badge="Erro";r.BadgeColor=Theme.Danger;}}
    if(c.Before!=null&&j==null){r.Badge="Já copiado";r.BadgeColor=Theme.Warning;r.Note="Copiado em "+c.Before.When.ToString("dd/MM HH:mm")+(c.Before.Verified?" • verificado":" • sem verificação");r.NoteColor=Theme.WarningText;}
    if(j==null||c.Waiting||c==currentCard&&worker!=null)r.Mark=RowMark.None;
    if(j==null)continue;
    if(c.Waiting){r.Badge="Na fila";continue;}
    if(c==currentCard&&worker!=null){r.Percent=DoneOf(j)*100.0/Math.Max(1,Units(j));bool verify=j.Phase!=IngestPhase.Copying&&j.Phase!=IngestPhase.Waiting;r.Badge=engine!=null&&engine.Paused?"Pausado":verify?"Verificando":"Copiando";r.BadgeColor=engine!=null&&engine.Paused?Theme.Warning:Theme.Accent;continue;}
    int errors=0;foreach(IngestTarget t in j.Targets)errors+=t.ErrorCount;
    r.Mark=j.Verified&&j.Ok?RowMark.Done:j.Ok?RowMark.Warning:j.Phase==IngestPhase.Cancelled?RowMark.None:RowMark.Failed;
    r.Badge=j.Ok?(j.Verified?"Verificado":"Só copiado"):j.Phase==IngestPhase.Cancelled?"Cancelado":"Falhou";r.BadgeColor=j.Verified?Theme.Success:j.Ok||j.Phase==IngestPhase.Cancelled?Theme.Warning:Theme.Danger;
    if(j.Ok)r.Note=c.Gone?"Cartão removido • cópia em "+j.Folder:"Cópia em "+j.Folder;else{r.Note=j.Message!=""?j.Message:errors+" erro(s) • veja o relatório no destino";r.NoteColor=j.Phase==IngestPhase.Cancelled?Theme.WarningText:Theme.DangerText;}
   }
   for(int i=0;i<targets.Rows.Count;i++){
    RowEntry r=targets.Rows[i];long room;r.Removable=worker==null;r.Percent=-1;r.Badge="";r.NoteColor=null;
    if(!free.TryGetValue((string)r.Tag,out room))r.Note="Consultando espaço…";else if(room==-2){r.Note="Destino indisponível";r.NoteColor=Theme.DangerText;}else r.Note=room<0?"Espaço livre desconhecido":Ui.Size(room)+" livres";
    if(current==null||worker==null)continue;IngestTarget t=null;foreach(IngestTarget x in current.Targets)if(x.Root==(string)r.Tag)t=x;if(t==null)continue;
    r.Percent=PercentOf(current,t);r.Badge=t.ErrorCount>0?t.ErrorCount+" erro(s)":t.Phase==IngestPhase.Verifying?"Verificando":"Copiando";r.BadgeColor=t.ErrorCount>0?Theme.Danger:Theme.Accent;
   }
   Taskbar.Report(cards,worker==null||current==null?-1:DoneOf(current)*1.0/Math.Max(1,Units(current)));cards.Sync();targets.Sync();
  }
  void Refresh2(){
   if(start==null)return;ShowRows();
   int ready=0;foreach(RowEntry r in cards.Rows){CardRow c=(CardRow)r.Tag;if(r.Checked&&!c.Gone&&c.Scan!=null)ready++;}
   bool running=worker!=null&&check==null;
   start.Enabled=worker==null&&ready>0&&targets.Rows.Count>0;pause.Enabled=cancel.Enabled=worker!=null;pause.Text=engine!=null&&engine.Paused?"Continuar":"Pausar";pause.Icon=engine!=null&&engine.Paused?Glyph.Play:Glyph.Pause;pause.Tone=engine!=null&&engine.Paused?Tone.Success:Tone.Warning;
   foreach(Control c in locked)c.Enabled=worker==null;
   if(worker==null)Idle(ready);
   ShowClipStates();
  }
  void Idle(int ready){
   CardRow last=currentCard;if(last==null)foreach(RowEntry r in cards.Rows)if(((CardRow)r.Tag).Job!=null)last=(CardRow)r.Tag;
   if(last!=null&&last.Job!=null&&ready==0){
    IngestJob j=last.Job;headline.Text=j.Card.Name+" • "+j.Outcome;
    detail.Text=j.Ok?j.Card.Files.Count+" arquivos em "+j.Targets.Count+" destino(s) • "+(j.Finished-j.Started).ToString(@"hh\:mm\:ss")+(j.Targets.Exists(delegate(IngestTarget t){return t.CacheUsed;})&&j.Verified?" • um destino não permitiu leitura fora do cache":""):j.Message!=""?j.Message:"Repita para copiar só o que faltou. Os motivos estão no relatório do destino.";
    if(j.Ok){for(int i=0;i<3;i++)if(steps.State(i)!=StepState.Done)steps.Set(2,StepState.Done);}
    return;
   }
   progress.Value=0;headline.Text=ready>0?ready+(ready==1?" cartão pronto":" cartões prontos")+" para copiar":"Nenhum cartão marcado";
   detail.Text=targets.Rows.Count==0?"Adicione um destino para começar.":ready>0?"Verificação "+mode.Text.ToLowerInvariant()+" • "+targets.Rows.Count+" destino(s). O cartão nunca é alterado.":"Insira um cartão ou escolha uma pasta.";
  }
  // ---- Clips -------------------------------------------------------------------------------------
  void ShowClips(){
   clips.BeginUpdate();clips.Items.Clear();CardRow c=cards.Selected==null?null:(CardRow)cards.Selected.Tag;
   if(c!=null)foreach(Clip x in c.Clips){int cut=x.Relative.LastIndexOf('\\');clips.Items.Add(new ListViewItem(new string[]{x.Relative.Substring(cut+1),Ui.Size(x.Size),"",cut<0?"":x.Relative.Substring(0,cut)}){Tag=x,ToolTipText=x.Relative});}
   clips.EndUpdate();ShowClipStates();
  }
  // ---- Check-in ----------------------------------------------------------------------------------
  List<Clip> Chosen(){List<Clip> l=new List<Clip>();foreach(ListViewItem i in clips.Items)if(i.Selected||clips.SelectedItems.Count==0)l.Add((Clip)i.Tag);return l;}
  void ShowSending(){int n=clips.SelectedItems.Count,all=clips.Items.Count;string text=all==0?"":n==0?(all==1?"O clipe da lista":"Todos os "+all+" clipes. Selecione para enviar só alguns."):n==1?"1 clipe selecionado":n+" clipes selecionados";if(sending.Text!=text)sending.Text=text;if(send.Enabled!=(all>0))send.Enabled=all>0;}
  // The verified copy is preferred: the card can leave the reader while the clips are converted.
  static string FileOf(Clip x){
   IngestJob j=x.Card.Job;if(j!=null&&j.Ok&&j.Folder!="")foreach(IngestTarget t in j.Targets)if(!String.IsNullOrEmpty(t.Folder)&&!t.Bad(x.Relative)){string p=IngestEngine.Disk(t.Folder,x.Relative);if(File.Exists(p)&&new FileInfo(p).Length==x.Size)return p;}
   string card=IngestEngine.Disk(x.Card.Root,x.Relative);return !x.Card.Gone&&File.Exists(card)?card:null;
  }
  internal List<CheckInClip> ToCheckIn(out string note){
   List<CheckInClip> list=new List<CheckInClip>();int lost=0,card=0;note="";
   foreach(Clip x in Chosen()){
    if(worker!=null&&(x.Card==currentCard||x.Card.Waiting))throw new InvalidOperationException("Aguarde a cópia deste cartão terminar.");
    string p=FileOf(x);if(p==null){lost++;continue;}if(p==IngestEngine.Disk(x.Card.Root,x.Relative))card++;list.Add(CheckInPanel.Clip(p));
   }
   if(lost>0)throw new InvalidOperationException((lost==1?"Um clipe não está":lost+" clipes não estão")+" nem no cartão nem na cópia. Recoloque o cartão ou conecte o disco da cópia.");
   if(list.Count==0)throw new InvalidOperationException("Escolha ao menos um clipe.");
   if(card>0)note="Lendo direto do cartão, que ainda não foi copiado. Não o retire até terminar.";return list;
  }
  void SendClips(){string note;List<CheckInClip> list=ToCheckIn(out note);CheckIns.Ask(list,note);}
  void ShowClipStates(){
   ShowSending();
   foreach(ListViewItem i in clips.Items){
    Clip x=(Clip)i.Tag;IngestJob j=x.Card.Job;string text="Ainda não copiado";Color ink=Theme.Muted;
    if(j!=null&&x.Card.Waiting)text="Na fila";
    else if(j!=null&&x.Card==currentCard&&worker!=null){text="Em andamento";ink=Theme.AccentText;}
    else if(j!=null&&j.Targets.Exists(delegate(IngestTarget t){return t.Bad(x.Relative);})){text="Falhou";ink=Theme.DangerText;}
    else if(j!=null&&j.Ok){text=j.Verified?"Verificado":"Só copiado";ink=j.Verified?Theme.GoText:Theme.WarningText;}
    else if(j!=null){text="Incompleto";ink=Theme.WarningText;}
    if(i.SubItems[2].Text!=text)i.SubItems[2].Text=text;if(i.ForeColor!=ink)i.ForeColor=ink;
   }
  }

  // ---- History -----------------------------------------------------------------------------------
  void LoadHistory(){
   try{records=IngestStore.History();}catch(Exception e){Log.Write("Histórico do ingest ilegível: "+e.Message);}
   history.BeginUpdate();history.Items.Clear();for(int i=records.Count-1;i>=0&&history.Items.Count<500;i--){IngestRecord r=records[i];List<string> to=new List<string>();foreach(IngestDestinationRecord d in r.Destinations)to.Add(d.Path+(d.Ok?"":" (com erros)"));ListViewItem row=new ListViewItem(new string[]{r.When.ToString("dd/MM/yyyy HH:mm"),r.Card,r.Result,r.Files.ToString(),Ui.Size(r.Bytes),String.Join(" • ",to.ToArray())}){Tag=r,ForeColor=r.Verified?Theme.GoText:r.Complete?Theme.WarningText:Theme.DangerText};history.Items.Add(row);}history.EndUpdate();
  }
  void OpenRecord(){if(history.SelectedItems.Count==0)throw new InvalidOperationException("Selecione um ingest na lista.");foreach(IngestDestinationRecord d in ((IngestRecord)history.SelectedItems[0].Tag).Destinations)if(Directory.Exists(d.Path)){Process.Start("explorer.exe","\""+d.Path+"\"");return;}throw new DirectoryNotFoundException("Nenhum destino deste ingest está acessível agora.");}
  static string Csv(object v){string s=v==null?"":v.ToString();if(s.Length>0&&"=+-@".IndexOf(s[0])>=0)s="'"+s;return "\""+s.Replace("\"","\"\"")+"\"";}
  void ExportCsv(){using(SaveFileDialog d=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="ingest-"+DateTime.Now.ToString("yyyy-MM-dd")+".csv"}){if(d.ShowDialog(this)!=DialogResult.OK)return;StringBuilder s=new StringBuilder("Data;Cartão;Resultado;Arquivos;Clipes;Bytes;Segundos;Operador;Câmera;Origem;Destinos;Observações\r\n");foreach(IngestRecord r in records){List<string> to=new List<string>();foreach(IngestDestinationRecord x in r.Destinations)to.Add(x.Path+(x.Ok?"":" (com erros)"));s.Append(String.Join(";",new string[]{Csv(r.When.ToString("dd/MM/yyyy HH:mm:ss")),Csv(r.Card),Csv(r.Result),r.Files.ToString(),r.Clips.ToString(),r.Bytes.ToString(),r.Seconds.ToString("0"),Csv(r.Operator),Csv(r.Camera),Csv(r.Source),Csv(String.Join(" | ",to.ToArray())),Csv(r.Notes)})).Append("\r\n");}File.WriteAllText(d.FileName,s.ToString(),new UTF8Encoding(true));}}
  void CheckFolder(){
   if(worker!=null)throw new InvalidOperationException("Aguarde o ingest terminar.");string path=Browse("Pasta copiada, com a lista .xxh ou .mhl");if(path==null)return;
   IngestEngine.FolderCheck result=check=new IngestEngine.FolderCheck();token=new TransferControl();IngestEngine run=engine=new IngestEngine(token);headline.Text="Conferindo "+Path.GetFileName(path);detail.Text=path;
   worker=Work(delegate{run.Check(path,result);},delegate(Exception e){
    worker=null;check=null;token=null;engine=null;if(IsDisposed)return;Refresh2();
    if(e is OperationCanceledException)return;StringBuilder s=new StringBuilder();
    if(e!=null)s.Append(e.Message);else{s.Append(result.Errors.Count==0?"Tudo confere: ":"Há diferenças: ").Append(result.Good).Append(" de ").Append(result.Files).Append(" arquivos iguais à lista ").Append(result.List).Append(".\r\n");foreach(IngestError x in result.Errors)s.Append("\r\n").Append(x.File).Append(": ").Append(x.Message);}
    Theme.Message(s.ToString(),"Conferência");
   });Refresh2();
  }
 }
}
