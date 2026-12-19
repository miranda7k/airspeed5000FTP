using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AirSpeed {
 // 16:9 monitor for the preview. Frames arrive as BGR24 and are copied into one reused bitmap.
 class VideoScreen:Control {
  readonly Bitmap frame=new Bitmap(PreviewPlayer.Width,PreviewPlayer.Height,PixelFormat.Format24bppRgb);
  bool hasFrame;public string Message="";public bool Safe;
  public VideoScreen(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
  public void Show(byte[] bgr){
   if(bgr==null)return;
   BitmapData data=frame.LockBits(new Rectangle(0,0,frame.Width,frame.Height),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
   try{for(int y=0;y<frame.Height;y++)Marshal.Copy(bgr,y*frame.Width*3,new IntPtr(data.Scan0.ToInt64()+(long)y*data.Stride),frame.Width*3);}
   finally{frame.UnlockBits(data);}
   hasFrame=true;Message="";Invalidate();
  }
  public void Show(Image image){
   using(Graphics g=Graphics.FromImage(frame)){g.Clear(Color.Black);if(image!=null){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(image,0,0,frame.Width,frame.Height);}}
   hasFrame=image!=null;Invalidate();
  }
  public void Clear(string message){hasFrame=false;Message=message;Invalidate();}
  public Rectangle Picture {get{
   int w=Width,h=w*9/16;if(h>Height){h=Height;w=h*16/9;}
   return new Rectangle((Width-w)/2,(Height-h)/2,w,h);
  }}
  protected override void OnPaint(PaintEventArgs e){
   Graphics g=e.Graphics;g.Clear(Theme.Surface);Rectangle r=Picture;
   using(Brush black=new SolidBrush(Color.Black))g.FillRectangle(black,r);
   if(hasFrame){g.InterpolationMode=InterpolationMode.Bilinear;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(frame,r);}
   else TextRenderer.DrawText(g,Message,Font,r,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
   if(Safe&&hasFrame)using(Pen p=new Pen(Color.FromArgb(90,255,255,255)){DashStyle=DashStyle.Dash}){
    g.DrawRectangle(p,r.X+r.Width*0.05f,r.Y+r.Height*0.05f,r.Width*0.9f,r.Height*0.9f);
    g.DrawRectangle(p,r.X+r.Width*0.1f,r.Y+r.Height*0.1f,r.Width*0.8f,r.Height*0.8f);
   }
  }
  protected override void Dispose(bool disposing){if(disposing)frame.Dispose();base.Dispose(disposing);}
 }

 partial class ServerView {
  readonly TimelineView timeline=new TimelineView{Dock=DockStyle.Fill};
  readonly VideoScreen screen=new VideoScreen{Dock=DockStyle.Fill};
  readonly LevelMeter meter=new LevelMeter{Dock=DockStyle.Right,Width=26};
  readonly Label clock=new Label{AutoSize=true,Font=new Font("Consolas",11),Padding=new Padding(8,8,8,0)};
  readonly TextBox videoId=new TextBox{Width=200,MaxLength=32};
  readonly ComboBox templates=new ComboBox{Width=196,DropDownStyle=ComboBoxStyle.DropDownList};
  readonly CheckBox testMode=new CheckBox{Text="Teste • prefixo no nome",AutoSize=true,Padding=new Padding(6,6,0,0)};
  readonly NumericUpDown leftChannel=Number(1,1,64),rightChannel=Number(2,1,64);
  readonly Label clipTitle=new Label{AutoSize=false,Height=22,Dock=DockStyle.Top,AutoEllipsis=true,Font=new Font("Segoe UI",10,FontStyle.Bold)};
  readonly Label clipTimes=new Label{AutoSize=false,Height=40,Dock=DockStyle.Top,Font=new Font("Consolas",9)};
  readonly Label clipNotes=new Label{AutoSize=false,Dock=DockStyle.Fill};
  readonly Label publishStatus=new Label{AutoSize=false,Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
  readonly DarkProgress publishProgress=new DarkProgress{Dock=DockStyle.Fill};
  readonly StepTrack steps=new StepTrack("Fontes","Converter","Juntar","Validar","Enviar","Conferir ID"){Dock=DockStyle.Fill};
  readonly PublishFiles catalog=new PublishFiles();
  readonly System.Windows.Forms.Timer uploadTimer=new System.Windows.Forms.Timer{Interval=250};
  readonly System.Windows.Forms.Timer frameTimer=new System.Windows.Forms.Timer{Interval=15};
  readonly List<Control> editors=new List<Control>();
  FlatButton stopPublish,startPublish,playButton,markIn,markOut,resetTrim;
  Panel inspector;
  bool publishing;
  int loading;
  TransferControl publishToken;
  TransferJob upload;
  RenderJob plan;
  HashSet<string> existing;
  string generated;
  PreviewPlayer player;
  bool canToneMap;
  // Latest still requested while paused; older requests are skipped.
  double? stillWanted;Thread stillThread;readonly object stillGate=new object();
  readonly Queue<TimelineClip> sketches=new Queue<TimelineClip>();Thread sketchThread;volatile bool closing;
  internal Func<string,bool> ConfirmPublication=delegate(string text){
   return Theme.Message(text,"Montar e Publicar",MessageBoxButtons.YesNo)==DialogResult.Yes;
  };

  static NumericUpDown Number(int value,int min,int max){
   return new NumericUpDown{Minimum=min,Maximum=max,Value=value,Width=56,Margin=new Padding(3,6,10,3)};
  }
  static FlowLayoutPanel Stack(){
   return new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,AutoSize=true,WrapContents=false};
  }
  static FlowLayoutPanel Line(Control parent,params object[] fields){
   FlowLayoutPanel row=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0)};
   foreach(object field in fields)row.Controls.Add(field as Control??Theme.Keep(new Label{Text=(string)field,AutoSize=true,ForeColor=Theme.Muted,Padding=new Padding(0,9,2,0)}));
   parent.Controls.Add(row);return row;
  }
  static TableLayoutPanel Grid(int columns,int rows){
   TableLayoutPanel grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=columns,RowCount=rows,Margin=new Padding(0),Padding=new Padding(0)};
   return grid;
  }
  string Ffmpeg {get{return Thumbnails.Decoder(Profile);}}

  TabPage BuildPublish(){
   TabPage page=new TabPage("Montar e Publicar");
   TableLayoutPanel root=Grid(1,4);root.Padding=new Padding(10,8,10,8);page.Controls.Add(root);
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
   root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,248));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,64));

   // Destination and identity of the VT.
   TableLayoutPanel head=Grid(2,1);head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   Label destination=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,
    Text="Destino   "+Profile.Name+"  •  "+Profile.Host+":"+Profile.Port+"  •  "+Profile.FtpPath+"      Para mudar, use a aba de outro servidor."};
   head.Controls.Add(destination,0,0);
   FlowLayoutPanel identity=Line(head,"Video ID",videoId,testMode);identity.Anchor=AnchorStyles.Right;videoId.Margin=new Padding(6,8,8,0);
   head.Controls.Add(identity,1,0);root.Controls.Add(head,0,0);

   // Monitor on the left, clip inspector on the right.
   TableLayoutPanel middle=Grid(2,1);middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));middle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,330));
   Card monitor=new Card{Title="Prévia do VT",Dock=DockStyle.Fill,Margin=new Padding(0,0,8,8)};
   Panel transport=new Panel{Dock=DockStyle.Bottom,Height=44};
   FlowLayoutPanel keys=new FlowLayoutPanel{Dock=DockStyle.Left,AutoSize=true,WrapContents=false,Padding=new Padding(0,4,0,0)};
   Ui.Tool(keys,Glyph.Previous,"Início (Home)",delegate{SeekProgram(0);});
   Ui.Tool(keys,Glyph.FrameBack,"Quadro anterior (←)",delegate{SeekProgram(timeline.Playhead-1001/30000.0);});
   playButton=Ui.Button(keys,"Reproduzir",TogglePlay,Tone.Primary,Glyph.Play);playButton.AutoSize=false;playButton.Size=new Size(44,34);playButton.IconOnly=true;Ui.Tips.SetToolTip(playButton,"Reproduzir / pausar (Espaço)");
   Ui.Tool(keys,Glyph.FrameForward,"Próximo quadro (→)",delegate{SeekProgram(timeline.Playhead+1001/30000.0);});
   Ui.Tool(keys,Glyph.Next,"Fim (End)",delegate{SeekProgram(timeline.Total-1001/30000.0);});
   keys.Controls.Add(clock);
   CheckBox safe=new CheckBox{Text="Área segura",AutoSize=true,Dock=DockStyle.Right,Padding=new Padding(0,10,4,0)};
   safe.CheckedChanged+=delegate{screen.Safe=safe.Checked;screen.Invalidate();};
   transport.Controls.Add(keys);transport.Controls.Add(safe);
   monitor.Controls.Add(screen);monitor.Controls.Add(meter);monitor.Controls.Add(transport);
   meter.Margin=new Padding(6,0,0,0);
   middle.Controls.Add(monitor,0,0);

   inspector=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};
   Card clip=new Card{Title="Clipe selecionado",Dock=DockStyle.Fill};
   FlowLayoutPanel trims=new FlowLayoutPanel{Dock=DockStyle.Top,Height=44,WrapContents=false};
   markIn=Ui.Button(trims,"Entrada",delegate{timeline.MarkIn();},Tone.Secondary,Glyph.MarkIn);
   markOut=Ui.Button(trims,"Saída",delegate{timeline.MarkOut();},Tone.Secondary,Glyph.MarkOut);
   resetTrim=Ui.Button(trims,"Inteiro",ResetTrim,Tone.Ghost,Glyph.Refresh);
   Ui.Tips.SetToolTip(markIn,"Marcar entrada no quadro atual (I)");Ui.Tips.SetToolTip(markOut,"Marcar saída no quadro atual (O)");Ui.Tips.SetToolTip(resetTrim,"Usar o clipe inteiro");
   clipNotes.Padding=new Padding(0,6,0,0);
   clip.Controls.Add(clipNotes);clip.Controls.Add(trims);clip.Controls.Add(clipTimes);clip.Controls.Add(clipTitle);
   Card output=new Card{Title="Áudio e fundo",Dock=DockStyle.Bottom,Height=166,Margin=new Padding(0,8,0,0)};
   FlowLayoutPanel outputBody=Stack();outputBody.Dock=DockStyle.Fill;
   Line(outputBody,"Canal E",leftChannel,"Canal D",rightChannel);
   FlowLayoutPanel backdropRow=Line(outputBody,templates);templates.Margin=new Padding(0,6,4,0);
   Ui.Button(backdropRow,"Fundo…",EditBackdrop,Tone.Ghost,Glyph.Edit);
   outputBody.Controls.Add(Theme.Keep(new Label{Text="MXF OP1a • XDCAM HD422 50 Mb/s • 1080i59,94 • PCM 24 bits 48 kHz",AutoSize=true,ForeColor=Theme.Muted,Padding=new Padding(0,6,0,0),MaximumSize=new Size(300,0)}));
   output.Controls.Add(outputBody);
   Panel spacer=new Panel{Dock=DockStyle.Bottom,Height=8};
   inspector.Controls.Add(clip);inspector.Controls.Add(spacer);inspector.Controls.Add(output);
   middle.Controls.Add(inspector,1,0);root.Controls.Add(middle,0,1);

   // Timeline.
   Card edit=new Card{Title="Timeline",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8),Padding=new Padding(12,12,12,8)};
   TableLayoutPanel bar=Grid(2,1);bar.Dock=DockStyle.Top;bar.Height=40;bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   FlowLayoutPanel tools=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Dock=DockStyle.Fill};
   editors.Add(Ui.Button(tools,"Adicionar vídeos",AddVideos,Tone.Secondary,Glyph.Plus));
   editors.Add(Ui.Tool(tools,Glyph.Up,"Mover para a esquerda",delegate{MoveClip(-1);}));
   editors.Add(Ui.Tool(tools,Glyph.Down,"Mover para a direita",delegate{MoveClip(1);}));
   editors.Add(Ui.Tool(tools,Glyph.Remove,"Tirar da timeline (Delete)",delegate{RemoveClip(timeline.Selected);}));
   Ui.Tool(tools,Glyph.Refresh,"Ajustar zoom à largura",delegate{timeline.Fit();});
   bar.Controls.Add(tools,0,0);
   bar.Controls.Add(Theme.Keep(new Label{Text="Arraste as bordas para cortar • arraste o clipe para reordenar • I / O marcam entrada e saída • Espaço reproduz • Ctrl + roda faz zoom",
    Dock=DockStyle.Fill,ForeColor=Theme.Muted,TextAlign=ContentAlignment.MiddleRight,AutoEllipsis=true}),1,0);
   edit.Controls.Add(timeline);edit.Controls.Add(bar);
   root.Controls.Add(edit,0,2);

   // Progress and the single primary action.
   TableLayoutPanel foot=Grid(3,2);
   foot.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,440));foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   foot.RowStyles.Add(new RowStyle(SizeType.Percent,60));foot.RowStyles.Add(new RowStyle(SizeType.Percent,40));
   foot.Controls.Add(steps,0,0);foot.SetRowSpan(steps,2);
   foot.Controls.Add(publishStatus,1,0);foot.Controls.Add(publishProgress,1,1);
   publishStatus.Padding=new Padding(16,0,0,0);publishProgress.Margin=new Padding(16,0,10,6);
   FlowLayoutPanel actions=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Anchor=AnchorStyles.Right,Padding=new Padding(0,10,0,0)};
   stopPublish=Ui.Button(actions,"Cancelar",delegate{
    publishToken.Cancelled=true;
    if(upload!=null&&!Terminal(upload.State))CancelJob(upload);
   },Tone.Danger,Glyph.Close);
   startPublish=Ui.Button(actions,"Gerar e enviar ao playout",BeginPublication,Tone.Primary,Glyph.Send);
   startPublish.Height=36;stopPublish.Enabled=false;
   foot.Controls.Add(actions,2,0);foot.SetRowSpan(actions,2);
   root.Controls.Add(foot,0,3);
   editors.AddRange(new Control[]{videoId,testMode,leftChannel,rightChannel,templates,markIn,markOut,resetTrim});

   // Wiring.
   timeline.SelectionChanged+=ShowClip;
   timeline.Changed+=delegate{ShowClip();ProgramChanged();};
   timeline.Seek+=SeekProgram;
   timeline.Scrub+=delegate(int index,double source){if(player!=null&&player.Playing){StopPlayback();resumeAfterDrag=true;}RequestStill(timeline.StartOf(index)+Math.Max(0,source-timeline.Clips[index].Media.In));};
   timeline.PlayToggle+=TogglePlay;
   timeline.Released+=delegate{if(resumeAfterDrag){resumeAfterDrag=false;StartPlayback(timeline.Playhead);}};
   timeline.RemoveRequested+=RemoveClip;
   timeline.FilesDropped+=delegate(string[] files){if(publishing)return;try{AddSources(files);}catch(Exception ex){Theme.Message(ex.Message,"AirSpeed FTP",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
   leftChannel.ValueChanged+=delegate{ProgramChanged();};rightChannel.ValueChanged+=delegate{ProgramChanged();};
   templates.SelectedIndexChanged+=delegate{ProgramChanged();};
   page.Enter+=delegate{if(!publishing)LoadTemplates(templates.Text);};
   frameTimer.Tick+=delegate{PresentFrame();};
   uploadTimer.Tick+=delegate{WatchUpload();};
   page.Disposed+=delegate{
    closing=true;uploadTimer.Dispose();frameTimer.Dispose();
    if(player!=null)player.Dispose();
    foreach(TimelineClip c in timeline.Clips)c.Dispose();
   };
   LoadTemplates("");ShowClip();UpdateClock();
   steps.Reset();publishStatus.Text="Adicione os vídeos na ordem de exibição e digite o Video ID.";
   return page;
  }

  // ---- Clips ----------------------------------------------------------------------------------
  void AddVideos(){
   using(OpenFileDialog d=new OpenFileDialog{Multiselect=true,Title="Vídeos locais ou de rede, na ordem de exibição",
    Filter="Vídeos|*.mov;*.mp4;*.m4v;*.mxf;*.mts;*.m2ts;*.avi;*.mkv;*.mpg;*.mpeg;*.3gp|Todos os arquivos|*.*"}){
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    AddSources(d.FileNames);
   }
  }
  internal void AddSources(IEnumerable<string> paths){
   string ffmpeg=Ffmpeg;FfmpegRenderer renderer=new FfmpegRenderer(ffmpeg);
   List<string> list=new List<string>(paths);
   if(timeline.Clips.Count+loading+list.Count>RenderJob.MaxInputs)throw new ArgumentException("Máximo de "+RenderJob.MaxInputs+" vídeos por VT.");
   list.Sort(StringComparer.OrdinalIgnoreCase);
   loading+=list.Count;publishStatus.Text="Lendo "+list.Count+(list.Count==1?" vídeo…":" vídeos…");
   BackgroundWorker task=new BackgroundWorker();List<SourceMedia> found=new List<SourceMedia>();List<string> failed=new List<string>();
   task.DoWork+=delegate{
    TransferControl token=new TransferControl();
    foreach(string path in list){try{found.Add(renderer.Source(path,token));}catch(Exception ex){failed.Add(Path.GetFileName(path)+": "+ex.Message);}}
    canToneMap=renderer.CanToneMap(token);
   };
   task.RunWorkerCompleted+=delegate{
    task.Dispose();loading-=list.Count;if(IsDisposed)return;
    foreach(SourceMedia m in found)AddClip(m);
    int conform=0;foreach(TimelineClip c in timeline.Clips)if(c.Media.NeedsConform)conform++;
    publishStatus.Text=timeline.Clips.Count+" vídeo(s) na timeline"+(conform>0?" • "+conform+" com cadência ajustada automaticamente para 29,97":"")+".";
    if(failed.Count>0)Theme.Message("Não foi possível ler:\n"+String.Join("\n",failed.ToArray()));
   };
   task.RunWorkerAsync();
  }
  internal void AddClip(SourceMedia media){
   TimelineClip clip=new TimelineClip{Media=media};
   timeline.Clips.Add(clip);timeline.Selected=timeline.Clips.Count-1;timeline.Fit();
   ProgramChanged();ShowClip();
   lock(sketches){sketches.Enqueue(clip);if(sketchThread==null){sketchThread=new Thread(Sketch){IsBackground=true,Name="timeline-sketch"};sketchThread.Start();}}
  }
  // Filmstrip and waveform, one clip at a time so the timeline never competes with a conversion.
  void Sketch(){
   while(!closing){
    TimelineClip clip;
    lock(sketches){if(sketches.Count==0){sketchThread=null;return;}clip=sketches.Dequeue();}
    try{
     string ffmpeg=Ffmpeg;if(ffmpeg==null)continue;
     while(publishing&&!closing)Thread.Sleep(500);
     Func<bool> stop=delegate{return closing||!timeline.Clips.Contains(clip);};
     int count=(int)Math.Max(4,Math.Min(16,clip.Media.Seconds/4));
     List<byte[]> thumbs=MediaSketch.Thumbs(ffmpeg,clip.Media,count,stop);
     List<Bitmap> pictures=new List<Bitmap>();foreach(byte[] t in thumbs)pictures.Add(TimelineClip.Picture(t,MediaSketch.ThumbWidth,MediaSketch.ThumbHeight));
     OnUi(delegate{clip.Thumbs.AddRange(pictures);timeline.Invalidate();});
     float[] wave=MediaSketch.Waveform(ffmpeg,clip.Media,stop);
     OnUi(delegate{clip.Wave=wave;timeline.Invalidate();});
    }catch(Exception ex){OnUi(delegate{Write("Timeline: "+ex.Message);});}
   }
  }
  void OnUi(Action action){if(closing||IsDisposed||!IsHandleCreated)return;try{BeginInvoke(action);}catch(InvalidOperationException){}}
  void MoveClip(int delta){
   int i=timeline.Selected,j=i+delta;
   if(i<0||j<0||j>=timeline.Clips.Count)return;
   TimelineClip c=timeline.Clips[i];timeline.Clips.RemoveAt(i);timeline.Clips.Insert(j,c);timeline.Selected=j;timeline.Commit(true);
  }
  void RemoveClip(int index){
   if(publishing||index<0||index>=timeline.Clips.Count)return;
   TimelineClip c=timeline.Clips[index];timeline.Clips.RemoveAt(index);c.Dispose();
   timeline.Selected=Math.Min(index,timeline.Clips.Count-1);timeline.Fit();timeline.Commit(true);
  }
  void ResetTrim(){
   if(timeline.Selected<0)return;SourceMedia m=timeline.Clips[timeline.Selected].Media;m.In=0;m.Out=-1;timeline.Commit(true);
  }
  void ShowClip(){
   int i=timeline.Selected;bool has=i>=0&&i<timeline.Clips.Count;
   foreach(Control c in new Control[]{markIn,markOut,resetTrim})c.Enabled=has&&!publishing;
   if(!has){
    clipTitle.Text=timeline.Clips.Count==0?"Nenhum vídeo":"Selecione um clipe";clipTimes.Text="";
    clipNotes.Text="Coloque o FFmpeg portátil com o ffprobe em Decodificador…, na aba Arquivos. A cadência, a rotação e o áudio de cada vídeo são conferidos ao adicionar.";
    return;
   }
   SourceMedia m=timeline.Clips[i].Media;
   clipTitle.Text=(i+1)+". "+Path.GetFileName(m.Path);
   clipTimes.Text="Entrada "+Timecode.Format(m.In)+"   Saída "+Timecode.Format(m.End)+"\nDuração "+Timecode.Format(m.Duration)+"   de "+Timecode.Format(m.Seconds);
   List<string> notes=m.Diagnosis();
   string head=m.Codec.ToUpperInvariant()+" • "+m.Width+" × "+m.Height+" • "+m.RateLabel+" • "+(m.Channels==0?"sem áudio":m.Channels+(m.Channels==1?" canal":" canais")+" em "+m.Tracks.Count+(m.Tracks.Count==1?" faixa":" faixas"));
   if(m.Hdr&&!canToneMap)notes.Add("Este FFmpeg não tem zscale: as cores HDR podem sair lavadas. Use um FFmpeg com zscale ou exporte em SDR.");
   clipNotes.Text=head+"\n\n"+(notes.Count==0?"Cadência e formato compatíveis: sem conversão de tempo.":"• "+String.Join("\n• ",notes.ToArray()));
  }

  // ---- Preview -------------------------------------------------------------------------------
  // A copy of the program as it is now, so playback threads never see half-applied edits.
  RenderJob Snapshot(){
   RenderJob job=new RenderJob{Profile=PublishFiles.LoadProfile(Profile),Template=templates.SelectedItem as Backdrop,Left=(int)leftChannel.Value,Right=(int)rightChannel.Value,VideoId=videoId.Text.Trim()};
   foreach(TimelineClip c in timeline.Clips)job.Inputs.Add(c.Media.Copy());
   return job;
  }
  bool EnsurePlayer(){
   if(player!=null)return true;
   string ffmpeg=Ffmpeg;
   if(ffmpeg==null){screen.Clear("Configure o FFmpeg em Decodificador…, na aba Arquivos, para pré-visualizar.");return false;}
   player=new PreviewPlayer(ffmpeg);
   if(!player.HasSound)Write("Prévia sem saída de som neste computador; o vídeo segue o relógio do sistema.");
   return true;
  }
  void ProgramChanged(){
   UpdateClock();
   if(timeline.Clips.Count==0){StopPlayback();PreviewBackground();return;}
   if(player!=null&&player.Playing){double at=Math.Min(timeline.Playhead,timeline.Total);StartPlayback(at);}
   else{if(player!=null&&player.Paused)player.Stop();RequestStill(timeline.Playhead);}
  }
  void TogglePlay(){
   if(timeline.Clips.Count==0||publishing)return;
   if(player!=null&&player.Playing){player.Pause();frameTimer.Stop();SetPlayIcon(false);return;}
   if(player!=null&&player.Paused&&!player.Ended&&Math.Abs(player.Position-timeline.Playhead)<0.1){player.Resume();frameTimer.Start();SetPlayIcon(true);return;}
   double at=timeline.Playhead>=timeline.Total-0.05?0:timeline.Playhead;
   StartPlayback(at);
  }
  void StartPlayback(double at){
   if(!EnsurePlayer())return;
   try{player.Load(Snapshot(),canToneMap);}catch(Exception ex){publishStatus.Text=ex.Message;return;}
   player.Play(at);meter.Clear();frameTimer.Start();SetPlayIcon(true);timeline.Focus();
  }
  void StopPlayback(){if(player!=null)player.Stop();frameTimer.Stop();SetPlayIcon(false);meter.Clear();}
  void SetPlayIcon(bool playing){if(playButton==null)return;playButton.Icon=playing?Glyph.Pause:Glyph.Play;}
  void PresentFrame(){
   if(player==null)return;
   PreviewFrame frame=player.Take();
   if(frame!=null){screen.Show(frame.Pixels);player.Recycle(frame);}
   double[] level=player.Levels();if(level!=null)meter.Push(level[0],level[1]);
   if(!player.Paused)timeline.Playhead=player.Position;
   UpdateClock();
   if(player.Error!=null){publishStatus.Text="Prévia: "+player.Error;Write("Prévia: "+player.Error);StopPlayback();return;}
   if(player.Ended){frameTimer.Stop();SetPlayIcon(false);timeline.Playhead=timeline.Total;}
  }
  bool resumeAfterDrag;
  void SeekProgram(double at){
   if(timeline.Clips.Count==0)return;
   at=Math.Max(0,Math.Min(timeline.Total-1001/30000.0,at));timeline.Playhead=at;UpdateClock();
   // While the mouse drags the playhead, show stills and resume on release instead of restarting ffmpeg on every move.
   if(player!=null&&player.Playing&&timeline.Dragging){StopPlayback();resumeAfterDrag=true;RequestStill(at);}
   else if(player!=null&&player.Playing)StartPlayback(at);
   else{if(player!=null&&player.Paused)player.Stop();RequestStill(at);}
  }
  RenderJob stillJob;
  // Scrubbing: decode only the newest requested frame; requests made meanwhile are merged.
  void RequestStill(double at){
   if(timeline.Clips.Count==0||!EnsurePlayer())return;
   RenderJob job;try{job=Snapshot();}catch(Exception ex){publishStatus.Text=ex.Message;return;}
   string ffmpeg=Ffmpeg;bool tone=canToneMap;
   lock(stillGate){
    stillWanted=at;stillJob=job;
    if(stillThread!=null)return;
    stillThread=new Thread(delegate(){
     while(!closing){
      double want;RenderJob current;
      lock(stillGate){if(!stillWanted.HasValue){stillThread=null;return;}want=stillWanted.Value;current=stillJob;stillWanted=null;}
      byte[] pixels=null;
      try{using(PreviewPlayer still=new PreviewPlayer(ffmpeg,false)){still.Load(current,tone);pixels=still.Still(want);}}
      catch(Exception ex){string text=ex.Message;OnUi(delegate{publishStatus.Text="Prévia: "+text;});}
      if(pixels!=null)OnUi(delegate{if(player==null||!player.Playing)screen.Show(pixels);});
     }
    }){IsBackground=true,Name="preview-still"};
    stillThread.Start();
   }
  }
  void UpdateClock(){clock.Text=Timecode.Format(timeline.Playhead)+"  /  "+Timecode.Format(timeline.Total);}

  // ---- Backdrops -----------------------------------------------------------------------------
  void LoadTemplates(string select){
   templates.Items.Clear();templates.Items.Add("Sem fundo • barras pretas");
   try{foreach(Backdrop b in catalog.Load())templates.Items.Add(b);}
   catch(Exception ex){publishStatus.Text="Catálogo indisponível: "+ex.Message;}
   templates.SelectedIndex=Math.Max(0,templates.FindStringExact(select));
  }
  static Bitmap BackdropPicture(Backdrop b,int width,int height){
   Bitmap preview=new Bitmap(width,height);
   try{
    using(Graphics g=Graphics.FromImage(preview)){
     g.Clear(Color.Black);
     if(b!=null){
      using(Image image=Image.FromFile(b.ImagePath)){
       g.DrawImage(image,0,0,width,height);
       float x=(float)width/image.Width,y=(float)height/image.Height;
       using(Pen pen=new Pen(Theme.Accent,2))g.DrawRectangle(pen,b.X*x,b.Y*y,Math.Max(1,b.W*x-1),Math.Max(1,b.H*y-1));
      }
     }
    }
    return preview;
   }catch{preview.Dispose();throw;}
  }
  static void DrawBackground(PictureBox box,Backdrop b){
   if(box.Image!=null){box.Image.Dispose();box.Image=null;}
   box.Image=BackdropPicture(b,box.Width,box.Height);
  }
  void PreviewBackground(){
   try{
    Backdrop b=templates.SelectedItem as Backdrop;
    if(b==null){screen.Clear("Adicione vídeos para montar o VT.\nA prévia mostra o resultado com fundo, cortes e canais escolhidos.");return;}
    using(Bitmap image=BackdropPicture(b,PreviewPlayer.Width,PreviewPlayer.Height))screen.Show(image);
   }catch(Exception ex){publishStatus.Text="Imagem indisponível: "+ex.Message;}
  }
  void EditBackdrop(){
   OutputProfile p=PublishFiles.LoadProfile(Profile);
   Backdrop old=templates.SelectedItem as Backdrop??new Backdrop{Name="",W=p.Width,H=p.Height};
   using(Form dialog=new Form{Text="Fundo • salve com outro nome para criar",ClientSize=new Size(640,560),StartPosition=FormStartPosition.CenterParent,AutoScroll=true,Font=Font}){
    FlowLayoutPanel body=Stack();body.Padding=new Padding(12);dialog.Controls.Add(body);
    TextBox name=new TextBox{Text=old.Name,Width=320};
    TextBox path=new TextBox{Text=old.ImagePath,Width=425,ReadOnly=true};
    NumericUpDown x=Number(old.X,0,p.Width),y=Number(old.Y,0,p.Height),w=Number(old.W,2,p.Width),h=Number(old.H,2,p.Height);
    foreach(NumericUpDown n in new NumericUpDown[]{x,y,w,h})n.Width=70;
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
    },Tone.Secondary,Glyph.Folder);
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
     catalog.Save(items);LoadTemplates(item.Name);dialog.Close();
    },Tone.Primary,Glyph.Check);
    Theme.Apply(dialog);dialog.ShowDialog(this);if(image.Image!=null)image.Image.Dispose();
   }
  }

  // ---- Publication ---------------------------------------------------------------------------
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
  void Editing(bool enabled){
   foreach(Control c in editors)c.Enabled=enabled;
   timeline.Enabled=enabled;startPublish.Enabled=enabled;stopPublish.Enabled=!enabled;ShowClip();
  }
  void Step(int index,string text){steps.Set(index,StepState.Active);publishStatus.Text=text;}
  void BeginPublication(){
   if(publishing)return;
   if(Profile.ReadOnly)throw new InvalidOperationException("Perfil somente leitura.");
   if(loading>0)throw new InvalidOperationException("Aguarde a leitura dos vídeos.");
   if(timeline.Clips.Count<1)throw new ArgumentException("Adicione ao menos um vídeo à timeline.");
   plan=Snapshot();plan.Test=testMode.Checked;
   string name=plan.Profile.FileName(plan.VideoId,plan.Test);
   new JoinPlanner().Plan(plan);
   FfmpegRenderer renderer=new FfmpegRenderer(Ffmpeg);
   StopPlayback();
   publishing=true;Editing(false);publishProgress.Value=0;steps.Reset();
   Step(0,"Conferindo fontes e Video ID…");publishToken=new TransferControl();
   publishToken.Progress=delegate(long done,long total){
    if(total>0)OnUi(delegate{publishProgress.Value=(int)(100.0*done/total);});
   };
   renderer.Stage=delegate(string stage){
    OnUi(delegate{
     int step=stage.StartsWith("Juntando")?2:stage.StartsWith("Validando")?3:1;
     Step(step,stage);
    });
   };
   string warnings="";
   int conform=0,low=0,silent=0;
   foreach(SourceMedia m in plan.Inputs){
    if(m.NeedsConform)conform++;
    if(Math.Max(m.Width,m.Height)<plan.Profile.Width&&Math.Min(m.Width,m.Height)<plan.Profile.Height)low++;
    if(m.Channels==0)silent++;
   }
   if(low>0)warnings+=low+" vídeo(s) abaixo de Full HD.\n";
   if(silent>0)warnings+=silent+" vídeo(s) sem áudio: será usado silêncio.\n";
   Work(delegate{
    foreach(SourceMedia m in plan.Inputs)if(!File.Exists(m.Path))throw new FileNotFoundException("Fonte indisponível: "+m.Path);
    existing=PublicationCheck.Find(Profile,plan.VideoId,publishToken,DateTime.UtcNow.AddSeconds(plan.Profile.TimeoutSeconds));
   },delegate{
    if(existing.Count>0)warnings+="Video ID já existe neste AirSpeed. Uma substituição pode não gerar novo ID interno.\n";
    if(plan.Test)warnings+="Modo teste envia de verdade com prefixo: "+name+"\n";
    if(warnings!=""&&!ConfirmPublication(warnings+(conform>0?conform+" vídeo(s) terão a cadência ajustada para 29,97.\n":"")+"Prosseguir com a geração?")){FinishPublication("Geração dispensada.",false);return;}
    Step(1,"Convertendo clipes…");
    Work(delegate{generated=renderer.Render(plan,publishToken);},ConfirmUpload);
   });
  }
  void ConfirmUpload(){
   if(Profile.ReadOnly)throw new InvalidOperationException("Perfil somente leitura.");
   steps.Set(4,StepState.Waiting);
   FileInfo file=new FileInfo(generated);
   string remote=Profile.FtpPath.TrimEnd('/')+"/"+file.Name;
   string message=Profile.Name+" • "+Profile.Host+":"+Profile.Port+"\n"+remote+"\nVideo ID: "+plan.VideoId+
    " • "+Ui.Size(file.Length)+" • "+Timecode.Format(JoinPlanner.SecondsAt(JoinPlanner.FramesOf(SumDuration(plan))))+"\nEnviar e autorizar substituição caso o nome já exista?";
   if(!ConfirmPublication(message)){FinishPublication("Envio dispensado.",false);return;}
   upload=new TransferJob{Upload=true,Local=generated,Remote=remote,Expected=file.Length,LocalTime=file.LastWriteTimeUtc};
   publishProgress.Value=0;Step(4,"Aguardando vaga na fila…");
   AddJob(upload);uploadTimer.Start();NextJob();
  }
  static double SumDuration(RenderJob job){double t=0;foreach(SourceMedia m in job.Inputs)t+=m.Duration;return t;}
  void WatchUpload(){
   publishProgress.Value=upload.Percent;publishStatus.Text="FTP • "+upload.Row.SubItems[2].Text;
   if(!Terminal(upload.State))return;
   uploadTimer.Stop();
   if(upload.State!=QueueState.Completed){FinishPublication(publishStatus.Text,true);return;}
   Step(5,"FTP concluído • conferindo novo Video ID…");
   string result=null;
   Work(delegate{result=PublicationCheck.Wait(Profile,plan,existing,publishToken);},delegate{steps.Set(6,StepState.Done);FinishPublication(result,false);});
  }
  void FinishPublication(string result,bool warn){
   uploadTimer.Stop();
   if(publishToken.Cancelled)result=upload!=null&&upload.State==QueueState.Completed?"FTP concluído. Conferência cancelada.":"Operação cancelada.";
   if(warn||publishToken.Cancelled){for(int i=0;i<6;i++)if(steps.State(i)==StepState.Active)steps.Set(i,StepState.Failed);}
   if(generated!=null){
    try{File.Delete(generated);Directory.Delete(Path.GetDirectoryName(generated));}
    catch(Exception ex){result+=" Limpeza: "+ex.Message;}
   }
   try{
    Directory.CreateDirectory(PublishFiles.DirectoryPath);
    File.AppendAllText(PublishFiles.Local(Profile,".log"),DateTime.UtcNow.ToString("o")+" "+plan.VideoId+" "+Path.GetFileName(generated)+" "+plan.Inputs.Count+" clipe(s) "+result+Environment.NewLine);
   }catch(Exception ex){result+=" Histórico indisponível: "+ex.Message;}
   generated=null;upload=null;publishing=false;Editing(true);
   publishStatus.Text=result;Write(result);if(warn&&!publishToken.Cancelled)Theme.Message(result);
  }
 }
}
