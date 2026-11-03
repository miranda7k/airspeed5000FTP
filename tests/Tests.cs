using System;
using System.Collections.Generic;
using System.IO;
using AirSpeed;
class Tests {
 static int count;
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
 static int ApiIntegration(){Profile p=new Profile();p.Host="127.0.0.1";p.ApiPort=59451;p.User="anonymous";p.Port=21210;using(ClipApi api=new ClipApi(p)){Check(api.Connect()==59451,"API connect Initialize");int visited=0;foreach(string id in ClipXml.CollectIds(api.List)){ClipData clip=api.Get(id);Check(clip.Id==id&&clip.Get("Codec")=="IMX-50"&&clip.Get("Paths.Video")=="UNC-fixture-video","API fragmented response e Paths");if(id=="0_88"||id=="0_89"){List<ClipRow> joined=new List<ClipRow>();foreach(FileEntry entry in new FtpClient(p).List("/"))joined.Add(new ClipRow{File=entry});ClipJoin.Reconcile(joined,new ClipData[]{clip},new AirSpeedAssociation());Check(joined.Exists(delegate(ClipRow row){return row.Clip==clip&&row.Association==(id=="0_88"?"Video ID":"Nome exato")&&row.File.Size.HasValue;}),"FTP real associado à API por Video ID/nome");}visited++;}Check(visited==51,"API IDs listados");}p.Passive=false;List<FileEntry> active=new FtpClient(p).List("/");Check(active.Exists(delegate(FileEntry e){return e.Name=="0_88.mxf";}),"MLSD ativo");p.Passive=true;p.Port=21211;Check(new FtpClient(p).List("/").Exists(delegate(FileEntry e){return e.Name=="0_88.mxf";}),"Fallback MLSD para LIST");Console.WriteLine(count+" verificações API/MLSD passaram");return 0;}
 static int Main(string[] args){try{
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
  ClipRow unmatched=new ClipRow{File=E("outro.mxf",100)};ClipJoin.Apply(new ClipRow[]{unmatched},clip,new FileStemAssociation());Check(unmatched.Clip==null&&unmatched.Name=="outro.mxf","FTP sem API preservado");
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
  TransferMeter meter=new TransferMeter(1000);Check(meter.BytesPerSecond(3000,2)==1000,"Velocidade exclui parcial anterior");Check(meter.SecondsRemaining(3000,5000,2)==2,"ETA em segundos");Check(!meter.SecondsRemaining(3000,-1,2).HasValue,"ETA desconhecido sem total");Check(meter.BytesPerSecond(3000,0)==0,"Sem divisão por zero");
  Console.WriteLine(count+" testes passaram");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
