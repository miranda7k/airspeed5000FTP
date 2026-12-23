using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using AirSpeed;
using MmIe.Core;
using MmIe.Core.Export;
using MmIe.Core.Ingest;
using MmIe.Core.Interplay;
using MmIe.Core.Modelo;

// A made-up Interplay: SOAP answers from tests/fixtures/interplay and media generated on the spot. Never a real server.
static class FakeInterplay {
 public static string Folder {get{for(DirectoryInfo d=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);d!=null;d=d.Parent){string p=Path.Combine(d.FullName,"tests","fixtures","interplay");if(Directory.Exists(p))return p;}throw new DirectoryNotFoundException("tests/fixtures/interplay");}}
 static void Make(string tool,string args){string error;System.Diagnostics.ProcessStartInfo i=new System.Diagnostics.ProcessStartInfo(tool,"-v error -y "+args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};using(System.Diagnostics.Process p=System.Diagnostics.Process.Start(i)){error=p.StandardError.ReadToEnd();p.WaitForExit();if(p.ExitCode!=0)throw new Exception(error);}}
 // One file per track, as Avid stores it: each sound has its own tone (A1 440 Hz, A2 880 Hz...).
 static void Clip(string tool,string folder,string name,string suffix,string size,int seconds,int tones){
  Directory.CreateDirectory(folder);
  Make(tool,"-f lavfi -i \"testsrc2=size="+size+":rate=30000/1001\" -t "+seconds+" -c:v mpeg2video -pix_fmt yuv422p -b:v 6M -g 15 -bf 2 -f mxf_opatom \""+Path.Combine(folder,name+"V01."+suffix+".mxf")+"\"");
  for(int i=1;i<=tones;i++)Make(tool,"-f lavfi -i \"sine=frequency="+(440*i)+":sample_rate=48000\" -t "+seconds+" -c:a pcm_s24le -ac 1 -f mxf_opatom \""+Path.Combine(folder,name+"A0"+i+"."+suffix+".mxf")+"\"");
 }
 public static List<PathRule> Media(string tool,string root){
  string news=Path.Combine(root,"Jornalismo","Avid MediaFiles","MXF","ing01.1"),raw=Path.Combine(root,"Brutos","Avid MediaFiles","MXF","ing02.1");
  Clip(tool,news,"VT MATERIA 01","5B1FE018","1280x720",56,4);Clip(tool,raw,"BRUTO CAMERA A","8E4DD001","320x180",325,1);Clip(tool,raw,"BRUTO CAMERA B","8E4DD001","320x180",20,1);
  return PathRule.Parse("\\\\isis-teste\\Jornalismo = "+Path.Combine(root,"Jornalismo")+"\n//isis-teste/Brutos/ = "+Path.Combine(root,"Brutos"));
 }
 public static InterplayClient Client(){return InterplayClient.Entrar(new TransporteMock(Folder),new Credenciais("teste","teste"),new Diagnostico(Path.Combine(Path.GetTempPath(),"interplay-teste.txt")));}
 public static Asset Named(InterplayClient c,string name){foreach(Asset a in c.ListarPasta(c.Caminho("Projects/Jornalismo")))if(a.Nome==name)return a;throw new Exception("sem "+name);}
}
// The same answers over HTTP, plus the two calls that carry an AAF.
sealed class FakeInterplayServer:IDisposable {
 readonly HttpListener http=new HttpListener();readonly TransporteMock mock=new TransporteMock(FakeInterplay.Folder);
 public readonly byte[] Aaf=new byte[2048];public byte[] Received;public string Into;public bool Drop;public string Refuse,Attributes="";public int CheckIns;public int Port;
 public FakeInterplayServer(int port){
  Port=port;new Random(3).NextBytes(Aaf);new byte[]{0xd0,0xcf,0x11,0xe0,0xa1,0xb1,0x1a,0xe1}.CopyTo(Aaf,0);
  http.Prefixes.Add("http://localhost:"+port+"/");http.Start();new Thread(Loop){IsBackground=true}.Start();
 }
 static string Envelope(string body){return "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body>"+body+"</s:Body></s:Envelope>";}
 const string Types=" xmlns=\"http://avid.com/interplay/ws/assets/types\"";
 void Loop(){
  while(true){
   HttpListenerContext c;try{c=http.GetContext();}catch(Exception){return;}
   try{
    MemoryStream m=new MemoryStream();c.Request.InputStream.CopyTo(m);byte[] data=m.ToArray();string text=Encoding.GetEncoding(28591).GetString(data),reply;
    if(c.Request.HttpMethod=="GET")reply=c.Request.Url.AbsolutePath.EndsWith("/Jobs")?null:"<definitions name='"+c.Request.Url.AbsolutePath+"'/>";
    else if(Regex.IsMatch(text,"<([a-z0-9]+:)?GetLatest[ >]"))reply=Envelope("<GetLatestResponse"+Types+"><File>"+Convert.ToBase64String(Aaf)+"</File></GetLatestResponse>");
    else if(Regex.IsMatch(text,"<([a-z0-9]+:)?CheckInAAF[ >]")){
     CheckIns++;int at=text.IndexOf("\r\n\r\n",text.IndexOf("Content-ID: <aaf@",StringComparison.OrdinalIgnoreCase))+4;int end=text.LastIndexOf("\r\n--");Received=new byte[end-at];Buffer.BlockCopy(data,at,Received,0,Received.Length);
     Match user=Regex.Match(text.Substring(0,at),"<([a-z0-9]+:)?Attribute Group=\"USER\" Name=\"([^\"]+)\">([^<]*)<");Attributes=user.Success?user.Groups[2].Value+"="+System.Net.WebUtility.HtmlDecode(user.Groups[3].Value):"";
     Into=Regex.Match(text,"InterplayURI>([^<]+)</").Groups[1].Value;if(Drop){c.Response.Abort();continue;}
     if(Refuse!=null)reply=Envelope("<CheckInAAFResponse"+Types+"><Errors><Error Code=\""+Refuse+"\"><Message>mensagem</Message><Details>detalhe do servidor</Details></Error></Errors></CheckInAAFResponse>");
     else reply=Envelope("<CheckInAAFResponse"+Types+"><InterplayURI>"+FakeInterplay.Named(FakeInterplay.Client(),"VT MATERIA 01").Uri+"</InterplayURI></CheckInAAFResponse>");
    }else{
     string soap=Encoding.UTF8.GetString(data);XElement body=null;foreach(XElement e in XDocument.Parse(soap).Descendants())if(e.Name.LocalName=="Body")body=e;
     string op="";foreach(XElement e in body.Elements()){op=e.Name.LocalName;break;}reply=mock.Enviar(c.Request.Url.AbsolutePath.Substring(10),op,soap);
    }
    if(reply==null)c.Response.StatusCode=404;else{byte[] b=Encoding.UTF8.GetBytes(reply);c.Response.ContentType="text/xml; charset=utf-8";c.Response.OutputStream.Write(b,0,b.Length);}
    c.Response.Close();
   }catch(Exception e){Console.Error.WriteLine("fixture: "+e.Message);try{c.Response.StatusCode=500;c.Response.Close();}catch(Exception){}}
  }
 }
 public void Dispose(){http.Close();}
}

static class InterplayTests {
 static bool Throws<T>(Action a,string part) where T:Exception{try{a();}catch(T e){if(!e.Message.Contains(part))Console.Error.WriteLine("mensagem: "+e.Message);return e.Message.Contains(part);}return false;}
 public static void Run(Action<bool,string> check){
  List<InterplayServer> servers=InterplayServer.Parse("Estudio; ws1; ws2\r\n\nArquivo; http://ws3:8080/services/Assets?wsdl\n");
  check(servers.Count==2&&servers[0].Backup=="ws2"&&servers[1].Host=="ws3:8080"&&servers[1].Backup==""&&InterplayServer.Parse(InterplayServer.Text(servers))[0].Host=="ws1","servidores do Interplay");
  check(Throws<ArgumentException>(delegate{InterplayServer.Parse("A;x y");},"Linha 1")&&Throws<ArgumentException>(delegate{InterplayServer.Parse("A");},"lookup")&&Throws<ArgumentException>(delegate{InterplayServer.Parse("A;x\na;y");},"repetido"),"servidor inválido recusado");
  string shared=Path.Combine(Path.GetTempPath(),"srv-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(shared);
  check(InterplayServer.Shared(shared).Count==0,"sem lista na pasta do programa");File.WriteAllText(Path.Combine(shared,InterplayServer.SharedFile),"\ufeffE1; l1; l2\r\nE2; l3\r\n",new UTF8Encoding(false));
  List<InterplayServer> merged=InterplayServer.Merge(InterplayServer.Shared(shared),new List<InterplayServer>{new InterplayServer{Name="e1",Host="e1"},new InterplayServer{Name="Outro",Host="x"}});Directory.Delete(shared,true);
  check(merged.Count==3&&merged[0].Name=="E1"&&merged[0].Host=="l1"&&merged[2].Name=="Outro","lista da pasta corrige o cadastro sem lookup");
  List<PathRule> rules=PathRule.Parse("\\\\isis\\Jor = Z:\\\n\\\\isis\\Jor\\Sub=Y:\\k");
  Func<string,string> map=delegate(string p){return PathRule.Map(rules,p).Replace('/','\\');};
  check(map("\\\\ISIS\\jor\\a.mxf")=="Z:\\a.mxf"&&map("\\\\isis\\Jor\\Sub\\a.mxf")=="Y:\\k\\a.mxf"&&PathRule.Map(rules,"\\\\isis\\Jornal\\a.mxf")=="\\\\isis\\Jornal\\a.mxf","troca de caminhos só em pastas inteiras");
  check(InterplayMedia.FileName(" VT: \"a/b\"? ")=="VT_ _a_b__"&&InterplayMedia.FileName("CON")=="clipe"&&InterplayMedia.FileName("...")=="clipe","nome de arquivo seguro");

  InterplayClient c=FakeInterplay.Client();
  check(c.Workgroup=="Exemplo","workgroup lido do servidor");
  bool refused=false;try{InterplayClient.Entrar(new TransporteMock(FakeInterplay.Folder),new Credenciais("teste","errada"),new Diagnostico(Path.GetTempFileName()));}catch(InterplayException){refused=true;}check(refused,"senha errada recusada");
  Asset sequence=FakeInterplay.Named(c,"SEQ SEM MIXDOWN");
  List<InterplayMedia.Cut> cuts=InterplayMedia.Cuts(new ResolvedorDeFontes(c).Resolver(sequence));
  check(cuts.Count==3&&cuts[0].Frames==450&&cuts[1].Frames==600&&cuts[2].Frames==299&&cuts[1].Video.MarkIn==9000&&cuts[1].Sounds.Count==1&&cuts[1].Sounds[0].Posicao==0,"cortes da sequence");

  SourceMedia one=new SourceMedia{Path="a",Seconds=20,In=2,Out=12},two=new SourceMedia{Path="b",Seconds=8};
  List<SourceMedia> trim=InterplayMedia.Trim(new SourceMedia[]{one,two},8,13);
  check(trim.Count==2&&Math.Abs(trim[0].In-10)<.02&&Math.Abs(trim[0].Duration-2)<.04&&trim[1].In==0&&Math.Abs(trim[1].Duration-3)<.04&&Math.Abs(InterplayMedia.Length(trim)-5)<.07,"entrada e saída atravessando um corte");

  string root=Path.Combine(Path.GetTempPath(),"isis-"+Guid.NewGuid().ToString("N")),src=Path.Combine(root,"origem"),dst=Path.Combine(root,"destino");Directory.CreateDirectory(src);Directory.CreateDirectory(dst);
  try{
   string target=IsisTransfer.Target(dst,"MMCENTRAL");check(target==Path.Combine(dst,"Avid MediaFiles","MXF","MMCENTRAL"),"pasta de mídia do destino");
   check(Throws<ArgumentException>(delegate{IsisTransfer.Target(dst,"1");},"números")&&Throws<ArgumentException>(delegate{IsisTransfer.Target(dst,"..");},"Pasta")&&Throws<ArgumentException>(delegate{IsisTransfer.Target(dst,"a\\b");},"Pasta")&&Throws<DirectoryNotFoundException>(delegate{IsisTransfer.Target(dst+"x","A");},"não existe"),"pastas perigosas recusadas");
   string inner=Path.Combine(dst,"Avid MediaFiles");Directory.CreateDirectory(inner);check(Throws<ArgumentException>(delegate{IsisTransfer.Target(inner,"A");},"raiz"),"raiz dentro de Avid MediaFiles recusada");
   Random random=new Random(4);Func<IsisRecord> make=delegate{IsisRecord r=new IsisRecord{Name="t",Target=target};foreach(string n in new string[]{"V01.mxf","A01.mxf"}){string p=Path.Combine(src,n);if(!File.Exists(p)){byte[] b=new byte[1500007];random.NextBytes(b);File.WriteAllBytes(p,b);}r.Files.Add(new IsisFile{Name=n,Source=p,Bytes=new FileInfo(p).Length});}return r;};
   // Cancelled half way: no trace at the destination.
   TransferControl stop=new TransferControl();stop.Progress=delegate(long d,long t){if(d>t*6/10)stop.Cancelled=true;};
   bool cancelled=false;try{new IsisTransfer(stop,null).Copy(make());}catch(OperationCanceledException){cancelled=true;}check(cancelled&&Directory.GetFiles(target).Length==0,"cópia cancelada não deixa arquivos");
   IsisRecord done=make();long last=0,all=0;TransferControl go=new TransferControl{Progress=delegate(long d,long t){last=d;all=t;}};new IsisTransfer(go,null).Copy(done);
   check(Directory.GetFiles(target).Length==2&&Convert.ToBase64String(File.ReadAllBytes(Path.Combine(target,"V01.mxf")))==Convert.ToBase64String(File.ReadAllBytes(Path.Combine(src,"V01.mxf")))&&last==all&&done.Stage=="Mídia no destino","cópia conferida");
   check(File.Exists(Path.Combine(IsisTransfer.DirectoryPath,done.Id+".xml")),"registro da transferência");File.Delete(Path.Combine(IsisTransfer.DirectoryPath,done.Id+".xml"));
DateTime stamp=File.GetLastWriteTimeUtc(Path.Combine(target,"V01.mxf"));IsisRecord again=make();new IsisTransfer(new TransferControl(),null).Copy(again);File.Delete(Path.Combine(IsisTransfer.DirectoryPath,again.Id+".xml"));
   check(again.Files[0].State=="Já estava no destino"&&again.Stage=="Mídia no destino"&&File.GetLastWriteTimeUtc(Path.Combine(target,"V01.mxf"))==stamp,"repetir aproveita a cópia igual sem regravar");
   byte[] other=File.ReadAllBytes(Path.Combine(target,"V01.mxf"));other[700000]^=1;File.WriteAllBytes(Path.Combine(target,"V01.mxf"),other);
   check(Throws<IOException>(delegate{new IsisTransfer(new TransferControl(),null).Copy(make());},"arquivo diferente")&&File.ReadAllBytes(Path.Combine(target,"V01.mxf"))[700000]==other[700000]&&Directory.GetFiles(target).Length==2,"arquivo diferente no destino não é substituído");
   File.WriteAllText(Path.Combine(target,"A01.mxf.part"),"x");check(Throws<IOException>(delegate{new IsisTransfer(new TransferControl(),null).Copy(make());},".part")&&File.Exists(Path.Combine(target,"A01.mxf.part")),"cópia de outro computador não é tocada");
   check(Throws<InvalidOperationException>(delegate{IsisTransfer.Files(c,FakeInterplay.Named(c,"ENTREVISTA OFFLINE"),delegate(string p){return p;},new TransferControl());},"não está online"),"material offline não é transferido");
  }finally{Directory.Delete(root,true);}
 }
 // interplay <ffmpeg>: playback sources, export and the whole transfer against the fake servers.
 public static int Media(string tool,Action<bool,string> check){
  string root=Path.Combine(Path.GetTempPath(),"interplay-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   List<PathRule> rules=FakeInterplay.Media(tool,root);Func<string,string> path=delegate(string p){return PathRule.Map(rules,p);};FfmpegRenderer renderer=new FfmpegRenderer(tool);
   using(FakeInterplayServer from=new FakeInterplayServer(21231))using(FakeInterplayServer to=new FakeInterplayServer(21232)){
    Func<int,InterplayClient> enter=delegate(int port){return InterplayClient.Entrar(new TransporteHttp("localhost:"+port),new Credenciais("teste","teste"),new Diagnostico(Path.Combine(root,"diag.txt")));};
    InterplayClient source=enter(21231),target=enter(21232);Asset clip=FakeInterplay.Named(source,"VT MATERIA 01"),sequence=FakeInterplay.Named(source,"SEQ SEM MIXDOWN");
    List<string> warnings=new List<string>();List<SourceMedia> pieces=InterplayMedia.Load(new ResolvedorDeFontes(source).Resolver(clip),clip.Nome,path,renderer,new TransferControl(),warnings);
    check(pieces.Count==1&&pieces[0].Sounds.Count==4&&pieces[0].Channels==4&&pieces[0].Name=="VT MATERIA 01"&&warnings.Count==0,"master clip com vídeo e 4 áudios separados");
    List<SourceMedia> cuts=InterplayMedia.Load(new ResolvedorDeFontes(source).Resolver(sequence),sequence.Nome,path,renderer,new TransferControl(),warnings);
    check(cuts.Count==3&&Math.Abs(InterplayMedia.Length(cuts)-1349*1001/30000.0)<.07&&Math.Abs(cuts[1].In-300.3)<.001&&Math.Abs(cuts[1].Sounds[0].Shift+cuts[1].In-25.025)<.001,"sequence com cortes reproduzível");
    // 2 s around the first cut (at 15.015 s).
    string mxf=Path.Combine(root,"corte.mxf"),mp4=Path.Combine(root,"corte.mp4");RenderJob job=new RenderJob{Profile=PublishFiles.DefaultProfile(),VideoId="EXPORT",Inputs=InterplayMedia.Trim(cuts,14,16)};
    InterplayMedia.Export(renderer,job,mxf,false,new TransferControl());InterplayMedia.Export(renderer,job,mp4,true,new TransferControl());
    check(Math.Abs(renderer.Source(mxf,new TransferControl()).Seconds-2)<.1&&Math.Abs(renderer.Source(mp4,new TransferControl()).Seconds-2)<.15&&!File.Exists(mxf+".part"),"exportação em MXF e MP4");
    check(InterplayMedia.Free(root,"corte",".mxf").EndsWith("corte (2).mxf"),"nome livre na exportação");
    check(Throws<FileNotFoundException>(delegate{InterplayMedia.Load(new ResolvedorDeFontes(source).Resolver(clip),"x",delegate(string p){return Path.Combine(root,"nada.mxf");},renderer,new TransferControl(),warnings);},"Caminhos"),"ISIS não montada tem aviso claro");
    using(PreviewPlayer player=new PreviewPlayer(tool,false)){player.Load(new RenderJob{Profile=PublishFiles.DefaultProfile(),VideoId="PREVIA",Inputs=cuts},false);check(player.Still(20)!=null,"quadro da sequence");}

    List<string> lines=InterplayMedia.Contracts("localhost:21231",root,new TransferControl());check(lines.Count==4&&File.Exists(Path.Combine(root,"Transfer.wsdl"))&&lines[3].Contains("indisponível"),"coleta dos contratos");

    // A machine without the Web Services, first alone and then as a pair.
    InterplayServer wrong=new InterplayServer{Name="E",Host="localhost:21233"};HttpListener bare=new HttpListener();bare.Prefixes.Add("http://localhost:21233/");bare.Start();new Thread(delegate(){try{while(true){HttpListenerContext c=bare.GetContext();c.Response.StatusCode=404;c.Response.Close();}}catch(Exception){}}){IsBackground=true}.Start();
    Exception missing=null;try{InterplayClient.Entrar(new TransporteHttp(wrong.Host),new Credenciais("teste","teste"),null);}catch(ConexaoException e){missing=e;}bare.Close();
    check(missing!=null&&missing.Message.Contains("localhost:21233")&&missing.Message.Contains("404")&&missing.Message.Contains("Web Services"),"404 diz qual máquina não tem o Web Services");
    string isis=Path.Combine(root,"ISIS B");Directory.CreateDirectory(isis);IsisRecord r=new IsisRecord{Name=clip.Nome,SourceUri=clip.Uri,Target=IsisTransfer.Target(isis,"MMCENTRAL"),Bin=target.Caminho("Projects/Jornalismo/Brutos")};
    IsisTransfer transfer=new IsisTransfer(new TransferControl(),null);r.Files=IsisTransfer.Files(source,clip,path,new TransferControl());transfer.Copy(r);
    check(r.Files.Count==5&&Directory.GetFiles(r.Target).Length==5&&to.CheckIns==0,"mídia copiada antes do check-in");
    transfer.Register(r,source,target);check(to.CheckIns==1&&from.CheckIns==0&&to.Into==r.Bin&&Convert.ToBase64String(to.Received)==Convert.ToBase64String(from.Aaf)&&r.Stage=="Check-in feito","AAF da origem registrado no destino sem mudança");
    check(transfer.Online(r,target,5)&&r.Stage=="Online no destino","mídia conferida online");
    to.Drop=true;bool uncertain=false;try{transfer.Register(r,source,target);}catch(ResultadoIncertoException){uncertain=true;}
    check(uncertain&&to.CheckIns==2&&Directory.GetFiles(r.Target).Length==5&&r.Stage=="Check-in sem confirmação","resposta perdida: não repete nem apaga");
    foreach(string x in new string[]{".xml",".aaf"})File.Delete(Path.Combine(IsisTransfer.DirectoryPath,r.Id+x));
   }
   Console.WriteLine("Interplay: aprovado");return 0;
  }finally{Directory.Delete(root,true);}
 }
}
