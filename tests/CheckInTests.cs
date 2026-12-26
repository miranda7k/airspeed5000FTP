using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;
using AirSpeed;
using MmIe.Core;
using MmIe.Core.Ingest;
using MmIe.Core.Interplay;

// Check-in of an ordinary video: AAF, identifiers, conversion and the fake Interplay. Nothing here touches a real system.
static class CheckInTests {
 static bool Throws<T>(Action a,string part) where T:Exception{try{a();}catch(T e){if(!e.Message.Contains(part))Console.Error.WriteLine("mensagem: "+e.Message);return e.Message.Contains(part);}return false;}
 static AafClip Sample(int sounds){
  AafClip c=new AafClip{Name="Á teste \"1\"",Start=107892,Drop=true};for(int i=0;i<=sounds;i++){byte[] id=AafWriter.Hex("060a2b340101010501010d001300000000000000000000000000000000000001");id[20]=(byte)(i+1);c.Tracks.Add(new AafTrack{Video=i==0,Umid=id,Length=i==0?120:192192,Locator="file://isis/ws/Avid%20MediaFiles/MXF/MM/x"+i+".mxf"});}return c;
 }
 public static void Run(Action<bool,string> check){
  long f;bool d;Func<string,double,string> start=delegate(string t,double rate){return NativeCheckIn.Start(new SourceMedia{Timecode=t,Rate=rate},out f,out d);};
  check(start("01:00:00;00",29.97)=="01:00:00;00"&&start("10:11:12;58",59.94)=="10:11:12;29"&&start("10:11:12:24",25)=="10:11:12:28"&&start("10:11:12:23",23.976)=="10:11:12:28"&&start("23:59:59:49",50)=="23:59:59:29","timecode da câmera no ritmo da emissora");
  check(NativeCheckIn.Start(new SourceMedia{Timecode="01:00:00;00",Rate=29.97},out f,out d)=="01:00:00;00"&&f==107892&&d&&start("",30)=="00:00:00;00"&&start("99:99",30)=="00:00:00;00"&&start("00:01:00;04",59.94)=="00:01:00;02","quadro inicial e timecode ausente");
  string stem=NativeCheckIn.Stem(" Gravação: João/1.º ","0123456789abcdef");check(stem=="Gravacao_Joao_1_0123456789AB"&&NativeCheckIn.Stem("日本","0123456789abcdef")=="CLIPE_0123456789AB"&&NativeCheckIn.Stem(new string('x',200),"0123456789abcdef").Length==61,"nome de arquivo da mídia: "+stem);
  check(NativeCheckIn.CleanName(" a\r\n\tb ")=="a b"&&Throws<ArgumentException>(delegate{NativeCheckIn.Record(new CheckInClip{Path="x.mp4",Name=" "},"t","s","b");},"nome"),"nome do clipe");
  string g="00112233445566778899aabbccddeeff";
  check(NativeCheckIn.SameMob("060a2b340101010501010f2013-000000-0011223344556677-8899aabbccddeeff",g)&&NativeCheckIn.SameMob("interplay://W?mobid=060a2b340101010501010f2013-000000-8899aabbccddeeff-001122334455-6677",g)&&!NativeCheckIn.SameMob("060a2b340101010501010f2013-000000-0011223344556677-8899aabbccddeefe",g)&&!NativeCheckIn.SameMob(null,g)&&!NativeCheckIn.SameMob("",g),"identificador do clipe reconhecido nas duas ordens");
  if(Path.DirectorySeparatorChar=='\\')check(NativeCheckIn.Locator("\\\\isis\\Jornal ção\\Avid MediaFiles\\a.mxf")=="file://isis/Jornal%20%C3%A7%C3%A3o/Avid%20MediaFiles/a.mxf"&&NativeCheckIn.Network("C:\\x\\a.mxf")=="C:\\x\\a.mxf","localização da mídia no AAF");
  OutputProfile other=PublishFiles.DefaultProfile();NativeCheckIn.Suitable(other);other.Bitrate=35000000;check(Throws<InvalidOperationException>(delegate{NativeCheckIn.Suitable(other);},"XDCAM"),"outro formato de saída é recusado");

  string root=Path.Combine(Path.GetTempPath(),"aaf-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   foreach(int n in new int[]{0,1,4,16}){
    string p=Path.Combine(root,n+".aaf");AafWriter.Save(Sample(n),p);check(CheckInAaf.Preparar(p).Length==64,"AAF com "+n+" áudios");Klv.Open(p,n+3,check);
    if(n==1)check(Throws<IOException>(delegate{AafWriter.Save(Sample(1),p);},""),"AAF existente não é substituído");
   }
   AafClip bad=Sample(2);bad.Tracks[2].Umid=bad.Tracks[1].Umid;check(Throws<ArgumentException>(delegate{AafWriter.Save(bad,Path.Combine(root,"b.aaf"));},"repetido"),"identificador repetido recusado");
   bad=Sample(2);bad.Tracks[2].Length-=48000;check(Throws<ArgumentException>(delegate{AafWriter.Save(bad,Path.Combine(root,"b.aaf"));},"durações"),"trilhas de tamanhos diferentes recusadas");
   bad=Sample(17);check(Throws<ArgumentException>(delegate{AafWriter.Save(bad,Path.Combine(root,"b.aaf"));},"16"),"mais de 16 áudios recusado");
   byte[] media=File.ReadAllBytes(Path.Combine(root,"1.aaf"));media[25+64+8]=0x0d;string mxf=Path.Combine(root,"m.aaf");File.WriteAllBytes(mxf,media);check(Throws<InvalidOperationException>(delegate{CheckInAaf.Preparar(mxf);},"assinatura"),"MXF com nome de AAF é recusado");
   byte[] old=new byte[600];AafWriter.Hex("d0cf11e0a1b11ae1").CopyTo(old,0);File.WriteAllBytes(mxf,old);check(CheckInAaf.Preparar(mxf).Length==64,"AAF em arquivo composto continua aceito");
   string p2=Path.Combine(root,"CONTENTS","VIDEO"),audio=Path.Combine(root,"CONTENTS","AUDIO");Directory.CreateDirectory(p2);Directory.CreateDirectory(audio);foreach(string x in new string[]{"0001AB01.MXF","0001AB00.MXF","0001AC00.MXF","0001AB00.XML"})File.WriteAllText(Path.Combine(audio,x),"");
   List<string> sounds=NativeCheckIn.P2Sounds(Path.Combine(p2,"0001AB.MXF"));check(sounds.Count==2&&sounds[0].EndsWith("0001AB00.MXF")&&NativeCheckIn.P2Sounds(Path.Combine(root,"0001AB.MXF")).Count==0,"áudios separados do P2");
   Streams(root,check);
   IngestPreset kind=new IngestPreset{Server="J",Bin="interplay://WG/Projects/Jornal%20Hoje/"};check(IngestPreset.Clean(" a \t b ")=="a b"&&IngestPreset.Clean(new string('x',90)).Length==60&&Throws<ArgumentException>(delegate{IngestPreset.Clean(" ");},"nome")&&kind.Place=="Projects/Jornal Hoje"&&kind.ChecksIn&&!kind.Copies&&!new IngestPreset().ChecksIn,"preset: nome e pasta");
   IngestSettings all=new IngestSettings();all.Presets.Add(kind);kind.Name="Externa";kind.Destinations.Add("D:\\A");XmlSerializer x2=new XmlSerializer(typeof(IngestSettings));StringWriter w2=new StringWriter();x2.Serialize(w2,all);IngestSettings back=(IngestSettings)x2.Deserialize(new StringReader(w2.ToString()));
   check(back.Find("EXTERNA").Bin==kind.Bin&&back.Find("EXTERNA").Destinations.Count==1&&((IngestSettings)x2.Deserialize(new StringReader("<IngestSettings><Camera>FX6</Camera></IngestSettings>"))).Presets.Count==0,"presets gravados e configuração antiga aceita");
  }finally{Directory.Delete(root,true);}
 }
 // One frame of a made-up MPEG-2 stream. `head`: 1 sequence, 2 open group, 3 closed group.
 static void Frame(List<byte> b,int head,int reference,int type){
  if(head>0){b.AddRange(new byte[]{0,0,1,0xb3,1,2,3});b.AddRange(new byte[]{0,0,1,0xb8,0,8,0,(byte)(head==3?0x40:0)});}
  b.AddRange(new byte[]{0,0,1,0,(byte)(reference>>2),(byte)(reference<<6|type<<3),0,0});b.AddRange(new byte[]{0,0,1,1,9,9,9});
 }
 static void Streams(string root,Action<bool,string> check){
  // Closed group I P B B, then an open one whose first B frames still need the group before.
  List<byte> b=new List<byte>();Frame(b,3,0,1);Frame(b,0,3,2);Frame(b,0,1,3);Frame(b,0,2,3);int second=b.Count;Frame(b,2,2,1);Frame(b,0,0,3);Frame(b,0,1,3);b.AddRange(new byte[]{0,0,1,0xb7});byte[] all=b.ToArray();
  foreach(int step in new int[]{1,3,all.Length}){
   AvidMxf.PictureIndex p=new AvidMxf.PictureIndex();for(int i=0;i<all.Length;i+=step){byte[] part=new byte[Math.Min(step,all.Length-i)];Buffer.BlockCopy(all,i,part,0,part.Length);p.Add(part,part.Length);}
   byte[] e=p.Entries(all.Length);string got="";for(int i=0;i<e.Length;i+=22)got+=(sbyte)e[i]+","+(sbyte)e[i+1]+","+e[i+2].ToString("x2")+" ";
   check(p.Count==7&&p.At[4]==second&&got=="0,0,c0 2,-2,20 2,-4,30 -4,-6,30 2,0,c0 2,-10,30 -4,-12,30 0,0,80 ","índice dos quadros em blocos de "+step+": "+got);
  }
  AafClip c=Sample(1);string essence=Path.Combine(root,"v.m2v"),o=Path.Combine(root,"v.mxf");File.WriteAllBytes(essence,all);
  check(Throws<InvalidDataException>(delegate{AvidMxf.Write(c,0,essence,o,new TransferControl());},"7 quadros"),"mídia mais curta que o clipe é recusada");File.Delete(o);
  c.Tracks[0].Length=7;c.Tracks[1].Length=11211;AvidMxf.Write(c,0,essence,o,new TransferControl());check(Throws<IOException>(delegate{AvidMxf.Write(c,0,essence,o,new TransferControl());},""),"MXF existente não é substituído");
 }
 // Reads the AAF back without the writer: every object where the directory says, every reference with an owner.
 static class Klv {
  static long N(byte[] b,int at,int n){long v=0;for(int i=0;i<n;i++)v=v<<8|b[at+i];return v;}
  static string H(byte[] b,int at,int n){return BitConverter.ToString(b,at,n).Replace("-","").ToLowerInvariant();}
  public static void Open(string path,int mobs,Action<bool,string> check){
   byte[] b=File.ReadAllBytes(path);Dictionary<string,int> at=new Dictionary<string,int>();List<string> strong=new List<string>();Dictionary<string,int> kinds=new Dictionary<string,int>();
   int directory=-1,entries=0,footer=-1,said=-1,o=0,last=0;string root=null;bool places=true;
   while(o<b.Length){
    string key=H(b,o,16);int size=(int)N(b,o+17,8),v=o+25;last=o;if(b[o+16]!=0x88||v+size>b.Length)throw new Exception("KLV inválido em "+o);
    if(key=="8053080036210804b3b398a51c9011d4"){root=H(b,v+4,16);said=(int)N(b,v+40,8);at[root]=o;strong.Add(H(b,v+size-36,16));strong.Add(H(b,v+size-16,16));}
    else if(key.StartsWith("060e2b34025301010d010101")){
     string kind=key.Substring(24,6);int n;kinds.TryGetValue(kind,out n);kinds[kind]=n+1;string id=H(b,v+4,16);if(at.ContainsKey(id))throw new Exception("identificador repetido");at[id]=o;int q=v;
     while(q<v+size){int tag=(int)N(b,q,2),l=(int)N(b,q+2,2);q+=4;
      if(tag==0x3b03||tag==0x3b04||tag==0x4701||tag==0x4803)strong.Add(H(b,q,16));
      else if(tag==0x3b06||tag==0x1901||tag==0x4403||tag==0x1001||tag==0x2f01||tag==0xfffc||tag==0xfff8||tag==0x2603||tag==0x2604||tag==0x2605||tag==0x2607){int count=(int)N(b,q,4);if(l!=8+16*count)throw new Exception("lista");for(int i=0;i<count;i++)strong.Add(H(b,q+8+16*i,16));}
      q+=l;}
     if(q!=v+size)throw new Exception("propriedades");
    }
    else if(key=="9613b38a87348746f10296f056e04d2a"){directory=o;entries=(int)N(b,v,8);for(int i=0;i<entries;i++){int e=v+9+25*i,where;if(!at.TryGetValue(H(b,e,16),out where)||where!=N(b,e+16,8))places=false;}}
    else if(key=="060e2b34020501010d01020101040400")footer=o;
    o=v+size;
   }
   check(o==b.Length&&directory==said&&places&&entries==at.Count,"AAF em KLV: diretório confere com "+entries+" objetos");
   check(footer==N(b,25+24,8)&&footer-256==N(b,25+32,8)&&N(b,last+25+16,8)==footer&&N(b,b.Length-4,4)==b.Length-last,"AAF em KLV: partições");
   check(strong.TrueForAll(at.ContainsKey)&&kinds["010136"]==1&&kinds["010137"]==mobs-1,"AAF em KLV: "+strong.Count+" referências resolvidas");
  }
 }
 static void Make(string tool,string args){string error;System.Diagnostics.ProcessStartInfo i=new System.Diagnostics.ProcessStartInfo(tool,"-v error -y "+args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};using(System.Diagnostics.Process p=System.Diagnostics.Process.Start(i)){error=p.StandardError.ReadToEnd();p.WaitForExit();if(p.ExitCode!=0)throw new Exception(error);}}
 static int Count(byte[] all,byte[] what){int n=0;for(int i=0;i+what.Length<=all.Length;i++){int k=0;while(k<what.Length&&all[i+k]==what[k])k++;if(k==what.Length)n++;}return n;}
 // checkin <ffmpeg> [folder that keeps the AAF and the media for an outside reader]
 public static int Media(string tool,string keep,Action<bool,string> check){
  string root=Path.Combine(Path.GetTempPath(),"checkin-"+Guid.NewGuid().ToString("N")),isis=Path.Combine(root,"ISIS");Directory.CreateDirectory(isis);List<string> records=new List<string>();
  NativeCheckIn.IndexerDelay=0;
  int folders=Directory.GetDirectories(Path.GetTempPath(),"airspeed-*").Length;
  try{
   string phone=Path.Combine(root,"IMG_0001 ção.mov"),camera=Path.Combine(root,"C0001.MXF"),mute=Path.Combine(root,"mudo.mp4"),hd=Path.Combine(root,"XD.mxf");
   // Portrait, variable rate and AAC, as a phone records it.
   Make(tool,"-f lavfi -i testsrc2=s=360x640:r=60 -f lavfi -i sine=frequency=700:sample_rate=44100 -t 3.3 -vf \"select='not(eq(mod(n\\,7)\\,3))'\" -vsync vfr -c:v libx264 -preset ultrafast -c:a aac -ac 2 \""+phone+"\"");
   // Four mono sounds, each with its tone, 59.94p with a drop-frame start.
   Make(tool,"-f lavfi -i testsrc2=s=640x360:r=60000/1001 -f lavfi -i sine=frequency=440:sample_rate=48000 -f lavfi -i sine=frequency=880:sample_rate=48000 -f lavfi -i sine=frequency=1320:sample_rate=48000 -f lavfi -i sine=frequency=1760:sample_rate=48000 -map 0:v -map 1 -map 2 -map 3 -map 4 -t 2 -c:v mpeg2video -pix_fmt yuv420p -b:v 8M -c:a pcm_s16le -timecode \"10:20:30;10\" -f mxf \""+camera+"\"");
   Make(tool,"-f lavfi -i testsrc2=s=640x360:r=25 -t 1 -c:v libx264 -preset ultrafast -timecode 09:08:07:12 \""+mute+"\"");
   Make(tool,"-f lavfi -i testsrc2=s=1920x1080:r=60000/1001 -f lavfi -i sine=sample_rate=48000 -t 2.002 -vf \"tinterlace=interleave_top,setfield=tff\" -c:v mpeg2video -pix_fmt yuv422p -flags +ildct+ilme+cgop -top 1 -b:v 50M -minrate 50M -maxrate 50M -bufsize 17825792 -g 15 -bf 2 -sc_threshold 1000000000 -c:a pcm_s24le -ac 2 -timecode \"01:00:00;00\" -f mxf \""+hd+"\"");
   FfmpegRenderer renderer=new FfmpegRenderer(tool);OutputProfile profile=PublishFiles.DefaultProfile();
   using(FakeInterplayServer server=new FakeInterplayServer(21234){Sounds=NativeCheckIn.Sounds}){
    InterplayClient client=InterplayClient.Entrar(new TransporteHttp("localhost:21234"),new Credenciais("teste","teste"),new Diagnostico(Path.Combine(root,"diag.txt")));string target=IsisTransfer.Target(isis,"MMCENTRAL"),bin=client.Caminho("Projects/Jornalismo/Brutos");
    Func<string,string,string,IsisRecord> record=delegate(string path,string name,string mos){IsisRecord r=NativeCheckIn.Record(new CheckInClip{Path=path,Name=name,Mos=mos},target,"E",bin);records.Add(r.Id);return r;};
    Func<TransferControl,NativeCheckIn> engine=delegate(TransferControl t){return new NativeCheckIn(renderer,profile,t,null);};
    // Cancelled during the conversion and refused before it: nothing at the ISIS, nothing sent.
    TransferControl stop=new TransferControl();stop.Progress=delegate(long d,long t){if(d>t/2)stop.Cancelled=true;};bool cancelled=false;try{engine(stop).Run(record(phone,"x",""),client,2);}catch(OperationCanceledException){cancelled=true;}
    check(cancelled&&!Directory.Exists(target)&&!Directory.Exists(Path.Combine(target,"Creating"))&&server.CheckIns==0,"cancelar na conversão não grava na ISIS");
    IsisRecord wrong=record(phone,"x","");wrong.Bin="interplay://Outro/Projects";check(Throws<InvalidOperationException>(delegate{engine(new TransferControl()).Run(wrong,client,2);},"workgroup")&&!Directory.Exists(target)&&server.CheckIns==0,"pasta de outro Interplay recusada antes de converter");

    IsisRecord seen=null;string[] paths={phone,camera,mute,hd};int[] sounds={2,4,0,2};string[] clocks={"00:00:00;00","10:20:30;05","09:08:07:14","01:00:00;00"};
    for(int i=0;i<paths.Length;i++){
     byte[] original=File.ReadAllBytes(paths[i]);IsisRecord r=record(paths[i],"Clipe Á "+i,i==1?"MOS&787879":"");long top=0,all=0;bool back=false;TransferControl go=new TransferControl{Progress=delegate(long d,long t){if(d*1000/t<top*1000/Math.Max(1,all))back=true;top=d;all=t;}};
     engine(go).Run(r,client,10);string name=Path.GetFileName(paths[i]);
     check(r.Stage=="Online no destino"&&r.Files.Count==NativeCheckIn.Sounds+1&&r.Sound==(new string[]{"A3 a A8 em silêncio","A5 a A8 em silêncio","sem áudio: 8 trilhas em silêncio","A3 a A8 em silêncio"})[i]&&server.CheckIns==i+1&&server.Into==bin,name+": registrado com "+sounds[i]+" áudios • "+r.Stage+" "+r.Detail+" "+r.Sound);
     check(!back&&top>=all*98/100,name+": progresso só avança");
     check(server.Still!=null&&server.Still.Length>1500&&server.Still[0]==0xff&&server.Still[1]==0xd8&&r.Headframe=="",name+": headframe enviado depois do check-in "+r.Headframe);server.Still=null;
     seen=r;check(Convert.ToBase64String(server.Received)==Convert.ToBase64String(File.ReadAllBytes(r.Aaf)),name+": AAF recebido inteiro");
     check(Convert.ToBase64String(File.ReadAllBytes(paths[i]))==Convert.ToBase64String(original),name+": original intacto");
     check(server.Attributes==(i==1?"Video ID=MOS&787879":""),name+": MOS enviado só quando preenchido");
     Dictionary<string,bool> ids=new Dictionary<string,bool>();
     foreach(IsisFile f in r.Files){
      string p=Path.Combine(target,f.Name);XmlDocument x=renderer.Inspect(p,new TransferControl());string id=((XmlElement)x.SelectSingleNode("//stream[@codec_type!='data']//tag[@key='file_package_umid']")).GetAttribute("value");
      ids[id]=true;check(id.StartsWith("0x060A2B340101010101010F0013000000"),f.Name+": identificador");
      // The tape inside the media and the one of the AAF hold the same start.
      long start;bool df;string clock=NativeCheckIn.Start(renderer.Source(paths[i],new TransferControl()),out start,out df);byte[] said=AafWriter.Hex("15030001"+(df?"01":"00")+"15020002001e15010008"+start.ToString("x16")),head=new byte[0x40000];using(FileStream h=File.OpenRead(p))h.Read(head,0,head.Length);
      check(clock==clocks[i]&&Count(head,said)==1&&Count(File.ReadAllBytes(r.Aaf),said)==1,f.Name+": timecode "+clock);
     }
     // What exists is heard, and the rest is only silence, up to the last sample.
     for(int a=1;a<=NativeCheckIn.Sounds;a++){byte[] b=File.ReadAllBytes(Path.Combine(target,r.Files[a].Name));long size=0;for(int k=0;k<8;k++)size=size<<8|b[0x60000-8+k];bool quiet=true;for(long k=0x60000;k<0x60000+size;k++)if(b[k]!=0){quiet=false;break;}check(size>0&&size%3==0&&quiet==(a>sounds[i]),name+": A"+a+(quiet?" em silêncio":" com som"));}
     check(ids.Count==r.Files.Count,name+": um identificador para cada arquivo");
     if(keep!=null){Directory.CreateDirectory(keep);File.Copy(r.Aaf,Path.Combine(keep,i+".aaf"),true);foreach(IsisFile f in r.Files)File.Copy(Path.Combine(target,f.Name),Path.Combine(keep,f.Name),true);}
     if(i==3){
      Func<string,string> hash=delegate(string p){System.Diagnostics.ProcessStartInfo s=new System.Diagnostics.ProcessStartInfo(tool,"-v error -i \""+p+"\" -map 0:v -c copy -f md5 -"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};using(System.Diagnostics.Process q=System.Diagnostics.Process.Start(s)){string t=q.StandardOutput.ReadToEnd();q.WaitForExit();return t;}};
      check(hash(hd)==hash(Path.Combine(target,r.Files[0].Name)),"XDCAM da emissora entra sem recompressão");
     }
     if(i==1){double[] tones={440,880,1320,1760};for(int a=0;a<4;a++){double found=Tone(tool,Path.Combine(target,r.Files[a+1].Name));check(Math.Abs(found-tones[a])<15,"A"+(a+1)+" traz o canal certo: "+found.ToString("0")+" Hz");}}
    }
    // What the Media Indexer reads, in any of the forms that the server may answer.
    IList<string> read=client.WorkspacesIndexados();string far="\\\\isis\\Jornal\\Avid MediaFiles\\MXF\\MM";
    check(read.Count==2&&IsisTransfer.Indexed(far,read)=="o Media Indexer lê o workspace Jornal"&&IsisTransfer.Indexed("\\\\isis\\Outro\\x",read).Contains("não está entre")&&IsisTransfer.Indexed(far,new string[0]).Contains("nenhum")&&IsisTransfer.Indexed("C:\\x",read)=="","workspaces lidos pelo Media Indexer");
    // Offline tracks are named, and so are the ones that the Interplay does not know.
    IsisTransfer ask=new IsisTransfer(new TransferControl(),null);server.Offline="V1 A3";check(!ask.Online(seen,client,1)&&seen.Detail=="7 de 9 arquivos online • offline: V1 A3","trilhas offline com o status do Interplay: "+seen.Detail);
    server.Offline="";server.Sounds=6;check(!ask.Online(seen,client,1)&&seen.Detail.EndsWith("só conhece 7 das 9 trilhas"),"trilhas que o Interplay não conhece: "+seen.Detail);
    server.Sounds=NativeCheckIn.Sounds;
    int media=Directory.GetFiles(target).Length,sent=server.CheckIns;
    // The server says no: explained, kept, and sent again only when asked.
    server.Refuse="OTHER ERROR";IsisRecord no=record(hd,"Recusado","");check(Throws<InterplayException>(delegate{engine(new TransferControl()).Run(no,client,2);},"detalhe do servidor")&&no.Stage==IsisTransfer.Refused&&no.Detail.Contains("OTHER ERROR")&&NativeCheckIn.CanRepeat(no)&&!NativeCheckIn.CanVerify(no),"recusa explica o motivo");
    check(server.CheckIns==sent+1&&Directory.GetFiles(target).Length==media+NativeCheckIn.Sounds+1,"recusa não repete nem apaga");
    server.NoStill=true;
    server.Refuse=null;engine(new TransferControl()).Register(no,client,5);check(no.Stage=="Online no destino"&&!no.Detail.Contains("recusou")&&server.CheckIns==sent+2&&Directory.GetFiles(target).Length==media+NativeCheckIn.Sounds+1&&!NativeCheckIn.CanRepeat(no),"repetir aproveita a mídia já copiada");check(no.Headframe.StartsWith("sem headframe"),"headframe recusado não desfaz o check-in: "+no.Headframe);server.NoStill=false;
    // The server cannot read the AAF: an old one is made again from the media at the destination, and then it goes by the other way.
    server.Unreadable="em anexo";IsisRecord blank=record(camera,"Ilegível","");try{engine(new TransferControl()).Run(blank,client,2);}catch(InterplayException){}string first=blank.Aaf;media=Directory.GetFiles(target).Length;sent=server.CheckIns;
    check(blank.Stage==IsisTransfer.Refused&&blank.Detail.Contains("AAF 6 em anexo")&&blank.Form==AafWriter.Form,"recusa diz como o AAF foi enviado: "+blank.Detail);
    try{engine(new TransferControl()).Register(blank,client,2);}catch(InterplayException){}string again=blank.Aaf;
    check(again==first&&blank.Inline&&server.Inside&&Directory.GetFiles(target).Length==media,"repetir usa o outro modo de envio sem nova cópia");
    // Media of an older version stays offline at the Interplay: it is never sent again.
    blank.Form=AafWriter.Form-1;check(NativeCheckIn.Old(blank)&&!NativeCheckIn.CanRepeat(blank),"mídia de versão anterior pede novo check-in");blank.Form=AafWriter.Form;
    if(keep!=null){File.Copy(again,Path.Combine(keep,"9.aaf"),true);foreach(IsisFile f in blank.Files)File.Copy(Path.Combine(target,f.Name),Path.Combine(keep,f.Name),true);}
    engine(new TransferControl()).Register(blank,client,5);check(server.Inside&&blank.Stage=="Online no destino"&&server.CheckIns==sent+2&&Convert.ToBase64String(server.Received)==Convert.ToBase64String(File.ReadAllBytes(again)),"depois da recusa o AAF vai inteiro no corpo da mensagem");server.Unreadable=null;sent=server.CheckIns;
    // The answer is lost: never sent again, only looked for.
    server.Drop=true;IsisRecord lost=record(hd,"Perdido","");bool uncertain=false;try{engine(new TransferControl()).Run(lost,client,2);}catch(ResultadoIncertoException){uncertain=true;}server.Drop=false;
    check(uncertain&&server.CheckIns==sent+1&&lost.Stage==IsisTransfer.Uncertain&&!NativeCheckIn.CanRepeat(lost)&&NativeCheckIn.CanVerify(lost),"resposta perdida não libera novo envio");
    check(!engine(new TransferControl()).Check(lost,client,2)&&lost.Detail.Contains("não aparece")&&server.CheckIns==sent+1,"verificar só consulta");
    lost.Name=FakeInterplay.Named(client,"VT MATERIA 01").Nome;lost.Bin=client.Caminho("Projects/Jornalismo");check(!engine(new TransferControl()).Check(lost,client,2)&&lost.Detail.Contains("com este nome")&&lost.RemoteUri=="","nome igual não é tomado como certeza");
    // Reads while it writes: the same bytes, and a problem on either side stops the copy.
    byte[] big=new byte[5*DiskReader.Block+12345];new Random(7).NextBytes(big);MemoryStream copy=new MemoryStream();XxHash64 sum=new XxHash64(),whole=new XxHash64();whole.Add(big,0,big.Length);long steps=0;
    check(IsisTransfer.Pipe(new MemoryStream(big),copy,sum,delegate(long n){steps=n;})==big.Length&&steps==big.Length&&sum.Hex==whole.Hex&&Convert.ToBase64String(copy.ToArray())==Convert.ToBase64String(big),"cópia lendo e gravando ao mesmo tempo");
    check(Throws<IOException>(delegate{IsisTransfer.Pipe(new Slow{Break=true,Left=9},new MemoryStream(),new XxHash64(),delegate{});},"rede")&&Throws<OperationCanceledException>(delegate{IsisTransfer.Pipe(new MemoryStream(big),new MemoryStream(),new XxHash64(),delegate(long n){throw new OperationCanceledException("parar");});},"parar"),"falha de leitura e cancelamento param a cópia");
    System.Diagnostics.Stopwatch meter=System.Diagnostics.Stopwatch.StartNew();IsisTransfer.Pipe(new Slow{Left=25},new Slow(),new XxHash64(),delegate{});double both=meter.Elapsed.TotalSeconds;meter=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<51;i++)System.Threading.Thread.Sleep(20);double turns=meter.Elapsed.TotalSeconds;check(both<turns*.8,"25 MB com atraso em cada lado: "+both.ToString("0.00")+" s em vez de "+turns.ToString("0.00")+" s");
    // Six at the same time: one is cancelled and one is not a video. The others do not notice, and each one is sent once.
    string broken=Path.Combine(root,"ruim.mp4");File.WriteAllText(broken,"isto não é vídeo");sent=server.CheckIns;media=Directory.GetFiles(target).Length;FfmpegRenderer.Processes.Most=0;
    string[] many={phone,broken,camera,phone,mute,hd};IsisRecord[] group=new IsisRecord[many.Length];Exception[] ends=new Exception[many.Length];int copied=0;List<System.Threading.Thread> threads=new List<System.Threading.Thread>();
    for(int i=0;i<many.Length;i++){
     int at=i;group[i]=record(many[i],"Junto "+i,"");TransferControl t=new TransferControl();if(i==3)t.Progress=delegate(long d,long x){if(d>x/3)t.Cancelled=true;};
     NativeCheckIn one=new NativeCheckIn(new FfmpegRenderer(tool),profile,t,null){Copied=delegate{System.Threading.Interlocked.Increment(ref copied);}};
     System.Threading.Thread w=new System.Threading.Thread(delegate(){try{one.Run(group[at],client,20);}catch(Exception e){ends[at]=e;}});threads.Add(w);w.Start();
    }
    foreach(System.Threading.Thread w in threads)w.Join();
    foreach(int i in new int[]{0,2,4,5})check(ends[i]==null&&group[i].Stage=="Online no destino"&&group[i].RemoteUri!="","juntos: clipe "+i+" "+group[i].Stage+" "+ends[i]);
    check(ends[1]!=null&&!(ends[1] is OperationCanceledException)&&ends[3] is OperationCanceledException&&group[1].RemoteUri==""&&group[3].RemoteUri=="","juntos: o defeituoso e o cancelado param sozinhos: "+(ends[1]==null?"":ends[1].Message));
    check(copied==4&&server.CheckIns==sent+4&&Directory.GetFiles(target).Length==media+4*(NativeCheckIn.Sounds+1),"juntos: cada clipe enviado uma vez");
    int most=Math.Max(1,Math.Min(16,(Environment.ProcessorCount*3+3)/4));check(FfmpegRenderer.Processes.Most<=most,"juntos: até "+most+" conversões, usadas "+FfmpegRenderer.Processes.Most);
    string text=File.ReadAllText(Path.Combine(root,"diag.txt"))+File.ReadAllText(Path.Combine(IsisTransfer.DirectoryPath,no.Id+".xml"));check(!text.Contains("Password")&&!text.Contains(">teste<"),"sem credenciais nos registros");
   }
   check(Directory.GetFiles(Path.Combine(isis,"Avid MediaFiles","MXF","MMCENTRAL","Creating")).Length==0,"nada fica na pasta Creating");
   check(Directory.GetDirectories(Path.GetTempPath(),"airspeed-*").Length==folders,"nenhuma pasta temporária esquecida");
   Console.WriteLine("Check-in: aprovado");return 0;
  }finally{Directory.Delete(root,true);foreach(string id in records)foreach(string x in new string[]{".xml",".aaf"})File.Delete(Path.Combine(IsisTransfer.DirectoryPath,id+x));}
 }
 // A network that takes 20 ms for each block.
 sealed class Slow:Stream {
  public int Left;public bool Break;
  public override int Read(byte[] b,int o,int n){System.Threading.Thread.Sleep(20);if(Left--<=0){if(Break)throw new IOException("a rede caiu");return 0;}return n;}
  public override void Write(byte[] b,int o,int n){System.Threading.Thread.Sleep(20);}
  public override bool CanRead{get{return true;}}public override bool CanWrite{get{return true;}}public override bool CanSeek{get{return false;}}public override long Length{get{return 0;}}public override long Position{get{return 0;}set{}}public override void Flush(){}public override long Seek(long a,SeekOrigin b){return 0;}public override void SetLength(long v){}
 }
 // Frequency by zero crossings of the first second.
 static double Tone(string tool,string path){
  string raw=path+".s16";Make(tool,"-i \""+path+"\" -t 1 -f s16le \""+raw+"\"");byte[] b=File.ReadAllBytes(raw);File.Delete(raw);int n=0;for(int i=2;i+1<b.Length;i+=2)if(BitConverter.ToInt16(b,i-2)<0&&BitConverter.ToInt16(b,i)>=0)n++;return n*48000.0/(b.Length/2);
 }
}
