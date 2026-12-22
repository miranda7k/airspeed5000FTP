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
 // Main tab: copies cards with verification and sends the chosen clips to Interplay through an AirSpeed.
 // Works with no server connected. Everything here runs on the UI thread except the worker bodies.
 class IngestView:UserControl {
  class Clip {public CardRow Card;public string Relative;public long Size;public string VideoId;public bool Checked;public InterplayItem Sent;public ListViewItem Row;}
  class CardRow {
   public VolumeInfo Volume;public string Root;public CardScan Scan;public string Error;public bool Gone,Waiting;
   public IngestJob Job;public IngestRecord Before;public TransferControl ScanToken=new TransferControl();
   public readonly RowEntry Row=new RowEntry{HasCheck=true};public readonly List<Clip> Clips=new List<Clip>();
  }
  readonly Settings settings;readonly Action save;readonly IngestSettings options=IngestStore.Options();
  readonly RowList cards=new RowList{Dock=DockStyle.Fill,Empty="Insira um cartão no leitor.\nEle aparece aqui sozinho."},targets=new RowList{Dock=DockStyle.Fill,Empty="Adicione um ou mais destinos.\nUse dois discos para ter backup."};
  readonly ListView clips=Ui.List(),history=Ui.List();
  readonly Label headline=new Label(),detail=new Label(),preview=new Label(),clipStatus=new Label();
  readonly DarkProgress progress=new DarkProgress{Dock=DockStyle.Fill};readonly StepTrack steps=new StepTrack("Copiar","Verificar","Relatório","Converter","Enviar","Interplay"){Dock=DockStyle.Fill};
  readonly TextBox operatorName=new TextBox(),camera=new TextBox(),notes=new TextBox(),template=new TextBox();readonly NumericUpDown counter=new NumericUpDown{Minimum=1,Maximum=9999};readonly ComboBox mode=new FlatCombo{DropDownStyle=ComboBoxStyle.DropDownList},server=new FlatCombo{DropDownStyle=ComboBoxStyle.DropDownList,Width=190};
  readonly CheckBox after=new FlatCheck{Text="Depois, enviar marcados",AutoSize=true};
  FlatButton start,pause,cancel,send,stopSend;readonly List<Control> locked=new List<Control>();
  readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=200};
  // Replaced in tests so no dialog blocks them.
  public Func<string,bool> Confirm=delegate(string text){return Theme.Message(text,"Ingest",MessageBoxButtons.YesNo)==DialogResult.Yes;};
  BackgroundWorker worker,sender,volumes;TransferControl token,sendToken;IngestEngine engine;IngestJob current;CardRow currentCard;IngestEngine.FolderCheck check;
  readonly Dictionary<string,long> free=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
  readonly Queue<KeyValuePair<double,long>> samples=new Queue<KeyValuePair<double,long>>();readonly Stopwatch watch=Stopwatch.StartNew();DateTime nextVolumes=DateTime.MinValue;string volumeWarning="";
  List<IngestRecord> records=new List<IngestRecord>();
  public bool AutoDetect=true;
  public bool Busy {get{return worker!=null||sender!=null;}}

  public IngestView(Settings all,Action persist){
   settings=all;save=persist;
   TableLayoutPanel page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Padding=new Padding(10)};
   page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,256));page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,280));page.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   Controls.Add(page);page.Controls.Add(BuildCards(),0,0);page.Controls.Add(BuildCenter(),1,0);page.Controls.Add(BuildTargets(),2,0);
   operatorName.Text=options.Operator;camera.Text=options.Camera;template.Text=options.Template;counter.Value=Math.Max(1,Math.Min(9999,options.Counter));mode.SelectedIndex=options.Mode=="Fast"?0:options.Mode=="Double"?2:1;
   foreach(string path in options.Destinations)AddTarget(path);
   foreach(Control c in new Control[]{operatorName,camera,template})c.TextChanged+=delegate{ShowPreview();};counter.ValueChanged+=delegate{ShowPreview();};
   LoadHistory();ReloadServers();
   clock.Tick+=delegate{Tick();};clock.Start();
   Disposed+=delegate{clock.Dispose();foreach(RowEntry r in cards.Rows)((CardRow)r.Tag).ScanToken.Cancelled=true;if(token!=null)token.Cancelled=true;if(sendToken!=null)sendToken.Cancelled=true;};
   Refresh2();
  }
  static TableLayoutPanel Stack(params float[] rows){TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=rows.Length,Margin=new Padding(0)};t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foreach(float h in rows)t.RowStyles.Add(h>0?new RowStyle(SizeType.Absolute,h):new RowStyle(SizeType.Percent,100));return t;}
  static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};}
  static Label Hint(string text){return Theme.Keep(new Label{Text=text,Dock=DockStyle.Fill,ForeColor=Theme.Muted,BackColor=Color.Transparent,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0)});}

  Control BuildCards(){
   Card card=new Card{Title="Cartões",Dock=DockStyle.Fill,Margin=new Padding(0,0,8,0)};TableLayoutPanel t=Stack(0,42);card.Controls.Add(t);t.Controls.Add(cards,0,0);
   FlowLayoutPanel bar=Bar();t.Controls.Add(bar,0,1);bar.Padding=new Padding(0,4,0,0);
   Ui.Button(bar,"Escolher pasta…",delegate{string p=Browse("Pasta ou cartão de origem");if(p!=null)AddFolder(p);},Tone.Info,Glyph.Folder);
   Ui.Tool(bar,Glyph.Refresh,"Ler os cartões de novo",Rescan);
   cards.SelectionChanged+=delegate{ShowClips();ShowPreview();};cards.CheckedChanged+=Refresh2;cards.Removed+=RemoveCard;cards.AllowDrop=true;Drop(cards,AddFolder);return card;
  }
  Control BuildTargets(){
   TableLayoutPanel side=Stack(0,352);side.Margin=new Padding(8,0,0,0);
   Card card=new Card{Title="Destinos",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};side.Controls.Add(card,0,0);
   TableLayoutPanel t=Stack(0,42);card.Controls.Add(t);t.Controls.Add(targets,0,0);FlowLayoutPanel bar=Bar();bar.Padding=new Padding(0,4,0,0);t.Controls.Add(bar,0,1);
   locked.Add(Ui.Button(bar,"Adicionar destino",delegate{string p=Browse("Disco ou pasta que recebe a cópia");if(p!=null){AddTarget(p);SaveOptions();Refresh2();}},Tone.Success,Glyph.Plus));
   targets.Removed+=delegate(RowEntry r){if(worker!=null)return;targets.Rows.Remove(r);targets.Sync();SaveOptions();Refresh2();};targets.AllowDrop=true;Drop(targets,delegate(string p){if(worker==null){AddTarget(p);SaveOptions();Refresh2();}});
   Card form=new Card{Title="Pasta e verificação",Dock=DockStyle.Fill,Margin=new Padding(0)};side.Controls.Add(form,0,1);
   TableLayoutPanel f=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=8,Margin=new Padding(0)};f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,88));f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));for(int i=0;i<6;i++)f.RowStyles.Add(new RowStyle(SizeType.Absolute,32));f.RowStyles.Add(new RowStyle(SizeType.Absolute,20));f.RowStyles.Add(new RowStyle(SizeType.Percent,100));form.Controls.Add(f);
   mode.Items.AddRange(new object[]{"Rápida (sem verificar)","Segura (relê destino)","Dupla (relê cartão também)"});
   string[] names={"Verificação","Operador","Câmera","Observações","Modelo","Contador"};Control[] fields={mode,operatorName,camera,notes,template,counter};
   for(int i=0;i<names.Length;i++){f.Controls.Add(Hint(names[i]),0,i);fields[i].Dock=DockStyle.Fill;fields[i].Margin=new Padding(0,3,0,3);f.Controls.Add(fields[i],1,i);locked.Add(fields[i]);}
   Ui.Tips.SetToolTip(after,"Os clipes marcados seguem para o Interplay assim que a cópia for verificada.");Ui.Tips.SetToolTip(template,"Campos: {data} {hora} {contador} {cartao} {operador} {camera}. Use \\ para criar subpasta.");Ui.Tips.SetToolTip(mode,"Segura: lê cada arquivo de volta do disco e compara com o cartão (xxHash64).");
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
   after.Margin=new Padding(8,11,0,0);bar.Controls.Add(after);

   DarkTabs lower=new DarkTabs{Dock=DockStyle.Fill,Margin=new Padding(0)};t.Controls.Add(lower,0,1);TabPage a=new TabPage("Clipes para o Interplay"),b=new TabPage("Histórico");lower.TabPages.Add(a);lower.TabPages.Add(b);
   TableLayoutPanel c=Stack(0,28,42);a.Controls.Add(c);c.Controls.Add(clips,0,0);clips.Margin=new Padding(0,6,0,0);
   foreach(KeyValuePair<string,int> k in new KeyValuePair<string,int>[]{new KeyValuePair<string,int>("",30),new KeyValuePair<string,int>("Clipe",170),new KeyValuePair<string,int>("Tamanho",74),new KeyValuePair<string,int>("Video ID (clique para editar)",180),new KeyValuePair<string,int>("Interplay",200)})clips.Columns.Add(k.Key,k.Value);
   clips.Tag="progress";clips.ShowItemToolTips=true;clips.DrawSubItem+=DrawClip;Ui.FillLast(clips,140);clips.SmallImageList=new ImageList{ImageSize=new Size(1,24)};
   clips.MouseClick+=delegate(object x,MouseEventArgs e){ListViewHitTestInfo hit=clips.HitTest(e.Location);if(hit.Item==null||e.Button!=MouseButtons.Left||hit.SubItem==null)return;int column=hit.Item.SubItems.IndexOf(hit.SubItem);if(column==0)Toggle((Clip)hit.Item.Tag);else if(column==3)EditId((Clip)hit.Item.Tag);};
   clips.KeyDown+=delegate(object x,KeyEventArgs e){if(e.KeyCode==Keys.Space){foreach(ListViewItem i in clips.SelectedItems)Toggle((Clip)i.Tag);e.Handled=true;}else if(e.KeyCode==Keys.F2&&clips.SelectedItems.Count>0)EditId((Clip)clips.SelectedItems[0].Tag);else if(e.Control&&e.KeyCode==Keys.A)foreach(ListViewItem i in clips.Items)i.Selected=true;};
   clips.ColumnClick+=delegate(object x,ColumnClickEventArgs e){if(e.Column!=0)return;bool any=false;foreach(ListViewItem i in clips.Items)if(!((Clip)i.Tag).Checked)any=true;foreach(ListViewItem i in clips.Items)Set((Clip)i.Tag,any);clips.Invalidate();Refresh2();};
   clipStatus.Dock=DockStyle.Fill;clipStatus.Margin=new Padding(0);clipStatus.ForeColor=Theme.Muted;clipStatus.AutoEllipsis=true;clipStatus.TextAlign=ContentAlignment.MiddleLeft;clipStatus.UseMnemonic=false;Theme.Keep(clipStatus);clipStatus.BackColor=Theme.Background;c.Controls.Add(clipStatus,0,1);
   FlowLayoutPanel d=Bar();c.Controls.Add(d,0,2);server.Margin=new Padding(0,8,4,0);d.Controls.Add(server);Ui.Tool(d,Glyph.Gear,"Configurar a entrada no Interplay",delegate{Configure();});
   send=Ui.Button(d,"Enviar ao Interplay",delegate{Send(CheckedClips(),false);},Tone.Primary,Glyph.Send);stopSend=Ui.Button(d,"Parar envio",delegate{if(sendToken!=null)sendToken.Cancelled=true;},Tone.Danger,Glyph.Stop);
   server.SelectedIndexChanged+=delegate{Refresh2();};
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
   if(worker!=null||sender!=null)Progress();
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
    // A copied card stays listed after it is removed: its clips are sent from the destination.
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
     List<string> ids=new List<string>();foreach(RowEntry r in cards.Rows)foreach(Clip x in ((CardRow)r.Tag).Clips)ids.Add(x.VideoId);
     Dictionary<string,long> sizes=new Dictionary<string,long>();foreach(CardFile f in scan.Files)sizes[f.Relative]=f.Size;
     foreach(string name in scan.Clips)c.Clips.Add(new Clip{Card=c,Relative=name,Size=sizes[name],VideoId=IngestNames.VideoId(scan.Name,name,ids)});
    }
    if(cards.Selected==c.Row)ShowClips();ShowPreview();Refresh2();
   });Refresh2();
  }
  IngestRecord Find(string fingerprint){if(fingerprint=="")return null;for(int i=records.Count-1;i>=0;i--)if(records[i].Complete&&records[i].Fingerprint==fingerprint)return records[i];return null;}
  void Rescan(){if(worker!=null)throw new InvalidOperationException("Aguarde o ingest terminar.");foreach(RowEntry r in new List<RowEntry>(cards.Rows)){CardRow c=(CardRow)r.Tag;if((c.Job==null||!c.Job.Ok)&&!c.Gone)ReadCard(c);}nextVolumes=DateTime.MinValue;}
  void RemoveCard(RowEntry r){
   CardRow c=(CardRow)r.Tag;if(c==currentCard||c.Waiting)return;foreach(Clip x in c.Clips)if(x.Sent!=null&&!x.Sent.Finished)return;
   c.ScanToken.Cancelled=true;
   // A mounted card would come straight back, so it only leaves the list unticked.
   if(c.Volume!=null&&!c.Gone&&c.Job==null){r.Checked=false;Refresh2();return;}
   cards.Rows.Remove(r);cards.Sync();ShowClips();Refresh2();
  }
  void AddTarget(string path){foreach(RowEntry r in targets.Rows)if(String.Equals(((string)r.Tag).TrimEnd('\\'),path.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return;string name=Path.GetFileName(path.TrimEnd('\\','/'));targets.Rows.Add(new RowEntry{Title=name==""?path:name,Sub=path,Tag=path});targets.Sync();nextVolumes=DateTime.MinValue;}
  void SaveOptions(){options.Destinations.Clear();foreach(RowEntry r in targets.Rows)options.Destinations.Add((string)r.Tag);options.Operator=operatorName.Text.Trim();options.Camera=camera.Text.Trim();options.Template=template.Text.Trim();options.Counter=(int)counter.Value;options.Mode=Mode.ToString();options.ProfileId=Server==null?options.ProfileId:Server.Id;IngestStore.Save(options);}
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
   bool auto=after.Checked&&Mode!=IngestMode.Fast;List<Clip> later=new List<Clip>();
   if(after.Checked&&Mode==IngestMode.Fast)throw new InvalidOperationException("O envio ao Interplay depende da cópia verificada. Use Segura ou Dupla.");
   foreach(CardRow c in todo)foreach(Clip x in c.Clips)if(x.Checked)later.Add(x);
   if(auto&&later.Count>0)CheckServer();
   StringBuilder ask=new StringBuilder();
   foreach(CardRow c in todo)if(c.Before!=null)ask.AppendLine(c.Scan.Name+" já foi copiado em "+c.Before.When.ToString("dd/MM/yyyy HH:mm")+" para "+(c.Before.Destinations.Count>0?c.Before.Destinations[0].Path:c.Before.Folder)+".");
   if(ask.Length>0)ask.AppendLine("Copiar de novo?");
   if(auto&&later.Count>0)ask.AppendLine(later.Count+" clipe(s) seguirão para o Interplay por "+Server.Name+" depois da verificação, sem perguntar de novo.");
   if(ask.Length>0&&!Confirm(ask.ToString()))return;
   List<IngestJob> jobs=new List<IngestJob>();int number=(int)counter.Value;
   foreach(CardRow c in todo){
    bool again=Resumes(c);
    IngestJob j=new IngestJob{Card=c.Scan,Mode=Mode,Folder=FolderFor(c,number),Operator=operatorName.Text.Trim(),Camera=CameraOf(c.Scan),Notes=notes.Text.Trim()};if(!again)number++;
    foreach(RowEntry r in targets.Rows)j.Targets.Add(new IngestTarget{Root=(string)r.Tag});jobs.Add(j);
   }
   SaveOptions();for(int i=0;i<todo.Count;i++){todo[i].Job=jobs[i];todo[i].Waiting=true;}
   token=new TransferControl();engine=new IngestEngine(token);steps.Reset();
   RunNext(todo,0,auto?later:null);
  }
  // One card at a time: two cards on the same disk would only fight for it.
  void RunNext(List<CardRow> todo,int index,List<Clip> later){
   if(index>=todo.Count||token.Cancelled){
    foreach(CardRow c in todo)if(c.Waiting){c.Waiting=false;c.Job=null;}
    bool stopped=token.Cancelled;token=null;engine=null;current=null;currentCard=null;progress.Value=stopped?0:100;
    if(later!=null&&!stopped){later.RemoveAll(delegate(Clip x){return x.Card.Job==null||!x.Card.Job.Verified;});if(later.Count>0)try{Send(later,true);}catch(Exception e){clipStatus.Text="Envio não iniciado: "+e.Message;Theme.Message(e.Message,"Interplay");}}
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
    Refresh2();RunNext(todo,index+1,later);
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
    ShowRows();
   }else if(sender!=null){
    int n=0,doneItems=0,sum=0;InterplayItem live=null;foreach(Clip x in Everyone())if(x.Sent!=null){n++;if(x.Sent.Finished){doneItems++;sum+=100;}else{sum+=x.Sent.Stage==InterplayStage.Converting?x.Sent.Percent*4/10:x.Sent.Stage==InterplayStage.Sending?40+x.Sent.Percent*3/10:x.Sent.Stage==InterplayStage.Tracking?80:x.Sent.Stage==InterplayStage.Registering?72:0;if(live==null||x.Sent.Stage<InterplayStage.Tracking&&x.Sent.Stage>live.Stage)live=x.Sent;}}
    progress.Value=n==0?0:sum/n;headline.Text="Interplay • "+doneItems+" de "+n+" clipes";if(live!=null){detail.Text=live.VideoId+" • "+live.Text;int at=live.Stage<=InterplayStage.Converting?3:live.Stage<InterplayStage.Tracking?4:5;if(steps.State(at)!=StepState.Active)steps.Set(at,StepState.Active);}
   }
   ShowClipStates();
  }
  // ---- Everything the rows and buttons show ------------------------------------------------------
  void ShowRows(){
   foreach(RowEntry r in cards.Rows){
    CardRow c=(CardRow)r.Tag;IngestJob j=c.Job;r.Percent=-1;r.NoteColor=null;r.Badge="";r.BadgeColor=Theme.Muted;
    if(c.Scan!=null){r.Title=c.Scan.Name;r.Sub=Ui.Size(c.Scan.Bytes)+" • "+c.Scan.Files.Count+" arquivos • "+c.Scan.Clips.Count+" clipes";r.Note=c.Scan.Camera!=""?c.Scan.Camera+" • "+c.Root:c.Root;}
    else{r.Sub=c.Root;r.Note=c.Error??"Lendo a estrutura…";if(c.Error!=null){r.NoteColor=Theme.DangerText;r.Badge="Erro";r.BadgeColor=Theme.Danger;}}
    if(c.Before!=null&&j==null){r.Badge="Já copiado";r.BadgeColor=Theme.Warning;r.Note="Copiado em "+c.Before.When.ToString("dd/MM HH:mm")+(c.Before.Verified?" • verificado":" • sem verificação");r.NoteColor=Theme.WarningText;}
    if(j==null)continue;
    if(c.Waiting){r.Badge="Na fila";continue;}
    if(c==currentCard&&worker!=null){r.Percent=DoneOf(j)*100.0/Math.Max(1,Units(j));bool verify=j.Phase!=IngestPhase.Copying&&j.Phase!=IngestPhase.Waiting;r.Badge=engine!=null&&engine.Paused?"Pausado":verify?"Verificando":"Copiando";r.BadgeColor=engine!=null&&engine.Paused?Theme.Warning:Theme.Accent;continue;}
    int errors=0;foreach(IngestTarget t in j.Targets)errors+=t.ErrorCount;
    r.Badge=j.Ok?(j.Verified?"Verificado":"Só copiado"):j.Phase==IngestPhase.Cancelled?"Cancelado":"Falhou";r.BadgeColor=j.Verified?Theme.Success:j.Ok||j.Phase==IngestPhase.Cancelled?Theme.Warning:Theme.Danger;
    if(j.Ok)r.Note=c.Gone?"Cartão removido • cópia em "+j.Folder:"Cópia em "+j.Folder;else{r.Note=j.Message!=""?j.Message:errors+" erro(s) • veja o relatório no destino";r.NoteColor=j.Phase==IngestPhase.Cancelled?Theme.WarningText:Theme.DangerText;}
   }
   for(int i=0;i<targets.Rows.Count;i++){
    RowEntry r=targets.Rows[i];long room;r.Removable=worker==null;r.Percent=-1;r.Badge="";r.NoteColor=null;
    if(!free.TryGetValue((string)r.Tag,out room))r.Note="Consultando espaço…";else if(room==-2){r.Note="Destino indisponível";r.NoteColor=Theme.DangerText;}else r.Note=room<0?"Espaço livre desconhecido":Ui.Size(room)+" livres";
    if(current==null||worker==null)continue;IngestTarget t=null;foreach(IngestTarget x in current.Targets)if(x.Root==(string)r.Tag)t=x;if(t==null)continue;
    r.Percent=PercentOf(current,t);r.Badge=t.ErrorCount>0?t.ErrorCount+" erro(s)":t.Phase==IngestPhase.Verifying?"Verificando":"Copiando";r.BadgeColor=t.ErrorCount>0?Theme.Danger:Theme.Accent;
   }
   cards.Sync();targets.Sync();
  }
  void Refresh2(){
   if(start==null||send==null)return;ShowRows();
   int ready=0;foreach(RowEntry r in cards.Rows){CardRow c=(CardRow)r.Tag;if(r.Checked&&!c.Gone&&c.Scan!=null)ready++;}
   bool running=worker!=null&&check==null;
   start.Enabled=worker==null&&ready>0&&targets.Rows.Count>0;pause.Enabled=cancel.Enabled=worker!=null;pause.Text=engine!=null&&engine.Paused?"Continuar":"Pausar";pause.Icon=engine!=null&&engine.Paused?Glyph.Play:Glyph.Pause;pause.Tone=engine!=null&&engine.Paused?Tone.Success:Tone.Warning;
   foreach(Control c in locked)c.Enabled=worker==null;
   int picked=CheckedClips().Count;send.Enabled=sender==null&&worker==null&&picked>0;stopSend.Enabled=sender!=null;send.Text=picked>0?"Enviar "+picked+" ao Interplay":"Enviar ao Interplay";
   if(worker==null&&sender==null)Idle(ready);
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
  IEnumerable<Clip> Everyone(){foreach(RowEntry r in cards.Rows)foreach(Clip x in ((CardRow)r.Tag).Clips)yield return x;}
  List<Clip> CheckedClips(){List<Clip> list=new List<Clip>();foreach(Clip x in Everyone())if(x.Checked)list.Add(x);return list;}

  // ---- Clips -------------------------------------------------------------------------------------
  void ShowClips(){
   clips.BeginUpdate();clips.Items.Clear();CardRow c=cards.Selected==null?null:(CardRow)cards.Selected.Tag;
   if(c!=null)foreach(Clip x in c.Clips){x.Row=new ListViewItem(new string[]{"",x.Relative.Substring(x.Relative.LastIndexOf('\\')+1),Ui.Size(x.Size),x.VideoId,""}){Tag=x,ToolTipText=x.Relative};clips.Items.Add(x.Row);}
   clips.EndUpdate();ShowClipStates();
  }
  string StateOf(Clip x){return x.Sent!=null?x.Sent.Text:x.Card.Job!=null&&x.Card.Job.Verified?"Verificado, pronto para enviar":"Aguarda a cópia verificada";}
  void ShowClipStates(){
   foreach(ListViewItem i in clips.Items){Clip x=(Clip)i.Tag;string text=StateOf(x);if(i.SubItems[4].Text!=text){i.SubItems[4].Text=text;i.ToolTipText=x.Relative+"\n"+text;}if(x.Sent!=null&&!x.Sent.Finished)clips.Invalidate(i.Bounds);}
   if(sender==null&&worker==null){Profile p=Server;clipStatus.Text=p==null?"Cadastre um AirSpeed em Servidores AirSpeed para enviar ao Interplay.":p.InterplayFolder==""?"Configure na engrenagem a pasta de auto-ingest de "+p.Name+".":p.Name+": gera o proxy e faz o check-in em alta e baixa.";}
   else if(sender!=null)clipStatus.Text="Enviando por "+(Server==null?"":Server.Name)+". Parar não desfaz o que o AirSpeed já recebeu.";
  }
  bool Sending(Clip x){return x.Sent!=null&&(x.Sent.Stage==InterplayStage.Done||!x.Sent.Finished);}
  void Set(Clip x,bool value){if(!Sending(x))x.Checked=value;}
  void Toggle(Clip x){Set(x,!x.Checked);clips.Invalidate(x.Row.Bounds);Refresh2();}
  void EditId(Clip x){
   if(Sending(x))return;TextBox box=new TextBox{Text=x.VideoId,MaxLength=32,CharacterCasing=CharacterCasing.Upper,BackColor=Theme.Raised,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle};Rectangle r=x.Row.SubItems[3].Bounds;box.Bounds=new Rectangle(r.X+2,r.Y,r.Width-4,r.Height);
   bool closed=false;Action<bool> close=delegate(bool keep){if(closed)return;closed=true;string id=box.Text.Trim();if(keep&&id!=""){x.VideoId=id;x.Row.SubItems[3].Text=id;}clips.Controls.Remove(box);box.Dispose();};
   box.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;close(e.KeyCode==Keys.Enter);clips.Focus();}};
   box.KeyPress+=delegate(object s,KeyPressEventArgs e){char c=e.KeyChar;if(!Char.IsControl(c)&&!(c<128&&(Char.IsLetterOrDigit(c)||c=='_'||c=='-')))e.Handled=true;};
   box.LostFocus+=delegate{close(true);};clips.Controls.Add(box);box.Focus();box.SelectAll();
  }
  void DrawClip(object s,DrawListViewSubItemEventArgs e){
   Clip x=(Clip)e.Item.Tag;
   if(e.ColumnIndex!=0&&e.ColumnIndex!=4){Color back=e.Item.Selected?Color.FromArgb(37,67,94):Theme.Surface;using(Brush b=new SolidBrush(back))e.Graphics.FillRectangle(b,e.Bounds);TextRenderer.DrawText(e.Graphics,e.SubItem.Text,clips.Font,Rectangle.Inflate(e.Bounds,-5,0),e.ColumnIndex==2?Theme.Muted:Theme.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);return;}
   using(Brush b=new SolidBrush(e.Item.Selected?Color.FromArgb(37,67,94):Theme.Surface))e.Graphics.FillRectangle(b,e.Bounds);
   if(e.ColumnIndex==0){RowList.DrawCheck(e.Graphics,new Rectangle(e.Bounds.X+8,e.Bounds.Y+(e.Bounds.Height-15)/2,15,15),x.Checked);return;}
   InterplayItem i=x.Sent;Color ink=i==null?(x.Card.Job!=null&&x.Card.Job.Verified?Theme.GoText:Theme.Muted):i.Stage==InterplayStage.Done?Theme.GoText:i.Stage==InterplayStage.Failed?Theme.DangerText:i.Stage==InterplayStage.Cancelled?Theme.WarningText:Theme.AccentText;
   TextRenderer.DrawText(e.Graphics,e.SubItem.Text,clips.Font,Rectangle.Inflate(e.Bounds,-5,0),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
   if(i!=null&&!i.Finished&&i.Percent>0)using(Brush b=new SolidBrush(Theme.Accent))e.Graphics.FillRectangle(b,e.Bounds.X+5,e.Bounds.Bottom-3,(e.Bounds.Width-10)*Math.Min(100,i.Percent)/100,2);
  }

  // ---- Interplay ---------------------------------------------------------------------------------
  Profile Server {get{return server.SelectedItem as Profile;}}
  public void ReloadServers(){Profile old=Server;string id=old!=null?old.Id:options.ProfileId;server.Items.Clear();foreach(Profile p in settings.Profiles){server.Items.Add(p);if(p.Id==id)server.SelectedItem=p;}if(server.SelectedIndex<0&&server.Items.Count>0)server.SelectedIndex=0;Refresh2();}
  void CheckServer(){
   if(Server==null)throw new InvalidOperationException("Cadastre um AirSpeed na aba Servidores AirSpeed.");
   if(Server.InterplayFolder==""&&!Configure())throw new InvalidOperationException("Informe a pasta de auto-ingest do Interplay.");
   if(Server.ReadOnly)throw new InvalidOperationException("O perfil "+Server.Name+" está em Somente leitura. Desmarque em Editar AirSpeed ou na aba do servidor.");
   if(Thumbnails.Decoder(Server)==null)throw new InvalidOperationException("FFmpeg indisponível neste computador.");
  }
  void Send(List<Clip> picked,bool confirmed){
   if(sender!=null)throw new InvalidOperationException("Já existe um envio em andamento.");
   foreach(Clip x in picked)if(x.Card.Job==null||!x.Card.Job.Verified)throw new InvalidOperationException(x.VideoId+" ainda não tem cópia verificada. Faça o ingest do cartão antes.");
   CheckServer();Profile target=Server;
   if(!confirmed){StringBuilder ask=new StringBuilder("Enviar "+picked.Count+" clipe(s) ao Interplay por "+target.Name+" ("+target.Host+target.InterplayFolder+")?\r\n\r\n");foreach(Clip x in picked)ask.Append(x.VideoId).Append("  •  ").Append(x.Relative).Append("\r\n");ask.Append("\r\nCada clipe é convertido para XDCAM HD422. IDs que já existem no AirSpeed são recusados.");if(!Confirm(ask.ToString()))return;}
   List<InterplayItem> items=new List<InterplayItem>();
   foreach(Clip x in picked){IngestTarget from=x.Card.Job.Targets[0];foreach(IngestTarget t in x.Card.Job.Targets)if(Directory.Exists(t.Folder)){from=t;break;}x.Sent=new InterplayItem{Path=IngestEngine.Disk(from.Folder,x.Relative),VideoId=x.VideoId,Text="Na fila"};x.Checked=false;items.Add(x.Sent);}
   options.ProfileId=target.Id;server.Enabled=false;sendToken=new TransferControl();if(!confirmed)steps.Reset();
   InterplaySender run=new InterplaySender(target,Thumbnails.Decoder(target),new InterplayOptions{Proxy=target.InterplayProxy,Transfer=target.InterplayTransfer},sendToken){Log=delegate(string m){Log.Write("["+target.Name+"] Interplay "+m);}};
   sender=Work(delegate{run.Run(items);},delegate(Exception e){
    sender=null;sendToken=null;if(IsDisposed)return;server.Enabled=true;int ok=items.FindAll(delegate(InterplayItem i){return i.Stage==InterplayStage.Done;}).Count;
    steps.Set(5,ok==items.Count?StepState.Done:StepState.Failed);progress.Value=ok*100/items.Count;Refresh2();
    headline.Text="Interplay • "+ok+" de "+items.Count+" clipes concluídos";detail.Text=e is OperationCanceledException?"Envio parado.":e!=null?e.Message:ok==items.Count?"O AirSpeed informou proxy e transferência concluídos.":"Veja o motivo em cada clipe.";clips.Invalidate();
    if(e!=null&&!(e is OperationCanceledException)&&!confirmed)Theme.Message(e.Message,"Interplay");
   });Refresh2();
  }
  bool Configure(){
   Profile p=Server;if(p==null)throw new InvalidOperationException("Cadastre um AirSpeed na aba Servidores AirSpeed.");bool ok=false;
   using(Form f=new Form{Text="Entrada no Interplay • "+p.Name,ClientSize=new Size(560,330),MinimumSize=new Size(520,340),StartPosition=FormStartPosition.CenterParent,Font=new Font("Segoe UI",9)}){
    TableLayoutPanel t=Stack(24,34,28,28,0,46);t.Padding=new Padding(16);f.Controls.Add(t);
    t.Controls.Add(Hint("Pasta FTP do AirSpeed com auto-ingest ligado"),0,0);TextBox folder=new TextBox{Text=p.InterplayFolder,Dock=DockStyle.Fill};t.Controls.Add(folder,0,1);
    CheckBox proxy=new FlatCheck{Text="Exigir proxy H.264 e pedir se a pasta não gerar",Checked=p.InterplayProxy,AutoSize=true},move=new FlatCheck{Text="Pedir a transferência se a pasta não iniciar sozinha",Checked=p.InterplayTransfer,AutoSize=true};t.Controls.Add(proxy,0,2);t.Controls.Add(move,0,3);
    t.Controls.Add(Theme.Keep(new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,BackColor=Theme.Background,Text="No AirSpeed, em FTP Folders, a pasta precisa de:\n•  Auto-ingest to shared storage/Interplay\n•  Destination template for auto ingest\n•  Generate proxy on import (requer a opção H.264 ativada)\n\nO AirSpeed precisa estar em modo Interplay."}),0,4);
    FlowLayoutPanel bar=Bar();t.Controls.Add(bar,0,5);
    Ui.Button(bar,"Salvar",delegate{string v=folder.Text.Trim();if(!v.StartsWith("/")||v.IndexOfAny(new char[]{'\r','\n','\0'})>=0||v.Trim('/')=="")throw new FormatException("Use um caminho FTP absoluto, como /active/interplay.");p.InterplayFolder=v.TrimEnd('/');p.InterplayProxy=proxy.Checked;p.InterplayTransfer=move.Checked;save();ok=true;f.Close();});Ui.Button(bar,"Cancelar",delegate{f.Close();});
    Theme.Apply(f);f.ShowDialog(this);
   }Refresh2();return ok;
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
