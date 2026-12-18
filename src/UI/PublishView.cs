using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AirSpeed {
 partial class ServerView {
  readonly ListBox sources=new ListBox{Width=680,Height=72,HorizontalScrollbar=true};
  readonly TextBox videoId=new TextBox{Width=210,MaxLength=32};
  readonly ComboBox templates=new ComboBox{Width=260,DropDownStyle=ComboBoxStyle.DropDownList};
  readonly PictureBox backdrop=new PictureBox{Width=320,Height=180,SizeMode=PictureBoxSizeMode.StretchImage};
  readonly CheckBox testMode=new CheckBox{Text="Teste • prefixar nome",AutoSize=true};
  readonly NumericUpDown leftChannel=Number(1,1,64),rightChannel=Number(2,1,64);
  readonly FlowLayoutPanel publishFields=Stack();
  readonly Label publishStatus=new Label{Width=760,Height=42,AutoEllipsis=true,Text="Escolha os vídeos e informe o Video ID."};
  readonly DarkProgress publishProgress=new DarkProgress{Width=640,Height=25};
  readonly PublishFiles catalog=new PublishFiles();
  readonly Timer uploadTimer=new Timer{Interval=250};
  Button stopPublish;
  bool publishing,ftpCompleted;
  TransferControl publishToken;
  TransferJob upload;
  RenderJob plan;
  HashSet<string> existing;
  string generated;
  internal Func<string,bool> ConfirmPublication=delegate(string text){
   return Theme.Message(text,"Montar e Publicar",MessageBoxButtons.YesNo)==DialogResult.Yes;
  };

  static NumericUpDown Number(int value,int min,int max){
   return new NumericUpDown{Minimum=min,Maximum=max,Value=value,Width=66};
  }
  static FlowLayoutPanel Stack(){
   return new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,AutoSize=true,WrapContents=false};
  }
  static FlowLayoutPanel Line(Control parent,params object[] fields){
   FlowLayoutPanel row=new FlowLayoutPanel{AutoSize=true,WrapContents=false};
   foreach(object field in fields)row.Controls.Add(field as Control??new Label{Text=(string)field,AutoSize=true,Padding=new Padding(0,5,0,0)});
   parent.Controls.Add(row);return row;
  }
  void CheckMediaPair(Label target){
   target.Text="Verificando FFmpeg e ffprobe…";
   BackgroundWorker check=new BackgroundWorker();
   check.DoWork+=delegate(object sender,DoWorkEventArgs e){e.Result=MediaTools.CheckPair(Profile);};
   check.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
    check.Dispose();
    if(!target.IsDisposed)target.Text=e.Error==null?(string)e.Result:"Verifique Decodificador… "+e.Error.Message;
   };
   check.RunWorkerAsync();
  }
  TabPage BuildPublish(){
   TabPage page=new TabPage("Montar e Publicar"){AutoScroll=true};
   FlowLayoutPanel body=Stack();body.Location=new Point(16,12);page.Controls.Add(body);
   Line(body,"Destino • "+Profile.Name+"   "+Profile.Host+":"+Profile.Port+"   "+Profile.PublicationPath+"    |    Para mudar, selecione outra aba de servidor.");
   body.Controls.Add(publishStatus);
   FlowLayoutPanel progressLine=Line(body,publishProgress);
   stopPublish=Ui.Button(progressLine,"Cancelar",delegate{
    stopPublish.Enabled=false;publishStatus.Text="Cancelando • "+currentStage;
    publishToken.Cancelled=true;
    if(upload!=null&&!Terminal(upload.State))CancelJob(upload);
   });
   stopPublish.Enabled=false;body.Controls.Add(publishStats);
   uploadTimer.Tick+=delegate{if(upload!=null)WatchUpload();if(publishing)DrawStats();};
   body.Controls.Add(publishFields);
   FlowLayoutPanel buttons=Line(publishFields,"1   Vídeos na ordem de exibição");
   Ui.Button(buttons,"Adicionar…",delegate{ChooseSources(null);});
   Ui.Button(buttons,"Interplay…",ExplorerSources);
   sources.AllowDrop=true;
   sources.DragEnter+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
   sources.DragDrop+=delegate(object sender,DragEventArgs e){
    if(publishing)return;
    try{AddSources(e.Data.GetData(DataFormats.FileDrop) as string[]);}catch(Exception ex){Theme.Message(ex.Message);}
   };
   Ui.Button(buttons,"↑",delegate{MoveSource(-1);});Ui.Button(buttons,"↓",delegate{MoveSource(1);});
   Ui.Button(buttons,"Tirar da lista",delegate{if(sources.SelectedIndex>=0)sources.Items.RemoveAt(sources.SelectedIndex);});
   publishFields.Controls.Add(sources);
   Line(publishFields,"2   Video ID",videoId,"Canal E",leftChannel,"Canal D",rightChannel,testMode);
   FlowLayoutPanel design=Line(publishFields,backdrop);
   FlowLayoutPanel options=Stack();design.Controls.Add(options);
   Line(options,"3   Fundo do telejornal");options.Controls.Add(templates);
   Ui.Button(options,"Novo / editar fundo…",EditBackdrop);
   Line(options,"MXF OP1a • HD422 50 Mb/s • 1080i59,94");
   Line(options,"PCM 24 bits • 48 kHz • estéreo");
   templates.SelectedIndexChanged+=delegate{PreviewBackground();};
   Label pairStatus=new Label{Width=395,Height=54};
   options.Controls.Add(pairStatus);
   page.Enter+=delegate{if(!publishing)LoadTemplates(templates.Text);};
   page.VisibleChanged+=delegate{if(page.Visible&&!publishing)CheckMediaPair(pairStatus);};
   Ui.Button(publishFields,"Gerar e enviar ao playout",BeginPublication);
   page.Disposed+=delegate{uploadTimer.Dispose();if(backdrop.Image!=null)backdrop.Image.Dispose();};
   LoadTemplates("");return page;
  }
  string explorerConfig;
  void ExplorerSources(){
   if(String.IsNullOrEmpty(explorerConfig)){
    string fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"mm-interplay-explorer","config.json");
    if(File.Exists(fallback))explorerConfig=fallback;
   }
   while(true){
    if(String.IsNullOrEmpty(explorerConfig)){
     using(OpenFileDialog picker=new OpenFileDialog{Title="Interplay Explorer • selecione dados\\config.json",Filter="Configuração do Explorer|config.json",RestoreDirectory=true}){
      if(picker.ShowDialog(this)!=DialogResult.OK)return;
      explorerConfig=picker.FileName;
     }
    }
    string folder;
    try{folder=ExplorerExports.ReadFolder(explorerConfig);}
    catch{explorerConfig=null;throw;}
    DialogResult choice=MessageBox.Show(this,"Abrir a pasta de exportação?\n\n"+folder+"\n\nSim abre a pasta. Não permite escolher outro config.json.",
     "Interplay Explorer",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
    if(choice==DialogResult.Yes){ChooseSources(folder);return;}
    if(choice!=DialogResult.No)return;
    explorerConfig=null;
   }
  }
  void ChooseSources(string folder){
   if(sources.Items.Count>=3)throw new ArgumentException("Máximo de três vídeos.");
   if(folder!=null&&!Directory.Exists(folder))throw new DirectoryNotFoundException("Pasta de exportação indisponível. Confira a rede e as permissões.");
   using(OpenFileDialog d=new OpenFileDialog{Multiselect=true,RestoreDirectory=true,Title="Escolha até três vídeos locais ou de rede"}){
    if(folder!=null)d.InitialDirectory=folder;
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    AddSources(d.FileNames);
   }
  }
  void AddSources(string[] paths){
   if(paths==null||paths.Length==0)return;
   if(sources.Items.Count+paths.Length>3)throw new ArgumentException("Máximo de três vídeos.");
   foreach(string path in paths)if(!File.Exists(path))throw new IOException("Selecione apenas arquivos disponíveis.");
   sources.Items.AddRange(paths);sources.SelectedIndex=sources.Items.Count-1;
  }
  void MoveSource(int delta){
   int i=sources.SelectedIndex,j=i+delta;
   if(i<0||j<0||j>=sources.Items.Count)return;
   object value=sources.Items[i];sources.Items.RemoveAt(i);sources.Items.Insert(j,value);sources.SelectedIndex=j;
  }
  void LoadTemplates(string select){
   templates.Items.Clear();templates.Items.Add("Sem fundo • barras pretas");
   try{foreach(Backdrop b in catalog.Load())templates.Items.Add(b);}
   catch(Exception ex){publishStatus.Text="Catálogo indisponível: "+ex.Message;}
   templates.SelectedIndex=Math.Max(0,templates.FindStringExact(select));
  }
  static void DrawBackground(PictureBox box,Backdrop b){
   if(box.Image!=null){box.Image.Dispose();box.Image=null;}
   Bitmap preview=new Bitmap(box.Width,box.Height);
   try{
    using(Graphics g=Graphics.FromImage(preview)){
     g.Clear(Color.Black);
     if(b!=null){
      using(Image image=Image.FromFile(b.ImagePath)){
       g.DrawImage(image,0,0,box.Width,box.Height);
       float x=(float)box.Width/image.Width,y=(float)box.Height/image.Height;
       g.DrawRectangle(Pens.Cyan,b.X*x,b.Y*y,Math.Max(1,b.W*x-1),Math.Max(1,b.H*y-1));
      }
     }
    }
    box.Image=preview;
   }catch{preview.Dispose();throw;}
  }
  void PreviewBackground(){
   try{DrawBackground(backdrop,templates.SelectedItem as Backdrop);}
   catch(Exception ex){
    publishStatus.Text="Imagem indisponível. Use Novo / editar fundo para reimportar. "+ex.Message;
    if(Visible&&!publishing&&Theme.Message("Imagem indisponível. Abrir editor para reimportar?","Fundos",MessageBoxButtons.YesNo)==DialogResult.Yes)EditBackdrop();
   }
  }
  void EditBackdrop(){
   OutputProfile p=PublishFiles.LoadProfile(Profile);
   Backdrop old=templates.SelectedItem as Backdrop??new Backdrop{Name="",W=p.Width,H=p.Height};
   using(Form dialog=new Form{Text="Fundo • salve com outro nome para criar",ClientSize=new Size(630,540),StartPosition=FormStartPosition.CenterParent,AutoScroll=true}){
    FlowLayoutPanel body=Stack();dialog.Controls.Add(body);
    TextBox name=new TextBox{Text=old.Name,Width=320};
    TextBox path=new TextBox{Text=old.ImagePath,Width=425,ReadOnly=true};
    NumericUpDown x=Number(old.X,0,p.Width),y=Number(old.Y,0,p.Height),w=Number(old.W,2,p.Width),h=Number(old.H,2,p.Height);
    PictureBox image=new PictureBox{Width=576,Height=324};
    Line(body,"Telejornal",name);
    Func<Backdrop> currentTemplate=delegate{return new Backdrop{Name=name.Text.Trim(),ImagePath=path.Text,X=(int)x.Value,Y=(int)y.Value,W=(int)w.Value,H=(int)h.Value};};
    Action preview=delegate{try{DrawBackground(image,currentTemplate());}catch(Exception ex){Theme.Message(ex.Message);}};
    Ui.Button(Line(body,path),"Importar imagem…",delegate{
     using(OpenFileDialog d=new OpenFileDialog{Filter="Imagem 1920 × 1080|*.png;*.jpg;*.jpeg;*.bmp"}){
      if(d.ShowDialog()!=DialogResult.OK)return;
      using(Image pic=Image.FromFile(d.FileName))if(pic.Width!=p.Width||pic.Height!=p.Height)throw new ArgumentException("Use uma imagem de 1920 × 1080.");
      path.Text=d.FileName;preview();
     }
    });
    Line(body,"X",x,"Y",y,"Largura",w,"Altura",h);
    foreach(NumericUpDown n in new NumericUpDown[]{x,y,w,h}){n.Increment=2;n.ValueChanged+=delegate{if(File.Exists(path.Text))preview();};}
    body.Controls.Add(image);if(File.Exists(path.Text))preview();
    Ui.Button(body,"Salvar fundo",delegate{
     Backdrop item=currentTemplate();item.Validate(p);
     List<Backdrop> items=catalog.Load();
     int index=items.FindIndex(delegate(Backdrop b){return String.Equals(b.Name,item.Name,StringComparison.OrdinalIgnoreCase);});
     if(index>=0){
      if(Theme.Message("Substituir fundo "+item.Name+"?","Fundos",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
      items[index]=item;
     }else items.Add(item);
     item.ImagePath=PublishFiles.Import(item,p);
     try{catalog.Save(items);}catch{File.Delete(item.ImagePath);throw;}
     LoadTemplates(item.Name);dialog.Close();
    });
    Theme.Apply(dialog);dialog.ShowDialog(this);if(image.Image!=null)image.Image.Dispose();
   }
  }

  void Work(Action action,Action finish){
   BackgroundWorker task=new BackgroundWorker();
   task.DoWork+=delegate{action();};
   task.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
    task.Dispose();
    try{
     if(e.Error!=null){FinishPublication(e.Error.Message,true);return;}
     publishToken.Check();finish();
    }catch(Exception ex){FinishPublication(ex.Message,true);}
   };
   task.RunWorkerAsync();
  }
  readonly Label publishStats=new Label{Width=760,Height=22,AutoEllipsis=true};
  readonly System.Diagnostics.Stopwatch publishClock=new System.Diagnostics.Stopwatch();
  volatile int mediaMiB,peakMiB,stagePercent;
  string currentStage;
  void ShowStage(string stage){
   currentStage=stage;
   stagePercent=-1;mediaMiB=0;
   publishStatus.Text=plan.VideoId+"   •   "+stage;
   Write(publishStatus.Text);
   DrawStats();
  }
  void DrawStats(){
   int percent=stagePercent;
   string elapsed=publishClock.Elapsed.ToString(@"hh\:mm\:ss");
   string meter=percent<0?"Em andamento":percent+"% da etapa";
   if(upload!=null&&!Terminal(upload.State)){
    percent=upload.Percent;
    meter=Ui.Size(upload.Bytes)+" de "+Ui.Size(upload.Expected)+"   "+upload.Row.SubItems[4].Text+"   "+(percent<0?"":percent+"%");
   }
   publishProgress.Style=percent<0?ProgressBarStyle.Marquee:ProgressBarStyle.Blocks;
   publishProgress.Value=Math.Max(0,percent);
   publishStats.Text=elapsed+"    •    "+meter+"    •    RAM de mídia "+mediaMiB+" MiB    •    Pico "+peakMiB+" MiB";
  }
  void StartMonitor(){
   publishClock.Restart();peakMiB=0;
   publishToken=new TransferControl();
   publishToken.Stage=delegate(string message){
    Invoke((Action)delegate{ShowStage(message);});
   };
   publishToken.Memory=delegate(long bytes){
    mediaMiB=(int)(bytes/1048576);
    if(mediaMiB>peakMiB)peakMiB=mediaMiB;
   };
   publishToken.Progress=delegate(long done,long total){
    if(total>0)stagePercent=(int)Math.Min(100,100.0*done/total);
   };
   ShowStage("Preparando FFmpeg e ffprobe");
   uploadTimer.Start();
  }
  void BeginPublication(){
   if(publishing)return;
   if(Profile.ReadOnly)throw new InvalidOperationException("Perfil somente leitura.");
   if(sources.Items.Count<1||sources.Items.Count>3)throw new ArgumentException("Escolha entre um e três vídeos.");
   plan=new RenderJob{WorkPath=Profile.WorkPath,VideoId=videoId.Text.Trim(),Test=testMode.Checked,Template=templates.SelectedItem as Backdrop,
    Profile=PublishFiles.LoadProfile(Profile),Left=(int)leftChannel.Value,Right=(int)rightChannel.Value};
   string name=plan.Profile.FileName(plan.VideoId,plan.Test);
   FfmpegRenderer renderer=null;
   List<string> paths=new List<string>();foreach(string path in sources.Items)paths.Add(path);
   ftpCompleted=false;publishing=true;publishFields.Enabled=false;stopPublish.Enabled=true;publishProgress.Value=0;
   StartMonitor();
   string warnings="";
   Work(delegate{
    renderer=new FfmpegRenderer(MediaTools.Resolve(Profile,true));
    foreach(string path in paths){
     publishToken.Report("Analisando "+(plan.Inputs.Count+1)+"/"+paths.Count+" • "+Path.GetFileName(path));
     SourceMedia m=renderer.Source(path,publishToken);plan.Inputs.Add(m);
     if(m.Width<plan.Profile.Width||m.Height<plan.Profile.Height)warnings+="Resolução abaixo de Full HD: "+Path.GetFileName(path)+"\n";
     if(m.Channels==0)warnings+="Sem áudio, será usado silêncio: "+Path.GetFileName(path)+"\n";
    }
   },delegate{
    foreach(ClipData known in cache.Values){
     if(!String.Equals(known.Get("ID"),plan.VideoId,StringComparison.OrdinalIgnoreCase))continue;
     warnings+="Video ID já registrado no inventário da aba. Uma substituição pode conservar o ID interno.\n";
     break;
    }
    if(plan.Test)warnings+="Modo teste envia de verdade com prefixo: "+name+"\n";
    if(warnings!=""&&!ConfirmPublication(warnings+"Prosseguir com a geração?")){FinishPublication("Geração dispensada.",false);return;}
    ShowStage("Preparando "+name+(paths.Count==1?" • clipe único":" • junção de "+paths.Count+" clipes"));
    Work(delegate{generated=renderer.Render(plan,publishToken);},ConfirmUpload);
   });
  }
  void SnapshotBeforeUpload(TransferControl token){
   token.Check();
   try{
    existing=PublicationCheck.Snapshot(Profile,token,DateTime.UtcNow.AddSeconds(Math.Min(30,plan.Profile.TimeoutSeconds)));
   }catch(OperationCanceledException){throw;}
   catch(Exception ex){
    token.Check();existing=null;
    bool proceed=(bool)Invoke((Func<bool>)delegate{
     return ConfirmPublication("API indisponível. "+ex.Message+"\nEnviar "+plan.VideoId+" sem conferência automática?");
    });
    if(!proceed)throw new OperationCanceledException();
   }
  }
  void ConfirmUpload(){
   if(Profile.ReadOnly)throw new InvalidOperationException("Perfil somente leitura.");
   FileInfo file=new FileInfo(generated);
   string remote=Profile.PublicationPath.TrimEnd('/')+"/"+file.Name;
   string message=Profile.Name+" • "+Profile.Host+":"+Profile.Port+"\nPasta de envio/importação: "+Profile.PublicationPath+"\n"+remote+"\nVideo ID: "+plan.VideoId+
    " • "+Ui.Size(file.Length)+"\nEnviar e autorizar substituição caso o nome já exista?";
   ShowStage("Aguardando confirmação do envio • "+file.Name);
   if(!ConfirmPublication(message)){FinishPublication("Envio dispensado.",false);return;}
   upload=new TransferJob{BeforeUpload=SnapshotBeforeUpload,Upload=true,Local=generated,Remote=remote,Expected=file.Length,LocalTime=file.LastWriteTimeUtc};
   AddJob(upload);ShowStage("Na fila de envio • "+file.Name);
   NextJob();
  }
  void WatchUpload(){
   publishStatus.Text="Envio FTP • "+Path.GetFileName(upload.Local)+" → "+Profile.Name+" • "+upload.Row.SubItems[2].Text;
   if(!Terminal(upload.State))return;
   if(upload.State!=QueueState.Completed){FinishPublication(publishStatus.Text,true);return;}
   upload=null;ftpCompleted=true;
   ShowStage("FTP concluído • conferindo novo Video ID no AirSpeed");
   string result=null;
   Work(delegate{result=PublicationCheck.Wait(Profile,plan,existing,publishToken);},delegate{FinishPublication(result,result.Contains("Blind Import"));});
  }
  void FinishPublication(string result,bool warn){
   uploadTimer.Stop();
   publishClock.Stop();publishProgress.Style=ProgressBarStyle.Blocks;
   publishStats.Text="Tempo total "+publishClock.Elapsed.ToString(@"hh\:mm\:ss")+"    •    Pico de RAM dos processos de mídia "+peakMiB+" MiB";
   publishProgress.Value=ftpCompleted?100:0;
   if(warn&&!publishToken.Cancelled)result=plan.VideoId+" • "+currentStage+" • "+result;
   if(publishToken.Cancelled)result=ftpCompleted?"FTP concluído. Conferência cancelada.":"Operação cancelada.";
   if(generated!=null){
    try{WorkFolders.Remove(Path.GetDirectoryName(generated),Path.GetFileName(generated));}
    catch(Exception ex){result+=" Limpeza: "+ex.Message;}
   }
   try{
    Directory.CreateDirectory(PublishFiles.DirectoryPath);
    File.AppendAllText(PublishFiles.Local(Profile,".log"),DateTime.UtcNow.ToString("o")+" "+plan.VideoId+" "+Path.GetFileName(generated)+" "+result+Environment.NewLine);
   }catch(Exception ex){result+=" Histórico indisponível: "+ex.Message;}
   generated=null;upload=null;publishing=false;publishFields.Enabled=true;stopPublish.Enabled=false;
   publishStatus.Text=result;Write(result+" • "+publishStats.Text);if(warn&&!publishToken.Cancelled)Theme.Message(result);
  }
 }
}
