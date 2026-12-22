using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace AirSpeed {
 public enum InterplayStage {Waiting,Converting,Sending,Registering,Tracking,Done,Failed,Cancelled}
 // One clip on its way to Interplay. Written by the sender thread, polled by the interface.
 public class InterplayItem {
  public string Path,VideoId="",InternalId="";public SourceMedia Media;
  public volatile InterplayStage Stage=InterplayStage.Waiting;public volatile string Text="";
  public volatile int Percent;public volatile bool ProxyDone,TransferDone;
  internal DateTime Registered,Changed;internal bool ProxyAsked,TransferAsked,TransferFirst;internal string Last="";
  public bool Finished {get{return Stage==InterplayStage.Done||Stage==InterplayStage.Failed||Stage==InterplayStage.Cancelled;}}
 }
 // MultiRez check-in as the AirSpeed 5000/5500 guide documents it: the XDCAM HD422 file goes by FTP to a folder
 // set to auto-ingest, the AirSpeed makes the H.264 proxy, then moves both to shared storage and checks them in.
 public class InterplaySender:IAssetCheckIn {
  readonly Profile server;readonly string ffmpeg;readonly TransferControl token;readonly InterplayOptions options;
  public Action<string> Log;public int StallMinutes=60;
  public InterplaySender(Profile profile,string encoder,InterplayOptions choices,TransferControl control){server=profile;ffmpeg=encoder;options=choices;token=control;}
  void Write(string text){if(Log!=null)Log(text);}
  static void Set(InterplayItem i,InterplayStage stage,string text){i.Stage=stage;i.Text=text;}

  public void Run(IList<InterplayItem> items){
   try{
    if(server.ReadOnly)throw new InvalidOperationException("O perfil "+server.Name+" está em Somente leitura.");
    if(!(server.InterplayFolder??"").StartsWith("/",StringComparison.Ordinal))throw new InvalidOperationException("Informe a pasta FTP de auto-ingest do Interplay, como /active/interplay.");
    OutputProfile output=PublishFiles.LoadProfile(server);
    HashSet<string> ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(InterplayItem i in items){output.FileName(i.VideoId,false);if(!ids.Add(i.VideoId))throw new ArgumentException("Video ID repetido: "+i.VideoId);if(!File.Exists(i.Path))throw new FileNotFoundException("Clipe indisponível: "+i.Path);}
    HashSet<string> known=new HashSet<string>(StringComparer.Ordinal);
    using(ClipApi api=new ClipApi(server)){
     api.Connect();
     string mode="";try{mode=api.SystemMode();}catch(ApiException e){Write("GetConfigInfo: "+e.Message);}
     if(mode.Equals("Standalone",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Este AirSpeed está em modo Standalone, sem Interplay.");
     if(mode!="")Write("Modo do AirSpeed: "+mode);
     foreach(string id in ClipXml.CollectIds(List(api))){
      token.Check();known.Add(id);ClipData clip=api.Get(id);
      foreach(string used in new string[]{clip.Get("ID"),clip.Get("Name")})if(ids.Contains(used))throw new InvalidOperationException("O AirSpeed já tem um clipe "+used+". Troque o Video ID para não substituir material.");
     }
    }
    // Converting one clip while the AirSpeed works on the previous ones.
    foreach(InterplayItem item in items){
     token.Check();
     try{Send(item,output,known);}
     catch(OperationCanceledException){throw;}
     catch(Exception e){Set(item,InterplayStage.Failed,FtpDiagnostics.Describe(e));Write(item.VideoId+": "+item.Text);}
     Track(items);
    }
    while(true){
     bool busy=false;foreach(InterplayItem i in items)if(!i.Finished)busy=true;
     if(!busy)return;
     for(int n=0;n<20;n++){token.Check();Thread.Sleep(100);}
     Track(items);
    }
   }catch(OperationCanceledException){
    foreach(InterplayItem i in items)if(!i.Finished)Set(i,InterplayStage.Cancelled,i.Registered>DateTime.MinValue?"Acompanhamento parado. O AirSpeed continua sozinho o que já recebeu.":"Cancelado");
    throw;
   }catch(Exception e){foreach(InterplayItem i in items)if(!i.Finished)Set(i,InterplayStage.Failed,FtpDiagnostics.Describe(e));throw;}
  }
  Func<bool,int,ClipPage> List(ClipApi api){return delegate(bool reset,int count){token.Check();return api.List(reset,count);};}

  void Send(InterplayItem item,OutputProfile output,HashSet<string> known){
   FfmpegRenderer renderer=new FfmpegRenderer(ffmpeg);Set(item,InterplayStage.Converting,"Lendo o clipe…");
   if(item.Media==null)item.Media=renderer.Source(item.Path,token);
   RenderJob job=new RenderJob{Profile=output,VideoId=item.VideoId,Left=1,Right=2};
   job.Inputs.Add(item.Media.Copy());
   // The renderer reports through the token it is given, so each step gets its own, tied to the operator's cancel.
   string file=null;
   try{
    item.Text="Convertendo para XDCAM HD422…";
    Linked(delegate(TransferControl t){
     t.Progress=delegate(long done,long total){if(total>0)item.Percent=(int)(done*100/total);};
     while(file==null)try{file=renderer.Render(job,t);}catch(RenderBusyException){item.Text="Esperando a montagem em andamento terminar…";Thread.Sleep(1000);t.Check();}
    });
    string remote=server.InterplayFolder.TrimEnd('/')+"/"+System.IO.Path.GetFileName(file);
    item.Percent=0;Set(item,InterplayStage.Sending,"Aguardando vaga no FTP…");
    while(true){
     token.Check();
     if(FtpDirections.Enter(server.Host,true)){if(TransferSlots.TryAcquire())break;FtpDirections.Leave(server.Host,true);}
     Thread.Sleep(200);
    }
    try{
     item.Text="Enviando para "+remote;
     Linked(delegate(TransferControl t){t.Progress=delegate(long done,long total){if(total>0)item.Percent=(int)(done*100/total);};new FtpClient(server).Upload(file,remote,t);});
    }finally{TransferSlots.Release();FtpDirections.Leave(server.Host,true);}
   }finally{if(file!=null)try{File.Delete(file);Directory.Delete(System.IO.Path.GetDirectoryName(file));}catch(IOException e){Write("Temporário não removido: "+e.Message);}}
   item.Percent=0;Set(item,InterplayStage.Registering,"Enviado. Localizando o clipe no AirSpeed…");
   Register(item,output,known);
  }
  // Runs one step with its own control, so progress callbacks do not mix and cancelling still aborts a live socket.
  void Linked(Action<TransferControl> step){
   TransferControl t=new TransferControl();
   using(Timer watch=new Timer(delegate{if(token.Cancelled)t.Cancelled=true;},null,100,100)){token.Check();step(t);token.Check();}
  }
  void Register(InterplayItem item,OutputProfile output,HashSet<string> known){
   DateTime end=DateTime.UtcNow.AddSeconds(output.TimeoutSeconds);string detail="";
   while(DateTime.UtcNow<end){
    try{
     using(ClipApi api=new ClipApi(server)){
      api.Deadline=end;api.Connect();
      foreach(string id in ClipXml.CollectIds(List(api))){
       if(known.Contains(id))continue;
       ClipData clip=api.Get(id);bool match=false;
       // A blind-import folder puts the file name in Name and a new internal ID in Video ID.
       foreach(string value in new string[]{clip.Get("ID"),clip.Get("Name")})if(String.Equals(value,item.VideoId,StringComparison.OrdinalIgnoreCase))match=true;
       if(!match)continue;
       known.Add(id);item.InternalId=id;item.Registered=item.Changed=DateTime.UtcNow;
       Set(item,InterplayStage.Tracking,"Clipe "+id+" registrado no AirSpeed");Write(item.VideoId+": registrado como "+id);return;
      }
     }
    }catch(ApiException e){detail=e.Message;}catch(IOException e){detail=e.Message;}catch(FormatException e){detail=e.Message;}
    for(int n=0;n<output.RetrySeconds*10&&DateTime.UtcNow<end;n++){token.Check();Thread.Sleep(100);}
   }
   throw new TimeoutException("Enviado por FTP, mas o clipe não apareceu na API. Confira no AirSpeed antes de repetir. "+detail);
  }
  void Track(IList<InterplayItem> items){
   List<InterplayItem> open=new List<InterplayItem>();foreach(InterplayItem i in items)if(i.Stage==InterplayStage.Tracking)open.Add(i);
   if(open.Count==0)return;
   try{
    using(ClipApi api=new ClipApi(server)){
     api.Connect();
     foreach(InterplayItem i in open){token.Check();try{Advance(api,i);}catch(ApiException e){Set(i,InterplayStage.Failed,"O AirSpeed recusou: "+e.Message);Write(i.VideoId+": "+i.Text);}}
    }
   }catch(OperationCanceledException){throw;}
   // The AirSpeed may be busy or restarting: keep asking until the stall limit.
   catch(IOException e){foreach(InterplayItem i in open)if(i.Stage==InterplayStage.Tracking){i.Text="Sem resposta da API, tentando de novo • "+e.Message;Stall(i);}}
  }
  void Stall(InterplayItem i){if((DateTime.UtcNow-i.Changed).TotalMinutes>=StallMinutes){Set(i,InterplayStage.Failed,"Sem avanço há "+StallMinutes+" min. Confira no AirSpeed e no Interplay. "+i.Text);Write(i.VideoId+": "+i.Text);}}
  void Advance(ClipApi api,InterplayItem i){
   InterplayStatus status=api.Status(i.InternalId);
   InterplayStep step=InterplayPlanner.Next(status,options,(DateTime.UtcNow-i.Registered).TotalSeconds,i.ProxyAsked,i.TransferAsked);
   i.ProxyDone=step.ProxyDone;i.TransferDone=step.TransferDone;i.Percent=Math.Max(0,step.Percent);i.Text=step.Text;
   // High-res left before the proxy existed: the guide does not say the proxy follows by itself.
   if(options.Proxy&&step.TransferDone&&!step.ProxyDone)i.TransferFirst=true;
   string seen=status.Proxy+"|"+status.ProxyPercent+"|"+status.Transfer+"|"+status.State+"|"+status.Percent;
   if(seen!=i.Last){i.Last=seen;i.Changed=DateTime.UtcNow;}
   if(step.Action==InterplayAction.CreateProxy){i.ProxyAsked=true;api.CreateProxy(i.InternalId);Write(i.VideoId+": CreateProxy pedido");}
   else if(step.Action==InterplayAction.Transfer){i.TransferAsked=true;api.TransferToInterplay(i.InternalId);Write(i.VideoId+": Transfer pedido");}
   else if(step.Action==InterplayAction.Fail){Set(i,InterplayStage.Failed,step.Text);Write(i.VideoId+": "+step.Text);}
   else if(step.Action==InterplayAction.Done){
    i.Percent=100;Set(i,InterplayStage.Done,i.TransferFirst?"Alta enviada antes de o proxy ficar pronto. Confira no Interplay Access se as duas resoluções aparecem.":step.Text);Write(i.VideoId+": "+i.Text);
   }else Stall(i);
  }
 }
}
