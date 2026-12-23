using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
namespace AirSpeed {
 partial class ServerView {
  // Queue state and reservations are changed only on the UI thread.
  static readonly HashSet<string> transferTargets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  long queueSequence;bool scheduling;ListViewItem hotRow;int hotColumn=-1;readonly Ease hotEase=new Ease(.06);
  void Hover(ListViewItem row,int column){
   if(column<7)row=null;if(row==null)column=-1;if(row==hotRow&&column==hotColumn)return;
   ListViewItem old=hotRow;hotRow=row;hotColumn=column;hotEase.Value=0;hotEase.Target=1;
   if(old!=null&&old.ListView==jobs)jobs.Invalidate(old.Bounds);jobs.Cursor=row!=null&&row.SubItems[column].Text!="—"?Cursors.Hand:Cursors.Default;
   if(row!=null)Motion.Run(jobs,delegate(double dt){if(jobs.IsDisposed||hotRow==null||hotRow.ListView!=jobs)return false;bool more=hotEase.Step(dt);jobs.Invalidate(hotRow.Bounds);return more;});
  }
  static bool Terminal(QueueState state){return state==QueueState.Completed||state==QueueState.Failed||state==QueueState.Cancelled;}
  Control BuildQueue(){
   TableLayoutPanel panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,44));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Fill};panel.Controls.Add(bar);
   bar.Controls.Add(new Label{Text="Simultâneas neste AirSpeed",AutoSize=true,Padding=new Padding(0,10,0,0)});
   NumericUpDown parallel=new NumericUpDown{Minimum=1,Maximum=4,Value=Math.Max(1,Math.Min(4,Profile.ParallelTransfers)),Width=48,Margin=new Padding(3,8,8,3)};bar.Controls.Add(parallel);
   parallel.ValueChanged+=delegate{Profile.ParallelTransfers=(int)parallel.Value;try{save();}catch(Exception ex){Write("Não foi possível salvar simultâneas: "+ex.Message);}NextJob();};
   Ui.Button(bar,"Limpar finalizados",ClearFinished);Ui.Button(bar,"Remover pendentes",delegate{foreach(TransferJob job in new List<TransferJob>(pending))RemoveJob(job);NextJob();});
   bar.Controls.Add(new Label{Text="Pausa libera a conexão; continuar reinicia o item. Limite global: 4.",AutoSize=true,Padding=new Padding(8,10,0,0)});
   panel.Controls.Add(jobs);jobs.Columns.Add("Arquivo",190);jobs.Columns.Add("Operação",75);jobs.Columns.Add("Estado",145);jobs.Columns.Add("Progresso",95);jobs.Columns.Add("Velocidade",90);jobs.Columns.Add("Restante",85);jobs.Columns.Add("Transferido",150);
   jobs.Columns.Add("Prioridade",80);jobs.Columns.Add("Pausa",80);jobs.Columns.Add("Cancelar",70);jobs.Columns.Add("Remover",70);Ui.Fill(jobs,0,170);
   // Keep the core monitor column indices stable, while bringing controls into view.
   jobs.Columns[7].DisplayIndex=2;jobs.Columns[8].DisplayIndex=3;jobs.Columns[9].DisplayIndex=4;jobs.Columns[10].DisplayIndex=5;
   jobs.Tag="progress";jobs.DrawSubItem+=DrawJob;jobs.ShowItemToolTips=true;
   jobs.MouseMove+=delegate(object sender,MouseEventArgs e){ListViewHitTestInfo hit=jobs.HitTest(e.Location);Hover(hit.Item,hit.Item==null||hit.SubItem==null?-1:hit.Item.SubItems.IndexOf(hit.SubItem));};jobs.MouseLeave+=delegate{Hover(null,-1);};
   jobs.MouseClick+=delegate(object sender,MouseEventArgs e){ListViewHitTestInfo hit=jobs.HitTest(e.Location);if(hit.Item==null)return;TransferJob job=(TransferJob)hit.Item.Tag;
    if(e.Button==MouseButtons.Right){ShowJobMenu(job,e.Location);return;}if(e.Button!=MouseButtons.Left||hit.SubItem==null)return;
    int column=hit.Item.SubItems.IndexOf(hit.SubItem);if(column==7)ShowPriority(job,e.Location);else if(column==8)TogglePause(job);else if(column==9)CancelJob(job);else if(column==10)RemoveJob(job);NextJob();
   };
   jobs.KeyDown+=delegate(object sender,KeyEventArgs e){List<TransferJob> selected=new List<TransferJob>();foreach(ListViewItem item in jobs.SelectedItems)selected.Add((TransferJob)item.Tag);if(e.KeyCode==Keys.Delete){foreach(TransferJob job in selected)RemoveJob(job);e.Handled=true;}else if(e.KeyCode==Keys.Space){foreach(TransferJob job in selected)TogglePause(job);e.Handled=true;}NextJob();};
   return panel;
  }
  void ShowPriority(TransferJob job,Point point){if(job.State!=QueueState.Pending&&job.State!=QueueState.Paused)return;ContextMenuStrip menu=new ContextMenuStrip{BackColor=Theme.Surface,ForeColor=Theme.Text};for(int i=2;i>=0;i--){int priority=i;ToolStripMenuItem item=new ToolStripMenuItem(PriorityText(i)){Checked=job.Priority==i};item.Click+=delegate{SetPriority(job,priority);};menu.Items.Add(item);}menu.Closed+=delegate{menu.Dispose();};menu.Show(jobs,point);}
  void ShowJobMenu(TransferJob job,Point point){ContextMenuStrip menu=new ContextMenuStrip{BackColor=Theme.Surface,ForeColor=Theme.Text};ToolStripMenuItem pause=new ToolStripMenuItem(job.State==QueueState.Paused?"Continuar (reinicia o item)":"Pausar"){Enabled=job.State==QueueState.Pending||job.State==QueueState.Running||job.State==QueueState.Paused};pause.Click+=delegate{TogglePause(job);NextJob();};menu.Items.Add(pause);ToolStripMenuItem cancel=new ToolStripMenuItem("Cancelar item"){Enabled=!Terminal(job.State)&&job.State!=QueueState.Cancelling};cancel.Click+=delegate{CancelJob(job);NextJob();};menu.Items.Add(cancel);ToolStripMenuItem remove=new ToolStripMenuItem("Remover da fila"){Enabled=job.State==QueueState.Pending||job.State==QueueState.Paused||Terminal(job.State)};remove.Click+=delegate{RemoveJob(job);NextJob();};menu.Items.Add(remove);menu.Closed+=delegate{menu.Dispose();};menu.Show(jobs,point);}
  static string PriorityText(int priority){return priority==2?"Alta":priority==0?"Baixa":"Normal";}
  void SetPriority(TransferJob job,int priority){if(job.State!=QueueState.Pending&&job.State!=QueueState.Paused)return;job.Priority=Math.Max(0,Math.Min(2,priority));UpdateJob(job);SortQueue();}
  void SortQueue(){jobs.ListViewItemSorter=new QueueSorter();jobs.Sort();}
  sealed class QueueSorter:System.Collections.IComparer {
   static int Group(TransferJob job){return job.State==QueueState.Running||job.State==QueueState.Pausing||job.State==QueueState.Cancelling?0:job.State==QueueState.Pending?1:job.State==QueueState.Paused?2:3;}
   public int Compare(object a,object b){TransferJob x=(TransferJob)((ListViewItem)a).Tag,y=(TransferJob)((ListViewItem)b).Tag;int group=Group(x).CompareTo(Group(y));if(group!=0)return group;int priority=y.Priority.CompareTo(x.Priority);return Group(x)==1&&priority!=0?priority:x.Sequence.CompareTo(y.Sequence);}
  }
  void UpdateJob(TransferJob job){
   job.Row.SubItems[7].Text=PriorityText(job.Priority);job.Row.SubItems[8].Text=job.State==QueueState.Paused?"Continuar":job.State==QueueState.Pending||job.State==QueueState.Running?"Pausar":"—";
   job.Row.SubItems[9].Text=!Terminal(job.State)&&job.State!=QueueState.Cancelling?"Cancelar":"—";
   job.Row.SubItems[10].Text=Terminal(job.State)||job.State==QueueState.Pending||job.State==QueueState.Paused?"Remover":"—";
   job.Row.ToolTipText=job.Local+"\nPrioridade: clique para alterar pendentes. Espaço: pausar/continuar. Delete: remover pendente/finalizado.\nContinuar reinicia a transferência desde o começo.";jobs.Invalidate();
  }
  void SetState(TransferJob job,QueueState state,string text){job.State=state;job.Row.SubItems[2].Text=text;UpdateJob(job);}
  void MarkStopped(TransferJob job,string state){if(job.Automatic==null)return;job.Automatic.State=state;job.Automatic.Message="Interrompido pelo operador na fila. Use Rearmar falhas para permitir nova tentativa.";job.Automatic.Attempts=3;job.Automatic.RetryAfter=DateTime.MaxValue;PersistAutomation();}
  void TogglePause(TransferJob job){
   if(job.State==QueueState.Pending){SetState(job,QueueState.Paused,"Pausado");if(job.Automatic!=null){job.Automatic.State="Pausado";PersistAutomation();}}
   else if(job.State==QueueState.Running){SetState(job,QueueState.Pausing,"Pausando…");job.Control.Cancelled=true;}
   else if(job.State==QueueState.Paused){SetState(job,QueueState.Pending,"Aguardando");if(job.Automatic!=null){job.Automatic.State="Na fila";PersistAutomation();}}
   SortQueue();
  }
  void CancelJob(TransferJob job){
   if(Terminal(job.State)||job.State==QueueState.Cancelling)return;
   if(job.State==QueueState.Running||job.State==QueueState.Pausing){SetState(job,QueueState.Cancelling,"Cancelando…");job.Control.Cancelled=true;}
   else{pending.Remove(job);SetState(job,QueueState.Cancelled,"Cancelado");MarkStopped(job,"Cancelado");}
   SortQueue();
  }
  void RemoveJob(TransferJob job){if(job.State!=QueueState.Pending&&job.State!=QueueState.Paused&&!Terminal(job.State))return;if(!Terminal(job.State)){pending.Remove(job);SetState(job,QueueState.Cancelled,"Removido");MarkStopped(job,"Removido");}jobs.Items.Remove(job.Row);}
  void ClearFinished(){List<TransferJob> finished=new List<TransferJob>();foreach(ListViewItem row in jobs.Items){TransferJob job=(TransferJob)row.Tag;if(Terminal(job.State))finished.Add(job);}foreach(TransferJob job in finished)jobs.Items.Remove(job.Row);}
  void Cancel(){if(Profile.AutomationEnabled)monitor.Checked=false;foreach(TransferJob job in new List<TransferJob>(pending))CancelJob(job);foreach(TransferJob job in new List<TransferJob>(active))CancelJob(job);if(control!=null)control.Cancelled=true;if(inventoryControl!=null)inventoryControl.Cancelled=true;nextInventory=DateTime.UtcNow.AddSeconds(Math.Max(10,Profile.RefreshSeconds));Write("Cancelamento da fila solicitado. Arquivos concluídos e parciais foram preservados.");}
  void DrawJob(object sender,DrawListViewSubItemEventArgs e){if(e.ColumnIndex>=7){Theme.DrawCell(sender,e);TransferJob item=(TransferJob)e.Item.Tag;bool enabled=e.SubItem.Text!="—"&&(e.ColumnIndex!=7||item.State==QueueState.Pending||item.State==QueueState.Paused);if(enabled){Tone tone=e.ColumnIndex==7?Tone.Secondary:e.ColumnIndex==8?(item.State==QueueState.Paused?Tone.Success:Tone.Warning):Tone.Danger;bool hot=e.Item==hotRow&&e.ColumnIndex==hotColumn;FlatButton.DrawCell(e.Graphics,Rectangle.Inflate(e.Bounds,-3,-1),e.SubItem.Text,jobs.Font,tone,hot?hotEase.Value:0,Theme.Surface);}return;}if(e.ColumnIndex!=3){Theme.DrawCell(sender,e);return;}e.DrawBackground();TransferJob job=e.Item.Tag as TransferJob;if(job==null)return;Rectangle bar=Rectangle.Inflate(e.Bounds,-5,-6);using(Brush background=new SolidBrush(Color.FromArgb(44,57,74)))e.Graphics.FillRectangle(background,bar);Rectangle fill=bar;fill.Width=(int)(bar.Width*Math.Max(0,job.Percent)/100.0);using(Brush foreground=new SolidBrush(Theme.Accent))e.Graphics.FillRectangle(foreground,fill);TextRenderer.DrawText(e.Graphics,job.Percent<0?"—":job.Percent+"%",jobs.Font,e.Bounds,Theme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}
  void AddJob(TransferJob job){job.Sequence=queueSequence++;job.State=QueueState.Pending;job.Row=new ListViewItem(new string[]{Path.GetFileName(job.Local),job.Upload?"Upload":"Download","Aguardando","","—","—","—","","","",""});job.Row.Tag=job;jobs.Items.Add(job.Row);pending.Add(job);UpdateJob(job);SortQueue();}
  string TargetKey(TransferJob job){return job.Upload?"ftp:"+Profile.Host+":"+Profile.Port+job.Remote:"local:"+Path.GetFullPath(job.Local);}
  void NextJob(){
   if(scheduling||worker!=null||inventoryWorker!=null||IsDisposed)return;scheduling=true;
   try{
    pending.Sort(delegate(TransferJob a,TransferJob b){int priority=b.Priority.CompareTo(a.Priority);return priority!=0?priority:a.Sequence.CompareTo(b.Sequence);});
    foreach(TransferJob job in new List<TransferJob>(pending)){
     if(job.State!=QueueState.Pending)continue;
     if(job.Automatic!=null&&(!Profile.AutomationEnabled||!Profile.Rules.Exists(delegate(DownloadRule rule){return rule.Id==job.Automatic.RuleId&&rule.Enabled;}))){CancelJob(job);continue;}
     if(active.Count>=Math.Max(1,Math.Min(4,Profile.ParallelTransfers)))break;
     string key;try{key=TargetKey(job);}catch(Exception ex){pending.Remove(job);SetState(job,QueueState.Failed,"Falhou: "+ex.Message);if(job.Automatic!=null){AutomationPlanner.Finish(job.Automatic,ex,DateTime.UtcNow);PersistAutomation();}continue;}
     if(transferTargets.Contains(key))continue;if(!FtpDirections.Enter(Profile.Host,job.Upload))continue;if(!TransferSlots.TryAcquire()){FtpDirections.Leave(Profile.Host,job.Upload);break;}
     transferTargets.Add(key);job.TargetKey=key;pending.Remove(job);active.Add(job);RunJob(job);
    }
   }finally{scheduling=false;SortQueue();}
  }
  void RunJob(TransferJob job){
   SetState(job,QueueState.Running,"Em andamento");job.Control=new TransferControl();TransferControl token=job.Control;BackgroundWorker transfer=new BackgroundWorker{WorkerReportsProgress=true};job.Worker=transfer;Stopwatch clock=new Stopwatch();long lastUpdate=-1000;
   transfer.ProgressChanged+=delegate(object sender,ProgressChangedEventArgs e){if(job.State!=QueueState.Running)return;TransferSnapshot snapshot=(TransferSnapshot)e.UserState;job.Percent=snapshot.Percent;progress.Style=snapshot.Total.HasValue?ProgressBarStyle.Blocks:ProgressBarStyle.Marquee;if(snapshot.Percent>=0)progress.Value=snapshot.Percent;job.Row.SubItems[4].Text=Ui.Size((long)snapshot.Speed)+"/s";job.Row.SubItems[5].Text=snapshot.Remaining.HasValue&&snapshot.Remaining.Value<TimeSpan.MaxValue.TotalSeconds?(snapshot.Estimated?"≈ ":"")+TimeSpan.FromSeconds(snapshot.Remaining.Value).ToString(snapshot.Remaining.Value>=86400?@"d\.hh\:mm\:ss":@"hh\:mm\:ss"):"—";job.Row.SubItems[6].Text=Ui.Size(job.Bytes)+" / "+(snapshot.Estimated?"≈ ":"")+Ui.Size(snapshot.Total);status.Text=active.Count+" em andamento • "+Path.GetFileName(job.Local)+" • "+job.Row.SubItems[4].Text;jobs.Invalidate();};
   token.Progress=delegate(long done,long total){if(!job.Upload)job.OwnsPartial=true;job.Bytes=done;job.Seconds=clock.Elapsed.TotalSeconds;if(clock.ElapsedMilliseconds-lastUpdate<200&&done!=total)return;lastUpdate=clock.ElapsedMilliseconds;transfer.ReportProgress(0,TransferSnapshot.Create(done,total,job.Expected,job.Offset,clock.Elapsed.TotalSeconds));};
   transfer.DoWork+=delegate{clock.Start();TransferFile(job,token);};
   transfer.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
    active.Remove(job);transferTargets.Remove(job.TargetKey);FtpDirections.Leave(Profile.Host,job.Upload);TransferSlots.Release();transfer.Dispose();job.Worker=null;job.Control=null;Exception error=e.Error;
    // A successful rename/FTP completion wins over a late pause/cancel click.
    if(error==null){job.Percent=100;progress.Style=ProgressBarStyle.Blocks;progress.Value=100;job.Row.SubItems[5].Text="00:00:00";job.Row.SubItems[6].Text=Ui.Size(job.Bytes)+" transferidos";job.Row.SubItems[4].Text=Ui.Size((long)new TransferMeter(job.Offset).BytesPerSecond(job.Bytes,job.Seconds))+"/s";SetState(job,QueueState.Completed,"Concluído");if(job.Automatic!=null){AutomationPlanner.Finish(job.Automatic,null,DateTime.UtcNow);PersistAutomation();}}
    else if(job.State==QueueState.Pausing&&error is OperationCanceledException){job.Restart=true;SetState(job,QueueState.Paused,"Pausado — reinicia ao continuar");pending.Add(job);job.Row.SubItems[4].Text="—";job.Row.SubItems[5].Text="—";if(job.Automatic!=null){job.Automatic.State="Pausado";PersistAutomation();}}
    else{bool cancelled=error is OperationCanceledException;SetState(job,cancelled?QueueState.Cancelled:QueueState.Failed,cancelled?"Cancelado":"Falhou: "+FtpDiagnostics.Describe(error));job.Row.SubItems[4].Text="—";job.Row.SubItems[5].Text="—";if(cancelled)MarkStopped(job,"Cancelado");else if(job.Automatic!=null){AutomationPlanner.Finish(job.Automatic,error,DateTime.UtcNow);PersistAutomation();}PauseOnLoginFailure(error);}
    Write((job.Upload?"Upload":"Download")+" "+Path.GetFileName(job.Local)+": "+job.Row.SubItems[2].Text);status.Text=active.Count+" em andamento • "+job.Row.SubItems[2].Text;if(active.Count==0)progress.Style=ProgressBarStyle.Blocks;SortQueue();NextJob();
   };
   try{transfer.RunWorkerAsync();}catch{active.Remove(job);transferTargets.Remove(job.TargetKey);FtpDirections.Leave(Profile.Host,job.Upload);TransferSlots.Release();transfer.Dispose();job.Worker=null;job.Control=null;pending.Add(job);SetState(job,QueueState.Pending,"Aguardando");throw;}
  }
  void TransferFile(TransferJob job,TransferControl token){
   token.Check();FtpClient ftp=new FtpClient(Profile);
   if(job.Restart){job.Offset=0;job.Bytes=0;job.Percent=0;}
   if(job.Upload){if(Profile.ReadOnly)throw new IOException("Perfil somente leitura");FileInfo file=new FileInfo(job.Local);if(file.Length!=job.Expected||file.LastWriteTimeUtc!=job.LocalTime)throw new IOException("Arquivo local mudou após a confirmação");ftp.Upload(job.Local,job.Remote,token);return;}
   string partial=job.Partial??job.Local+".airspeed-part";
   if(job.Automatic!=null&&!Directory.Exists(Path.GetDirectoryName(job.Local)))throw new IOException("Pasta de destino indisponível");
   if(File.Exists(job.Local)&&!job.OverwriteAllowed)throw new IOException("Destino surgiu após enfileirar; substituição não autorizada");
   if(job.Automatic!=null||(job.Restart&&job.OwnsPartial)){if(File.Exists(partial))File.Delete(partial);}
   // Never delete a partial that was not created/explicitly resumed by this job.
   ftp.Download(job.Remote,partial,job.Offset,token);token.Check();
   if(File.Exists(job.Local)){if(!job.OverwriteAllowed)throw new IOException("Destino surgiu durante o download; parcial preservado");File.Replace(partial,job.Local,null);}else File.Move(partial,job.Local);
  }
 }
}
