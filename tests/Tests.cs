using System;
using System.Collections.Generic;
using System.IO;
using AirSpeed;
class Tests {
 static int count;
 static int CheckPublication(){
  Profile p=new Profile{Host="127.0.0.1",ApiPort=59455,Timeout=2000};
  TransferControl token=new TransferControl();
  RenderJob job=new RenderJob{Profile=PublishFiles.LoadProfile(p),VideoId="REALID"};
  var ids=PublicationCheck.Snapshot(p,token,DateTime.UtcNow.AddSeconds(5));
  Check(ids.Count==3,"snapshot");
  var before=new HashSet<string>(ids);before.Remove("0_2");
  Check(PublicationCheck.Wait(p,job,before,token).Contains("Video ID localizado"),"Video ID novo");
  before=new HashSet<string>(ids);before.Remove("0_3");job.VideoId="BLIND";
  Check(PublicationCheck.Wait(p,job,before,token).Contains("Name=BLIND • ID=0_3 • ID interno=0_3"),"Blind Import");
  job.Profile.TimeoutSeconds=10;
  bool none=false;
  try{PublicationCheck.Wait(p,job,ids,token);}catch(TimeoutException e){none=e.Message.Contains("Nenhum clipe novo");}
  Check(none,"sem ID novo");
  p.ApiPort=59452;
  bool unavailable=false;
  try{PublicationCheck.Wait(p,job,ids,token);}catch(IOException e){unavailable=e.Message.Contains("FTP concluído")&&e.Message.Contains("API");}
  Check(unavailable,"API indisponível não invalida FTP");
  Console.WriteLine(count+" verificações de publicação passaram");return 0;
 }
 static int Parity(string[] args){
  FfmpegRenderer renderer=new FfmpegRenderer(args[1]);
  TransferControl token=new TransferControl();
  RenderJob job=new RenderJob{Profile=PublishFiles.LoadProfile(new Profile()),VideoId="PARITY",Left=1,Right=2};
  foreach(string file in new[]{args[2],args[3],args[4]})job.Inputs.Add(renderer.Source(file,token));
  string output=renderer.Render(job,token);
  try{
   File.Copy(output,args[5]);
   Check(Math.Abs(renderer.Source(output,token).Seconds*30000/1001-104)<=1,"32+34+38 quadros");
  }finally{WorkFolders.Remove(Path.GetDirectoryName(output),Path.GetFileName(output));}
  return 0;
 }
 static int RecoveryTest(string[] args){
  FfmpegRenderer renderer=new FfmpegRenderer(args[1]);
  TransferControl token=new TransferControl();
  RenderJob job=new RenderJob{Profile=PublishFiles.LoadProfile(new Profile()),VideoId="RECOVERY",Left=1,Right=2};
  job.Inputs.Add(renderer.Source(args[2],token));
  job.Template=new Backdrop{Name="Sintético",ImagePath=args[3],W=1280,H=720};
  List<string> stages=new List<string>();token.Stage=stages.Add;
  string file=renderer.Render(job,token);
  try{
   Check(stages.Count==3&&stages[1].Contains("2/2")&&stages[2].Contains("Validando"),"recuperação limitada");
   Check(Math.Abs(renderer.Source(file,token).Seconds-job.Inputs[0].Seconds)<0.1,"duração recuperada");
  }finally{WorkFolders.Remove(Path.GetDirectoryName(file),Path.GetFileName(file));}
  Console.WriteLine("Recuperação após falha sintética de alocação aprovada");return 0;
 }
 static void PublishChecks(){
  bool shortage=false;
  try{WorkFolders.CheckSpace(10,false,71874999);}catch(IOException){shortage=true;}
  Check(shortage,"espaço insuficiente");
  WorkFolders.CheckSpace(10,false,71875000);
  string root=Path.Combine(Path.GetTempPath(),"check-"+Guid.NewGuid().ToString("N"));
  string folder=WorkFolders.Create(root,1,false,"test.mxf");
  string marker=Path.Combine(folder,".airspeed-render");
  DateTime old=DateTime.UtcNow.AddDays(-2);
  File.SetLastWriteTimeUtc(marker,old);Directory.SetLastWriteTimeUtc(folder,old);
  WorkFolders.Cleanup(root);Check(Directory.Exists(folder),"preserva trabalho ativo");
  File.WriteAllLines(marker,new[]{Environment.MachineName,"2147483647","test.mxf"});
  File.SetLastWriteTimeUtc(marker,old);Directory.SetLastWriteTimeUtc(folder,old);
  WorkFolders.Cleanup(root);Check(!Directory.Exists(folder),"remove órfão identificado");Directory.Delete(root);

  Profile folders=new Profile{FtpPath="/active/Clips"};
  Check(folders.PublicationPath==folders.FtpPath,"pasta padrão");
  folders.ImportPath="/In/Blind";
  Check(folders.PublicationPath=="/In/Blind"&&folders.FtpPath=="/active/Clips","pasta exclusiva com caixa preservada");
  string tools=Path.Combine(Path.GetTempPath(),"pair-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(tools);
  string encoder=Path.Combine(tools,"ffmpeg.exe"),decoderProbe=Path.Combine(tools,"ffprobe.exe");
  File.WriteAllText(encoder,"");
  Check(MediaTools.CheckPair(new Profile{ThumbnailDecoder=encoder}).Contains("ffprobe.exe"),"avisa falta de ffprobe");
  File.WriteAllText(decoderProbe,"");
  Check(MediaTools.HasPair(encoder),"reconhece par");
  File.Delete(encoder);File.Delete(decoderProbe);Directory.Delete(tools);
  string cfg=Path.GetTempFileName();
  try{
   File.WriteAllText(cfg,@"{""UltimaPastaInterplay"":""/catalogo"",""UltimaPasta"":""C:\\Edição""}",System.Text.Encoding.UTF8);
   Check(ExplorerExports.ReadFolder(cfg)==@"C:\Edição","pasta física do Explorer com BOM");
   File.WriteAllText(cfg,@"{""UltimaPasta"":""\\\\host\\pasta""}");
   Check(ExplorerExports.ReadFolder(cfg)==@"\\host\pasta","UNC do Explorer");
   File.WriteAllText(cfg,@"{""UltimaPasta"":""https://example.org""}");
   bool invalid=false;try{ExplorerExports.ReadFolder(cfg);}catch(InvalidDataException){invalid=true;}
   Check(invalid,"recusa URL na pasta de exportação");
  }finally{File.Delete(cfg);}
  OutputProfile p=PublishFiles.LoadProfile(new Profile());
  var probe=new System.Xml.XmlDocument();
  probe.LoadXml("<ffprobe><streams><stream codec_type='video' codec_name='mpeg2video' profile='4:2:2' width='1920' height='1080' pix_fmt='yuv422p' field_order='tt' avg_frame_rate='30000/1001'/><stream codec_type='audio' codec_name='pcm_s24le' sample_rate='48000' channels='2'/></streams><format format_name='mxf' duration='1.001'><tag key='operational_pattern_ul' value='060e2b34.04010101.0d010201.01010900'/><tag key='timecode' value='00:00:00;00'/></format></ffprobe>");
  FfmpegRenderer.ValidateProbe(probe,p,31);
  p.Timecode="00:01:00;01";
  bool badTc=false;try{p.Validate();}catch(InvalidDataException){badTc=true;}
  Check(badTc,"número de quadro omitido no drop-frame");
  p.Timecode="00:00:00;00";
  bool badDuration=false;
  try{FfmpegRenderer.ValidateProbe(probe,p,32);}catch(InvalidDataException){badDuration=true;}
  Check(badDuration,"sem bitrate ainda valida duração");
  ((System.Xml.XmlElement)probe.SelectSingleNode("//stream")).SetAttribute("bit_rate","1");
  bool badRate=false;
  try{FfmpegRenderer.ValidateProbe(probe,p,30);}catch(InvalidDataException){badRate=true;}
  Check(badRate,"taxa presente incorreta");
  Check(p.FileName("ID01",true)=="TEST_ID01.mxf","prefixo de teste");
  bool rejected=false;try{p.FileName("../x",false);}catch(ArgumentException){rejected=true;}
  Check(rejected,"bloqueia caminho no ID");
  bool longName=false,invalidId=false;
  try{p.FileName(new string('A',32),true);}catch(ArgumentException ex){longName=ex.Message.Contains("Nome final maior");}
  try{p.FileName("Á",false);}catch(ArgumentException ex){invalidId=ex.Message.Contains("Video ID inválido");}
  Check(longName&&invalidId,"distingue prefixo longo de ID inválido");
  RenderJob job=new RenderJob{Profile=p,VideoId="ID01"};
  job.Inputs.Add(new SourceMedia{Path="cena 1.mp4",Channels=1,Tracks={1},Seconds=2});
  string args=new JoinPlanner().Arguments(job,"saida.mxf");
  Check(args.Contains("-noautorotate")&&args.Contains("pad=1920:1080")&&args.Contains("pan=stereo|c0=c0|c1=c0")&&args.Contains("interleave_top"),"plano mono, pad e TFF");
  Check(FfmpegRenderer.IsAllocationFailure("Failed to inject frame into filter network: Cannot allocate memory"),"identifica ENOMEM");
  Check(!FfmpegRenderer.IsAllocationFailure("Failed to inject frame into filter network: Invalid argument"),"não repetir falha de formato");
  job.Inputs[0].FieldOrder="progressive";job.Inputs[0].Width=3840;
  string light=new JoinPlanner().Arguments(job,"saida.mxf",true);
  Check(!light.Contains("yadif")&&light.Contains("-filter_complex_threads 1")&&light.Contains("-threads:v 1"),"modo econômico progressivo");
  job.Inputs[0].FieldOrder="tt";
  Check(new JoinPlanner().Arguments(job,"saida.mxf").Contains("yadif"),"preserva tratamento entrelaçado");
  Check(FtpDirections.Enter("PLAYOUT",false),"reserva download");
  Check(!FtpDirections.Enter("playout",true),"impede FTP In durante Out");
  FtpDirections.Leave("PLAYOUT",false);
  Check(FtpDirections.Enter("playout",true),"libera upload depois do download");
  FtpDirections.Leave("playout",true);
  job.Inputs.Add(job.Inputs[0]);job.Inputs.Add(job.Inputs[0]);
  Check(new JoinPlanner().MergeArguments("clips.txt","out.mxf",p).Contains("-c copy"),"junção sem recodificação");
  job.Inputs.Add(job.Inputs[0]);rejected=false;
  try{new JoinPlanner().Arguments(job,"out.mxf");}catch(ArgumentException){rejected=true;}
  Check(rejected,"recusa quatro entradas");
  p.Bitrate=10;rejected=false;try{p.Validate();}catch(InvalidDataException){rejected=true;}
  Check(rejected,"rejeita perfil incompatível");
 }
 static int RenderTest(string[] args){
  FfmpegRenderer renderer=new FfmpegRenderer(args[1]);
  TransferControl control=new TransferControl();
  RenderJob job=new RenderJob{Profile=PublishFiles.LoadProfile(new Profile()),VideoId="SYNTH01",Left=2,Right=1};
  job.Inputs.Add(renderer.Source(args[2],control));job.Inputs.Add(renderer.Source(args[3],control));
  bool rejected=false;
  try{renderer.Validate(args[2],job.Profile,control);}catch(InvalidDataException){rejected=true;}
  Check(rejected,"recusa MP4 no validador MXF");
  TransferControl cancel=new TransferControl();
  cancel.Progress=delegate(long done,long total){cancel.Cancelled=true;};
  bool stopped=false;
  try{renderer.Render(job,cancel);}catch(OperationCanceledException){stopped=true;}
  Check(stopped,"cancelamento pelo progresso");
  List<string> stages=new List<string>();
  long peak=0;
  control.Memory=delegate(long bytes){peak=Math.Max(peak,bytes);};
  control.Stage=stages.Add;
  for(int i=0;i<2;i++){
   stages.Clear();
   if(i==1)job.Profile.Timecode="01:00:00:00";
   if(i==1)job.Inputs.Add(job.Inputs[0]);
   if(i==1)job.Template=new Backdrop{Name="Sintético",ImagePath=args[4],X=40,Y=40,W=1280,H=720};
   if(job.Template!=null){
    string tempImage=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
    File.Copy(args[4],tempImage);
    job.Template.ImagePath=tempImage;
    job.Template.ImagePath=PublishFiles.Import(job.Template,job.Profile);
    File.Move(tempImage,tempImage+".moved");
    Check(File.Exists(job.Template.ImagePath),"fundo independente da origem");
    File.Delete(tempImage+".moved");
   }
   string file=renderer.Render(job,control);
   try{
    double duration=renderer.Source(file,control).Seconds;
    double expected=0;foreach(SourceMedia input in job.Inputs)expected+=input.Seconds;
    Check(Math.Abs(duration-expected)<0.1,"duração da montagem");
    int countInputs=job.Inputs.Count;
    Check(stages.Count==countInputs+2&&stages[countInputs].Contains("merge")&&stages[countInputs+1].Contains("Validando"),"ordem das etapas");
    for(int index=0;index<countInputs;index++)Check(stages[index].Contains((index+1)+"/"+countInputs)&&stages[index].Contains(Path.GetFileName(job.Inputs[index].Path)),"clipe ativo");
    Check(Directory.GetFiles(Path.GetDirectoryName(file)).Length==2,"limpeza");
    Console.WriteLine("Clipes: "+countInputs+" • pico amostrado: "+peak/1048576+" MiB");
   }finally{WorkFolders.Remove(Path.GetDirectoryName(file),Path.GetFileName(file));if(job.Template!=null)File.Delete(job.Template.ImagePath);}
  }
  Console.WriteLine("MXF sintético com e sem template aprovado");return 0;
 }
 static void Check(bool value,string message){count++;if(!value)throw new Exception(message);}
 static FileEntry E(string name,long? size){return new FileEntry{Name=name,Size=size,Modified=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc)};}
 static int Integration(string folder){
  Profile p=new Profile();p.Host="127.0.0.1";p.Port=21210;p.User="anonymous";FtpClient ftp=new FtpClient(p);
  string input=Path.Combine(folder,"source.bin"),download=Path.Combine(folder,"download.bin"),resume=Path.Combine(folder,"resume.bin");
  byte[] data=new byte[700000];new Random(42).NextBytes(data);File.WriteAllBytes(input,data);
  ftp.Upload(input,"/clip.bin",new TransferControl());Check(ftp.Size("/clip.bin")==data.Length,"FTP upload size");
  List<FileEntry> files=ftp.List("/");Check(files.Exists(delegate(FileEntry e){return e.Name=="clip.bin"&&e.Size==data.Length;}),"FTP LIST SIZE MDTM");Check(files.Find(delegate(FileEntry e){return e.Name=="clip.bin";}).Modified.HasValue,"FTP MDTM");
  ftp.Download("/clip.bin",download,0,new TransferControl());Check(Convert.ToBase64String(File.ReadAllBytes(download))==Convert.ToBase64String(data),"FTP download bytes");
  byte[] partial=new byte[100000];Array.Copy(data,partial,partial.Length);File.WriteAllBytes(resume,partial);ftp.Download("/clip.bin",resume,partial.Length,new TransferControl());Check(Convert.ToBase64String(File.ReadAllBytes(resume))==Convert.ToBase64String(data),"FTP REST resume bytes");
  TransferControl c=new TransferControl();c.Cancelled=true;bool cancelled=false;try{ftp.Download("/clip.bin",Path.Combine(folder,"cancel.bin"),0,c);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"FTP cancellation");
  string cancelledRemote="/precancel-"+Guid.NewGuid()+".bin";TransferControl before=new TransferControl();before.Cancelled=true;cancelled=false;
  try{ftp.Upload(input,cancelledRemote,before);}catch(OperationCanceledException){cancelled=true;}
  Check(cancelled&&!ftp.List("/").Exists(delegate(FileEntry entry){return entry.Path==cancelledRemote;}),"Upload previamente cancelado não cria arquivo remoto");
  TransferControl during=new TransferControl();during.Progress=delegate(long done,long total){if(done>=262144)during.Cancelled=true;};cancelled=false;string interrupted=Path.Combine(folder,"interrupted.bin");
  try{ftp.Download("/clip.bin",interrupted,0,during);}catch(OperationCanceledException){cancelled=true;}Check(cancelled&&new FileInfo(interrupted).Length<data.Length,"Cancelamento durante download preserva parcial");
  ftp.Download("/clip.bin",interrupted,new FileInfo(interrupted).Length,new TransferControl());Check(Convert.ToBase64String(File.ReadAllBytes(interrupted))==Convert.ToBase64String(data),"Retomada após cancelamento sem corrupção");
  Profile deniedProfile=new Profile();deniedProfile.Host="127.0.0.1";deniedProfile.Port=21212;deniedProfile.User="anonymous";FtpClient denied=new FtpClient(deniedProfile);
  bool failed=false;try{denied.Upload(input,"/write.bin",new TransferControl());}catch(System.Net.WebException){failed=true;}Check(failed,"Upload negado não retorna sucesso");
  failed=false;try{denied.Download("/clip.bin",Path.Combine(folder,"denied.bin"),0,new TransferControl());}catch(System.Net.WebException){failed=true;}Check(failed&&!File.Exists(Path.Combine(folder,"denied.bin")),"Download negado não cria destino");
  failed=false;string rejectedResume=Path.Combine(folder,"resume-denied.bin");File.WriteAllBytes(rejectedResume,partial);try{denied.Download("/clip.bin",rejectedResume,partial.Length,new TransferControl());}catch(System.Net.WebException){failed=true;}Check(failed&&new FileInfo(rejectedResume).Length==partial.Length,"REST negado preserva parcial");
  failed=false;try{ftp.Download("/clip.bin",rejectedResume,partial.Length+1,new TransferControl());}catch(IOException){failed=true;}Check(failed&&new FileInfo(rejectedResume).Length==partial.Length,"Parcial alterado não recebe bytes");
  string unusual="/espaço ç #%.bin";ftp.Upload(input,unusual,new TransferControl());string unusualLocal=Path.Combine(folder,"special.bin");ftp.Download(unusual,unusualLocal,0,new TransferControl());Check(Convert.ToBase64String(File.ReadAllBytes(unusualLocal))==Convert.ToBase64String(data),"Caminhos FTP com espaços e caracteres especiais");
  Profile finalProfile=new Profile();finalProfile.Host="127.0.0.1";finalProfile.Port=21213;finalProfile.User="anonymous";FtpClient finalFailure=new FtpClient(finalProfile);
  failed=false;try{finalFailure.Download("/clip.bin",Path.Combine(folder,"failed-completion.bin"),0,new TransferControl());}catch(System.Net.WebException){failed=true;}Check(failed,"Resposta final 426 impede sucesso mesmo após receber bytes");
  failed=false;try{finalFailure.Upload(input,"/failed-upload.bin",new TransferControl());}catch(System.Net.WebException){failed=true;}Check(failed,"Upload com resposta final 426 não conclui");
  string empty=Path.Combine(folder,"empty.bin"),emptyResult=Path.Combine(folder,"empty-result.bin");File.WriteAllBytes(empty,new byte[0]);long finalBytes=-1;TransferControl emptyControl=new TransferControl();emptyControl.Progress=delegate(long done,long total){finalBytes=done;};ftp.Upload(empty,"/empty.bin",emptyControl);ftp.Download("/empty.bin",emptyResult,0,emptyControl);Check(finalBytes==0&&new FileInfo(emptyResult).Length==0,"Arquivo vazio transfere e informa zero bytes");
  Console.WriteLine(count+" verificações FTP passaram");return 0;
 }
 static int ApiIntegration(){Profile p=new Profile();p.Host="127.0.0.1";p.ApiPort=59451;p.User="anonymous";p.Port=21210;using(ClipApi api=new ClipApi(p)){Check(api.Connect()==59451,"API connect Initialize");int visited=0;foreach(string id in ClipXml.CollectIds(api.List)){ClipData clip=api.Get(id);Check(clip.Id==id&&clip.Get("Codec")=="IMX-50"&&clip.Get("Paths.Video")=="UNC-fixture-video","API fragmented response e Paths");if(id=="0_88"||id=="0_89"){List<ClipRow> joined=new List<ClipRow>();foreach(FileEntry entry in new FtpClient(p).List("/"))joined.Add(new ClipRow{File=entry});ClipJoin.Reconcile(joined,new ClipData[]{clip},new AirSpeedAssociation());Check(joined.Exists(delegate(ClipRow row){return row.Clip==clip&&row.Association==(id=="0_88"?"Video ID":"Nome exato")&&row.File.Size.HasValue;}),"FTP real associado à API por Video ID/nome");}visited++;}Check(visited==51,"API IDs listados");}p.Passive=false;List<FileEntry> active=new FtpClient(p).List("/");Check(active.Exists(delegate(FileEntry e){return e.Name=="0_88.mxf";}),"MLSD ativo");p.Passive=true;p.Port=21211;Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_88.mxf";}),"Fallback MLSD para LIST");p.Port=21214;Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_88.mxf";}),"FTP aceita 120 seguido de 220, delimitador EPSV alternativo e conclusão 250");p.Port=21215;Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_88.mxf"&&e.Size==1048576;}),"LIST preserva SIZE conhecido e não repete MDTM não suportado");p.Port=21217;bool rejected=false;try{new FtpClient(p).List("/");}catch(FtpReplyException error){rejected=error.Code==530&&FtpDiagnostics.Describe(error).Contains("autenticação");}Check(rejected,"Login 530 distinto de protocol violation");p.Port=21215;Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_88.mxf"&&e.Size==1048576&&!e.Modified.HasValue;}),"Duas atualizações preservam LIST sem enviar SIZE/MDTM incompatíveis");
  List<string> wireLog=new List<string>();Action<string> capture=wireLog.Add;Log.Written+=capture;try{p.Port=21218;Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_88.mxf";}),"EOF de MLSD recuperado por LIST");Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_89.mxf";}),"Próxima atualização não repete MLSD incompatível");Check(wireLog.Exists(delegate(string line){return line.Contains("[MLSD]")&&line.Contains("conexão encerrada");}),"Log identifica etapa de resposta incompleta");p.Port=21219;Check(new FtpClient(p).List("/").Count>0,"EOF de boas-vindas recuperado por conexão LIST nova");Check(wireLog.Exists(delegate(string line){return line.Contains("[boas-vindas]");}),"Boas-vindas distinta de etapa de login");}finally{Log.Written-=capture;}
  Console.WriteLine(count+" verificações API/MLSD passaram");return 0;}
 static int ThumbnailIntegration(string decoder,string source){
  Profile profile=new Profile{Host="127.0.0.1",Port=21210,User="anonymous",ThumbnailDecoder=decoder};FtpClient ftp=new FtpClient(profile);string folder=Path.Combine(Path.GetTempPath(),"airspeed-thumb-test-"+Guid.NewGuid());Directory.CreateDirectory(folder);string prefix=Path.Combine(folder,"prefix.mxf"),invalid=Path.Combine(folder,"invalid.bin");
  try{ftp.Upload(source,"/preview.mxf",new TransferControl());long received=ftp.Preview("/preview.mxf",prefix,Thumbnails.MaxBytes,new TransferControl());Check(received==Thumbnails.MaxBytes&&new FileInfo(prefix).Length==Thumbnails.MaxBytes&&new FileInfo(source).Length>received,"Prévia FTP limitada a 8 MB antes de baixar todo o MXF");
   using(Stream expected=File.OpenRead(source))using(Stream actual=File.OpenRead(prefix)){bool equal=true;int b;while((b=actual.ReadByte())>=0)if(b!=expected.ReadByte()){equal=false;break;}Check(equal,"Trecho FTP corresponde exatamente ao início da mídia");}
   ClipRow row=new ClipRow{File=new FileEntry{Name="preview.mxf",Path="/preview.mxf",Size=new FileInfo(source).Length}};string cached=Thumbnails.Generate(profile,row,new TransferControl());using(System.Drawing.Image image=System.Drawing.Image.FromFile(cached))Check(image.Width==320&&image.Height==180,"FFmpeg extrai quadro do MXF parcial sem transferência completa");
   DateTime stamp=File.GetLastWriteTimeUtc(cached);Check(Thumbnails.Generate(profile,row,new TransferControl())==cached&&File.GetLastWriteTimeUtc(cached)==stamp,"Prévia em cache reutilizada");
   string oldKey=Thumbnails.Key(profile,row);row.File.Size++;Check(oldKey!=Thumbnails.Key(profile,row),"Mudança no arquivo invalida cache");row.File.Size--;
   File.WriteAllText(invalid,"não é mídia");ftp.Upload(invalid,"/invalid-preview.bin",new TransferControl());bool failed=false;try{Thumbnails.Generate(profile,new ClipRow{File=new FileEntry{Name="invalid-preview.bin",Path="/invalid-preview.bin",Size=10}},new TransferControl());}catch(IOException){failed=true;}Check(failed,"Mídia sem quadro retorna indisponível");Check(Directory.GetFiles(Thumbnails.CacheDirectory,"*.part").Length==0,"Trechos temporários removidos após sucesso e falha");
   TransferControl cancelled=new TransferControl();cancelled.Cancelled=true;bool stopped=false;try{ftp.Preview("/preview.mxf",Path.Combine(folder,"cancel.part"),Thumbnails.MaxBytes,cancelled);}catch(OperationCanceledException){stopped=true;}Check(stopped&&!File.Exists(Path.Combine(folder,"cancel.part")),"Prévia cancelada não começa a transferência");File.Delete(cached);Console.WriteLine(count+" verificações de thumbnail passaram");return 0;
  }finally{Directory.Delete(folder,true);}
 }
 static int Main(string[] args){try{
  if(args.Length==1&&args[0]=="publication")return CheckPublication();
  if(args.Length==6&&args[0]=="parity")return Parity(args);
  if(args.Length==4&&args[0]=="recovery")return RecoveryTest(args);
  if(args.Length==5&&args[0]=="render")return RenderTest(args);if(args.Length==0)PublishChecks();
 if(args.Length==3&&args[0]=="thumbnail")return ThumbnailIntegration(args[1],args[2]);
 if(args.Length>0&&args[0]=="api")return ApiIntegration();
 if(args.Length>0)return Integration(args[0]);
  FileEntry m=ListingParser.Parse("type=file;size=123;modify=20260101120000; material com espaço.mxf");Check(m.Name=="material com espaço.mxf"&&m.Size==123,"MLSD nomes");Check(m.Modified.Value.Kind==DateTimeKind.Utc,"MLSD UTC");
  Check(ListingParser.Parse("type=cdir; .")==null,"MLSD cdir");
  FileEntry u=ListingParser.Parse("-rw-r--r-- 1 user group 987 Jan  2 12:30 meu clipe.mxf");Check(u.Name=="meu clipe.mxf"&&u.Size==987,"Unix");Check(!u.Modified.HasValue,"LIST timezone desconhecido");
  Check(ListingParser.Parse("drwxr-xr-x 2 user group 4096 Dec 31 2025 pasta").Directory,"Unix pasta");
  Check(ListingParser.Parse("01-02-26  01:30PM  123 clipe com espaço.mxf").Size==123,"DOS arquivo");
  Check(ListingParser.Parse("01-02-2026  01:30PM  <DIR> pasta").Directory,"DOS pasta");
  bool thrown=false;try{ListingParser.Parse("listagem desconhecida");}catch(FormatException){thrown=true;}Check(thrown,"Parser rejeita desconhecido");
  thrown=false;try{ListingParser.Parse("type=file;size=1; ../escape");}catch(FormatException){thrown=true;}Check(thrown,"Travessia rejeitada");
  var page=ClipXml.Page(ClipXml.Parse("<AMS><Reply Status=\"OK\"/><ClipList NumClips=\"2\"><Clip ID=\"0_1\"/><Clip ID=\"0_2\"/></ClipList></AMS>"));Check(page.Count==2&&page.Ids[1]=="0_2","API ClipList sintética");
  ClipData clip=ClipXml.Data(ClipXml.Parse("<AMS><Reply Status=\"OK\"/><ClipData ID=\"VIDEO88\" Name=\"Jornal &amp; Esporte\" Codec=\"IMX-50\" CreationDate=\"26/11/03 12:10:00\"><AudioStream1 Channels=\"2\"/></ClipData></AMS>"),"0_88");Check(clip.Id=="0_88"&&clip.Get("ID")=="VIDEO88","ID interno separado de Video ID");Check(clip.Get("Name")=="Jornal & Esporte","XML entities");Check(clip.Get("AudioStream1.Channels")=="2","Todos os atributos de áudio");
  thrown=false;try{ClipXml.Parse("<AMS><Reply Status=\"ERROR\" ErrNum=\"4\" Msg=\"Busy\"/></AMS>");}catch(ApiException ex){thrown=ex.Number==4;}Check(thrown,"API busy");
  thrown=false;try{ClipXml.Parse("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///etc/passwd'>]><AMS>&e;</AMS>");}catch(System.Xml.XmlException){thrown=true;}Check(thrown,"DTD rejeitado");
  int calls=0,visited=0;ClipXml.Walk(delegate(bool reset,int size){Check(reset==(calls==0)&&size==50,"ResetList e limite");ClipPage p=new ClipPage();int total=calls++==0?50:3;for(int i=0;i<total;i++)p.Ids.Add(calls+"_"+i);p.Count=total;return p;},delegate(string id){visited++;});Check(calls==2&&visited==53,"Paginação completa");
  thrown=false;try{ClipXml.Walk(delegate(bool reset,int size){ClipPage p=new ClipPage();p.Count=50;p.Ids.Add("repetido");return p;},delegate(string id){});}catch(FormatException){thrown=true;}Check(thrown,"Paginação repetida aborta");
  FileEntry file=E("0_88.mxf",200);ClipRow row=new ClipRow{File=file};ClipJoin.Apply(new ClipRow[]{row},clip,new FileStemAssociation());Check(row.Clip==clip&&row.Name=="Jornal & Esporte"&&row.VideoId=="VIDEO88","Associação FTP-ID isolada");
  ClipRow unmatched=new ClipRow{File=E("outro.mxf",100)};ClipJoin.Apply(new ClipRow[]{unmatched},clip,new FileStemAssociation());Check(unmatched.Clip==null&&unmatched.Name=="Nome indisponível","FTP sem API preservado");
  Settings settings=new Settings();Profile profile=new Profile();settings.Profiles.Add(profile);Check(profile.ReadOnly&&profile.ApiPort==59451&&profile.FtpPath=="/active/clips","Padrões seguros");
  using(StringReader input=new StringReader("<Settings><Profiles><Profile><Name>Legado</Name></Profile></Profiles></Settings>")){Settings loaded=(Settings)new System.Xml.Serialization.XmlSerializer(typeof(Settings)).Deserialize(input);Check(loaded.Profiles[0].ReadOnly&&loaded.Profiles[0].ApiPort==59451,"Migração XML legado");}
  string expectedQuery="<?xml version=\"1.0\" encoding=\"utf-8\"?><AMS><DatabaseControl><GetClipData ID=\"0_88\" GetPaths=\"true\" GMT=\"false\" /></DatabaseControl></AMS>";
  Check(ClipXml.Envelope(ClipXml.DataCommand("0_88",true,false))==expectedQuery,"Mesmo XML do script fornecido, sem NULL");
  Check(ClipXml.DataCommand("a\"&",true,false).IndexOf("a&quot;&amp;",StringComparison.Ordinal)>=0,"Escape do ID na consulta");
  AirSpeedAssociation matcher=new AirSpeedAssociation();ClipRow videoRow=new ClipRow{File=E("VIDEO88.mxf",4096)};ClipRow nameRow=new ClipRow{File=E("Jornal & Esporte.mxf",4096)};ClipRow internalRow=new ClipRow{File=E("0_88.mxf",4096)};
  ClipJoin.Reconcile(new ClipRow[]{videoRow,nameRow,internalRow},new ClipData[]{clip},matcher);Check(videoRow.Clip==clip&&videoRow.Association=="Video ID","FTP associado por Video ID");Check(nameRow.Clip==clip&&nameRow.Association=="Nome exato","FTP associado por nome exato");Check(internalRow.Clip==clip&&internalRow.Association=="ID interno","FTP associado por ID interno");Check(videoRow.File.Size==4096&&videoRow.Type=="MXF · IMX-50","Tamanho FTP e tipo com codec");
  ClipData duplicate=new ClipData{Id="0_99"};duplicate.Fields["Name"]=clip.Get("Name");duplicate.Fields["ID"]="OUTRO";ClipJoin.Reconcile(new ClipRow[]{nameRow},new ClipData[]{clip,duplicate},matcher);Check(nameRow.Clip==null&&nameRow.Association.StartsWith("Ambígua"),"Nomes duplicados não geram vínculo falso");
  duplicate.Fields["Name"]="Outro";duplicate.Fields["ID"]="Jornal & Esporte";ClipJoin.Reconcile(new ClipRow[]{nameRow},new ClipData[]{clip,duplicate},matcher);Check(nameRow.Clip==duplicate&&nameRow.Association=="Video ID","Video ID tem prioridade sobre nome");
  ClipJoin.Reconcile(new ClipRow[]{nameRow},new ClipData[]{clip},matcher);Check(nameRow.Clip==clip,"Cache recalculado sem vínculo antigo");
  ClipData dotted=new ClipData{Id="0_100"};dotted.Fields["Name"]="VHT_ABERTURA.Transcoded.01.Copy.01";ClipRow dottedRow=new ClipRow{File=E("VHT_ABERTURA.Transcoded.01.Copy.01.mxf",100)};ClipJoin.Reconcile(new ClipRow[]{dottedRow},new ClipData[]{dotted},matcher);Check(dottedRow.Clip==dotted,"Nome com vários pontos preservado");
  ClipData pathData=ClipXml.Data(ClipXml.Parse("<AMS><Reply Status=\"OK\"/><ClipData ID=\"RT0000VHVOLTA\" Name=\"VHT_ABERTURA\"/><Paths Video=\"UNC-de-teste\"/></AMS>"),"0_88");Check(pathData.Get("Paths.Video")=="UNC-de-teste","Paths preservados nos detalhes, resposta sintética");
  TransferSnapshot snapshot=TransferSnapshot.Create(4000000,-1,5000000,0,4);
  Check(snapshot.Estimated&&snapshot.Percent==80&&snapshot.Total==5000000,"Total FTP estimado quando RETR não informa tamanho");
  Check(snapshot.Remaining==1&&snapshot.Speed==1000000,"Velocidade e ETA com tamanho da listagem");
  snapshot=TransferSnapshot.Create(6000000,-1,5000000,0,6);Check(snapshot.Percent==99&&!snapshot.Remaining.HasValue,"Estimativa excedida não indica conclusão");
  snapshot=TransferSnapshot.Create(4000000,-1,null,0,4);Check(snapshot.Percent==-1&&!snapshot.Remaining.HasValue&&snapshot.Speed==1000000,"Sem total mantém velocidade, sem porcentagem falsa");
  snapshot=TransferSnapshot.Create(4000000,8000000,5000000,3000000,1);Check(!snapshot.Estimated&&snapshot.Percent==50&&snapshot.Remaining==4,"Total RETR prevalece e retomada não duplica offset");
  snapshot=TransferSnapshot.Create(0,0,0,0,0);Check(snapshot.Percent==-1&&snapshot.Speed==0,"Arquivo vazio não divide por zero");
  int active=0,peak=0,finished=0;System.Threading.ManualResetEvent go=new System.Threading.ManualResetEvent(false);System.Threading.Thread[] workers=new System.Threading.Thread[8];
  for(int wi=0;wi<workers.Length;wi++){workers[wi]=new System.Threading.Thread(delegate(){go.WaitOne();TransferSlots.Run(new TransferControl(),delegate{int now=System.Threading.Interlocked.Increment(ref active);int old;do{old=peak;if(now<=old)break;}while(System.Threading.Interlocked.CompareExchange(ref peak,now,old)!=old);System.Threading.Thread.Sleep(50);System.Threading.Interlocked.Decrement(ref active);System.Threading.Interlocked.Increment(ref finished);});});workers[wi].IsBackground=true;workers[wi].Start();}go.Set();foreach(System.Threading.Thread thread in workers)Check(thread.Join(3000),"Fila concorrente termina sem deadlock");go.Close();Check(finished==8&&peak<=4&&active==0,"Oito trabalhos respeitam limite global de quatro");
  bool stopped=false;TransferControl stoppedControl=new TransferControl();stoppedControl.Cancelled=true;try{TransferSlots.Run(stoppedControl,delegate{throw new Exception("Não deveria iniciar");});}catch(OperationCanceledException){stopped=true;}Check(stopped,"Trabalho cancelado não executa após obter vaga");bool slotReleased=false;TransferSlots.Run(new TransferControl(),delegate{slotReleased=true;});Check(slotReleased,"Vaga liberada após cancelamento");
  List<string> direct=ClipLookup.DirectIds(new FileEntry[]{E("0_162.mxf",100),E("0_162.proxy",10),E("VIDEO_ABC.mxf",10),new FileEntry{Name="0_999",Directory=true}});Check(direct.Count==1&&direct[0]=="0_162","ID interno obtido do FTP sem GetClipList");
  List<ClipData> loadedClips=new List<ClipData>();int warnings=0;int directCalls=0;
  ClipLoader.Load(new FileEntry[]{E("0_162.mxf",100)},delegate(string id){directCalls++;ClipData item=new ClipData{Id=id};item.Fields["Name"]="VHT ABERTURA";item.Fields["ID"]="RT0000VHVOLTA";return item;},delegate{Check(directCalls==1,"GetClipData ocorre antes de GetClipList");throw new FormatException("Lista não suportada");},loadedClips.Add,delegate(string message){warnings++;},delegate{});
  ClipRow display=new ClipRow{File=E("0_162.mxf",100)};ClipJoin.Reconcile(new ClipRow[]{display},loadedClips,new AirSpeedAssociation());Check(display.Name=="VHT ABERTURA"&&display.VideoId=="RT0000VHVOLTA"&&display.File.Name=="0_162.mxf","Nome API, Video ID e arquivo FTP separados mesmo sem GetClipList");Check(warnings==1&&loadedClips.Count==1,"Falha da lista preserva GetClipData");
  Check(new ClipRow{File=E("0_162.mxf",100)}.Name=="Nome indisponível","ID técnico não é apresentado como nome");
  directCalls=0;ClipLoader.Load(new FileEntry[]{E("0_162.mxf",100)},delegate(string id){directCalls++;return new ClipData{Id=id};},delegate{return new List<string>{"0_162","0_163"};},delegate(ClipData item){},delegate(string warning){},delegate{});Check(directCalls==2,"Consulta direta não duplicada pela lista");
  TransferMeter meter=new TransferMeter(1000);Check(meter.BytesPerSecond(3000,2)==1000,"Velocidade exclui parcial anterior");Check(meter.SecondsRemaining(3000,5000,2)==2,"ETA em segundos");Check(!meter.SecondsRemaining(3000,-1,2).HasValue,"ETA desconhecido sem total");Check(meter.BytesPerSecond(3000,0)==0,"Sem divisão por zero");
  Check(DownloadRule.Wildcard("SH0010SWPRODBL03EXIB","SH*EXIB"),"SH prefixo/sufixo aceito");
  Check(!DownloadRule.Wildcard("XSH0010EXIB","SH*EXIB")&&!DownloadRule.Wildcard("SH0010EXIBX","SH*EXIB"),"Prefixo e sufixo ancorados");
  Check(DownloadRule.Wildcard("SD00003WPRODBLOC02","*SD*")&&DownloadRule.Wildcard("abcSDxyz","*SD*"),"SD em qualquer posição");
  Check(DownloadRule.Wildcard("sh123exib","SH*EXIB")&&DownloadRule.Wildcard("SH1EXIB","SH?EXIB")&&!DownloadRule.Wildcard("SH12EXIB","SH?EXIB"),"Wildcard sem regex e sem diferença de caixa");
  Check(!DownloadRule.Wildcard("","*")&&!DownloadRule.Wildcard("abc","")&&!DownloadRule.Wildcard("abc",new string('*',257)),"Padrões vazios/longos rejeitados");
  ClipData autoClip=new ClipData{Id="0_10"};autoClip.Fields["ID"]="SH0010SWPRODBL03EXIB";autoClip.Fields["Name"]="Programa SD";autoClip.Fields["CreationDate"]="2026-11-04T10:00:00";autoClip.Fields["IngestStatus"]="Recording";
  ClipRow autoRow=new ClipRow{File=new FileEntry{Name="0_10.mxf",Path="/active/clips/0_10.mxf"},Clip=autoClip};List<ClipRow> inventory=new List<ClipRow>{autoRow};
  string autoFolder=Path.GetTempPath();DownloadRule autoRule=new DownloadRule{Enabled=true,Destination=autoFolder};List<DownloadRule> rules=new List<DownloadRule>{autoRule};List<AutomationRecord> history=new List<AutomationRecord>();int waiting;DateTime autoNow=DateTime.UtcNow;
  Check(AutomationPlanner.Plan(rules,history,inventory,autoNow,out waiting).Count==0&&waiting==1,"Gravando no primeiro poll aguarda sem descartar clipe");
  autoClip.Fields["IngestStatus"]="Complete";List<AutomaticDownload> scheduled=AutomationPlanner.Plan(rules,history,inventory,autoNow,out waiting);Check(scheduled.Count==1&&scheduled[0].Record.Attempts==1,"Gravação concluída dispara sem depender de tamanho");
  Check(AutomationPlanner.Plan(rules,history,inventory,autoNow,out waiting).Count==0,"Reserva evita fila duplicada");
  AutomationPlanner.Finish(history[0],new IOException("rede"),autoNow);Check(AutomationPlanner.Plan(rules,history,inventory,autoNow,out waiting).Count==0,"Falha respeita backoff");
  Check(AutomationPlanner.Plan(rules,history,inventory,autoNow.AddMinutes(2),out waiting).Count==1&&history[0].Attempts==2,"Falha tenta novamente");AutomationPlanner.Finish(history[0],new IOException("rede"),autoNow.AddMinutes(2));
  Check(AutomationPlanner.Plan(rules,history,inventory,autoNow.AddMinutes(5),out waiting).Count==1&&history[0].Attempts==3,"Terceira tentativa permitida");AutomationPlanner.Finish(history[0],new IOException("rede"),autoNow.AddMinutes(5));
  Check(AutomationPlanner.Plan(rules,history,inventory,autoNow.AddHours(1),out waiting).Count==0,"Não repete falhas indefinidamente");
  history[0].Attempts=0;AutomationPlanner.Plan(rules,history,inventory,autoNow.AddHours(1),out waiting);AutomationPlanner.Finish(history[0],null,autoNow);Check(AutomationPlanner.Plan(rules,history,inventory,autoNow.AddHours(2),out waiting).Count==0,"Concluído nunca repete");
  Profile autoServer=new Profile{Name="Servidor A",Rules=rules,AutomationHistory=history};string persisted;System.Xml.Serialization.XmlSerializer serializer=new System.Xml.Serialization.XmlSerializer(typeof(Profile));using(StringWriter output=new StringWriter()){serializer.Serialize(output,autoServer);persisted=output.ToString();}Profile restored;using(StringReader input=new StringReader(persisted))restored=(Profile)serializer.Deserialize(input);
  Check(restored.Id==autoServer.Id&&restored.Rules.Count==1&&restored.AutomationHistory.Count==1&&AutomationPlanner.Plan(restored.Rules,restored.AutomationHistory,inventory,autoNow,out waiting).Count==0,"Histórico e identidade persistem após reinício");
  Profile otherServer=new Profile();Check(otherServer.Id!=autoServer.Id&&otherServer.Rules.Count==0&&otherServer.AutomationHistory.Count==0,"Novo AirSpeed não herda regras/histórico");
  DownloadRule otherRule=new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder};otherServer.Rules.Add(otherRule);Check(AutomationPlanner.Plan(otherServer.Rules,otherServer.AutomationHistory,inventory,autoNow,out waiting).Count==1,"Mesmo ID em outro servidor é independente");
  autoClip.Fields["CreationDate"]="2026-11-05T10:00:00";Check(AutomationPlanner.Plan(rules,history,inventory,autoNow,out waiting).Count==1,"ID interno reutilizado com nova criação transfere");
  List<AutomationRecord> baselineHistory=new List<AutomationRecord>();DownloadRule newOnly=new DownloadRule{Enabled=true,Destination=autoFolder};Check(AutomationPlanner.Plan(new List<DownloadRule>{newOnly},baselineHistory,inventory,autoNow,out waiting).Count==0&&newOnly.Initialized,"Existentes não baixam por padrão");
  autoClip.Fields["CreationDate"]="2026-11-06T10:00:00";Check(AutomationPlanner.Plan(new List<DownloadRule>{newOnly},baselineHistory,inventory,autoNow,out waiting).Count==1,"Novo clipe após baseline baixa");
  DownloadRule nameRule=new DownloadRule{Field="Name",Pattern="*SD*",Enabled=true,IncludeExisting=true,Destination=autoFolder};Check(nameRule.Matches(autoRow),"Regra pode usar Nome da API");nameRule.Pattern="SH*EXIB";Check(!nameRule.Matches(autoRow),"Nome e ID não são confundidos");
  DownloadRule overlap=new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder};List<ClipRow> aliases=new List<ClipRow>{autoRow,new ClipRow{Clip=autoClip,File=new FileEntry{Name="alias.mxf",Path="/alias.mxf"}}};Check(AutomationPlanner.Plan(new List<DownloadRule>{overlap,new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder}},new List<AutomationRecord>(),aliases,autoNow,out waiting).Count==1,"Regras sobrepostas e aliases FTP não duplicam clipe");
  autoClip.Fields["IngestStatus"]="42";DownloadRule strict=new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder};Check(AutomationPlanner.Plan(new List<DownloadRule>{strict},new List<AutomationRecord>(),inventory,autoNow,out waiting).Count==0&&waiting==1,"Estado numérico desconhecido não presume gravação concluída");strict.RequireComplete=false;Check(AutomationPlanner.Plan(new List<DownloadRule>{strict},new List<AutomationRecord>(),inventory,autoNow,out waiting).Count==1,"Usuário pode optar por disparar ao aparecer");autoClip.Fields["IngestStatus"]="Recording";Check(AutomationPlanner.Plan(new List<DownloadRule>{strict},new List<AutomationRecord>(),inventory,autoNow,out waiting).Count==0,"Estado explícito ocupado impede disparo mesmo sem exigência");
  strict.Enabled=false;Check(AutomationPlanner.Plan(new List<DownloadRule>{strict},new List<AutomationRecord>(),inventory,autoNow,out waiting).Count==0,"Regra desativada não executa");

  autoClip.Fields["IngestStatus"]="Complete";autoRow.Association="ID interno";ClipRow firstAlias=new ClipRow{Clip=autoClip,Association="Video ID",File=new FileEntry{Name="VIDEO.mxf",Path="/VIDEO.mxf"}};
  Check(AutomationPlanner.Plan(new List<DownloadRule>{new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder}},new List<AutomationRecord>(),new List<ClipRow>{firstAlias,autoRow},autoNow,out waiting)[0].Row==autoRow,"Automação prioriza arquivo de ID interno sobre alias");
  ClipRow lateMetadata=new ClipRow{File=new FileEntry{Name="0_10.mxf",Path="/active/clips/0_10.mxf",Modified=autoNow}};DownloadRule lateRule=new DownloadRule{Enabled=true,Destination=autoFolder};List<AutomationRecord> lateHistory=new List<AutomationRecord>();AutomationPlanner.Plan(new List<DownloadRule>{lateRule},lateHistory,new List<ClipRow>{lateMetadata},autoNow,out waiting);lateMetadata.Clip=autoClip;
  Check(AutomationPlanner.Plan(new List<DownloadRule>{lateRule},lateHistory,new List<ClipRow>{lateMetadata},autoNow,out waiting).Count==0,"Metadados tardios não transformam arquivo existente em novo");
  autoClip.Fields["Name"]="TESTE SABADO DE TODOS AUTO EXIB";Check(DownloadNames.FileName(autoRow)=="TESTE SABADO DE TODOS AUTO EXIB.mxf","Download usa Name e preserva extensão FTP");autoClip.Fields["Name"]="Programa.MXF";Check(DownloadNames.FileName(autoRow)=="Programa.mxf","Extensão não duplicada");
  Check(DownloadNames.Clean("../A:B?\\C ")=="_A_B__C"||DownloadNames.Clean("../A:B?\\C ")==".._A_B__C","Nome não cria caminho externo");Check(DownloadNames.Clean("CON")=="_CON"&&DownloadNames.Clean("LPT1.txt")=="_LPT1.txt","Nomes reservados do Windows tratados");Check(DownloadNames.Clean("a"+new string('b',200)).Length<=120,"Nome limitado para preservar espaço do parcial");
  string named=Path.Combine(autoFolder,"Programa.mxf");Check(DownloadNames.Destination(autoFolder,autoRow,new string[]{named.ToUpperInvariant()})==Path.Combine(autoFolder,"Programa (2).mxf"),"Nomes iguais recebem sufixo sem distinguir caixa");
  List<AutomationRecord> namedHistory=new List<AutomationRecord>();DownloadRule namedRule=new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder};autoClip.Fields["IngestStatus"]="Complete";AutomationPlanner.Plan(new List<DownloadRule>{namedRule},namedHistory,inventory,autoNow,out waiting);Check(Path.GetFileName(namedHistory[0].Local)=="Programa.mxf","Automação também usa nome da API");
  Check(FtpDiagnostics.Protocol(new System.Net.WebException("fixture",System.Net.WebExceptionStatus.ServerProtocolViolation))&&!FtpDiagnostics.Protocol(new IOException("fixture")),"Detecção de erro de protocolo por tipo/status");Check(FtpDiagnostics.Describe(new FtpReplyException("login",530)).Contains("autenticação")&&FtpDiagnostics.Describe(new FtpReplyException("EPSV",425)).Contains("canal de dados"),"Diagnóstico distingue login e canal de dados");
  autoClip.Fields["IngestStatus"]="Recording";Check(autoRow.RecordingState=="Gravando"&&new ClipRow{Clip=autoClip}.RecordingState.Contains("aguardando FTP"),"Estado de gravação distingue clipe ainda ausente no FTP");
  Check(FtpDiagnostics.Authentication(new FtpReplyException("USER",530))&&!FtpDiagnostics.Authentication(new System.Net.ProtocolViolationException()),"Protocol violation não é classificado como senha incorreta");
  Check(new Profile().RefreshEnabled&&new Profile().RefreshSeconds==30,"Atualização periódica habilitada por padrão");
  Check(DownloadNames.FileName(new ClipRow{File=new FileEntry{Name="0_20.mxf"}})=="0_20.mxf","Sem Name mantém nome FTP como fallback");
  autoClip.Fields["IngestStatus"]="Complete";AutomationRecord legacyRecord=new AutomationRecord{Key=AutomationPlanner.Key(autoRow),Local=Path.Combine(autoFolder,"0_10.mxf"),State="Falhou",Attempts=1};AutomationPlanner.Plan(new List<DownloadRule>{namedRule},new List<AutomationRecord>{legacyRecord},inventory,autoNow,out waiting);Check(legacyRecord.Named&&Path.GetFileName(legacyRecord.Local)=="Programa.mxf","Rearmar trabalho legado adota nome API");
  ClipData sameName=new ClipData{Id="0_21"};sameName.Fields["ID"]="SH21EXIB";sameName.Fields["Name"]=autoClip.Get("Name");sameName.Fields["IngestStatus"]="Complete";List<ClipRow> sameNames=new List<ClipRow>{autoRow,new ClipRow{Clip=sameName,File=new FileEntry{Name="0_21.mxf",Path="/0_21.mxf"}}};List<AutomationRecord> distinct=new List<AutomationRecord>();AutomationPlanner.Plan(new List<DownloadRule>{new DownloadRule{Enabled=true,IncludeExisting=true,Destination=autoFolder}},distinct,sameNames,autoNow,out waiting);Check(distinct.Count==2&&distinct[0].Local!=distinct[1].Local,"Dois clipes com Name igual não disputam o mesmo destino");
  ClipPage namespaced=ClipXml.Page(ClipXml.Parse("<a:AMS xmlns:a='urn:fixture'><a:Reply Status='OK'/><a:ClipList NumClips='1'><a:Clip ID='0_55'/></a:ClipList></a:AMS>"));Check(namespaced.Count==1&&namespaced.Ids[0]=="0_55","GetClipList reconhece namespace XML");
  bool safeShape=false;try{ClipXml.Page(ClipXml.Parse("<AMS><Reply Status='OK'/><Unexpected Secret='do-not-log-me'>private-text</Unexpected></AMS>"));}catch(FormatException ex){safeShape=ex.Message.Contains("Unexpected @Secret")&&!ex.Message.Contains("do-not-log-me")&&!ex.Message.Contains("private-text");}Check(safeShape,"Diagnóstico de XML registra estrutura sem valores/texto");
  Profile runtime=new Profile{ListFallbackEndpoint="example|21|user|True"};using(StringWriter output=new StringWriter()){new System.Xml.Serialization.XmlSerializer(typeof(Profile)).Serialize(output,runtime);Check(!output.ToString().Contains("ListFallbackEndpoint"),"Fallback de listagem é temporário, sem replicação no XML");}
  Check(new FtpWireException("PASS","conexão encerrada").Message=="FTP [PASS]: conexão encerrada","Diagnóstico registra comando sem senha");
  ClipPage clipInfo=ClipXml.Page(ClipXml.Parse("<AMS><Reply Status='OK'/><TotalClips>3</TotalClips><NumClips>2</NumClips><ClipInfo><Clip ID='0_1' Name='A' In='x' iIn='0' Out='y' iOut='1'/><Clip ID='0_2' Name='B'/></ClipInfo></AMS>"));Check(clipInfo.Count==2&&clipInfo.Total==3&&clipInfo.Ids[1]=="0_2","Formato ClipInfo com contadores em elementos reconhecido");
  ClipPage nestedInfo=ClipXml.Page(ClipXml.Parse("<a:AMS xmlns:a='urn:fixture'><a:Reply Status='OK'><a:TotalClips>0</a:TotalClips><a:NumClips>0</a:NumClips><a:ClipInfo/></a:Reply></a:AMS>"));Check(nestedInfo.Count==0&&nestedInfo.Total==0,"ClipInfo vazio e com namespace dentro de Reply");
  bool countError=false;try{ClipXml.Page(ClipXml.Parse("<AMS><Reply Status='OK'/><NumClips>2</NumClips><ClipInfo><Clip ID='0_1'/></ClipInfo></AMS>"));}catch(FormatException){countError=true;}Check(countError,"ClipInfo com contagem divergente não passa por lista completa");
  int smallPages=0;List<string> smallIds=ClipXml.CollectIds(delegate(bool reset,int requested){Check(reset==(smallPages==0)&&requested==50,"Paginação ClipInfo mantém ResetList e tamanho solicitado");ClipPage p=new ClipPage{Total=5};int start=smallPages++*2;for(int i=start;i<Math.Min(start+2,5);i++)p.Ids.Add("0_"+i);p.Count=p.Ids.Count;return p;});Check(smallPages==3&&smallIds.Count==5,"Página curta não interrompe antes de TotalClips");
  List<string> largeIds=ClipXml.CollectIds(delegate(bool reset,int requested){ClipPage p=new ClipPage{Total=70,Count=70};for(int i=0;i<70;i++)p.Ids.Add("0_"+i);return p;});Check(largeIds.Count==70,"Servidor que retorna mais que 50 IDs em uma página completa é aceito");
  int partialPages=0;loadedClips.Clear();warnings=0;ClipLoader.Load(new FileEntry[0],delegate(string id){return new ClipData{Id=id};},delegate{return ClipXml.CollectIds(delegate(bool reset,int requested){if(partialPages++>0)throw new IOException("queda sintética");ClipPage p=new ClipPage{Total=3,Count=2};p.Ids.Add("0_10");p.Ids.Add("0_11");return p;});},loadedClips.Add,delegate(string warning){warnings++;},delegate{});Check(loadedClips.Count==2&&warnings==1,"Falha de página posterior preserva IDs já recebidos para GetClipData");
  partialPages=0;bool incomplete=false;try{ClipXml.CollectIds(delegate(bool reset,int requested){ClipPage p=new ClipPage{Total=2};if(partialPages++==0){p.Count=1;p.Ids.Add("0_1");}return p;});}catch(ClipListReadException ex){incomplete=ex.Ids.Count==1&&ex.Message.Contains("TotalClips");}Check(incomplete,"Página vazia prematura é relatada como lista incompleta");
  loadedClips.Clear();warnings=0;ClipLoader.Load(new FileEntry[0],delegate(string id){if(id=="0_bad")throw new FormatException("ClipData ausente");return new ClipData{Id=id};},delegate{return new List<string>{"0_good","0_bad","0_after"};},loadedClips.Add,delegate(string warning){warnings++;},delegate{});Check(loadedClips.Count==2&&loadedClips[1].Id=="0_after"&&warnings==1,"Um ClipData inválido não oculta os demais clipes");
  autoClip.Fields["Name"]="Programa";autoClip.Fields["IngestStatus"]="Complete";DownloadRule explainRule=new DownloadRule{Enabled=true,Destination=autoFolder};List<DownloadRule> explainRules=new List<DownloadRule>{explainRule};List<AutomationRecord> explainHistory=new List<AutomationRecord>();
  AutomationReport report=AutomationReport.Build(explainRules,explainHistory,inventory,autoNow);Check(report.Existing==1&&report.Decisions[0].Reason.Contains("Incluir existentes")&&!explainRule.Initialized&&explainHistory.Count==0,"Diagnóstico prevê exclusão inicial sem alterar regra nem baixar");AutomationPlanner.Plan(explainRules,explainHistory,inventory,autoNow,out waiting);explainRule.IncludeExisting=true;Check(AutomationPlanner.Plan(explainRules,explainHistory,inventory,autoNow,out waiting).Count==1,"Incluir existentes libera clipe mesmo com baseline antigo");
  AutomationPlanner.Finish(explainHistory[0],null,autoNow);report=AutomationReport.Build(explainRules,explainHistory,inventory,autoNow);Check(report.Done==1&&report.Decisions[0].State=="Já baixado","Diagnóstico informa histórico concluído");
  autoClip.Fields["IngestStatus"]="42";report=AutomationReport.Build(explainRules,new List<AutomationRecord>(),inventory,autoNow);Check(report.Waiting==1&&report.Decisions[0].Reason.Contains("IngestStatus='42'"),"Estado desconhecido aparece no motivo sem ser presumido pronto");
  report=AutomationReport.Build(explainRules,new List<AutomationRecord>(),new List<ClipRow>{new ClipRow{File=new FileEntry{Name="0_500.mxf",Path="/0_500.mxf"}}},autoNow);Check(report.Missing==1&&report.Decisions[0].State=="Sem API","FTP sem API tem diagnóstico próprio");
  autoClip.Fields["IngestStatus"]=" Done ";autoClip.Fields["TransferStatus"]="Transferring";Check(AutomationPlanner.Complete(autoRow)&&!AutomationPlanner.Busy(autoRow),"Done libera pelo IngestStatus independentemente de TransferStatus");
  List<AutomationRecord> doneHistory=new List<AutomationRecord>();Check(AutomationPlanner.Plan(explainRules,doneHistory,inventory,autoNow,out waiting).Count==1,"Done enfileira download sem validar tamanho");doneHistory[0].State="Pausado";Check(AutomationPlanner.Plan(explainRules,doneHistory,inventory,autoNow.AddHours(1),out waiting).Count==0,"Pausa manual não permite duplicata automática");doneHistory[0].State="Removido";doneHistory[0].Attempts=3;Check(AutomationPlanner.Plan(explainRules,doneHistory,inventory,autoNow.AddHours(1),out waiting).Count==0,"Removido pelo operador não é reenfileirado automaticamente");
  Check(autoRow.RecordingState=="Concluída","Done aparece como gravação concluída na interface");autoClip.Fields["IngestStatus"]="Recording";autoClip.Fields["TransferStatus"]="Done";Check(!AutomationPlanner.Complete(autoRow)&&AutomationPlanner.Busy(autoRow),"TransferStatus Done não libera IngestStatus Recording");autoClip.Fields["IngestStatus"]="Complete";autoClip.Fields["TransferStatus"]="Idle";
  explainRule.Pattern="NAO_CORRESPONDE";report=AutomationReport.Build(explainRules,new List<AutomationRecord>(),inventory,autoNow);Check(report.NoMatch==1&&report.Decisions[0].Reason.Contains("Video ID"),"Campo/padrão incorreto é explicado");

  Console.WriteLine(count+" testes passaram");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
