using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Xml;
using AirSpeed;
using MmIe.Core;
using MmIe.Core.Ingest;
using MmIe.Core.Interplay;

// Check-in of an ordinary video: AAF, identifiers, conversion and the fake Interplay. Nothing here touches a real system.
static class CheckInTests {
 static bool Throws<T>(Action a,string part) where T:Exception{try{a();}catch(T e){if(!e.Message.Contains(part))Console.Error.WriteLine("mensagem: "+e.Message);return e.Message.Contains(part);}return false;}
 static AafClip Sample(int sounds){
  AafClip c=new AafClip{Name="Á teste \"1\"",Start=107892,Drop=true,Origin="file:///C:/v/C0001.MP4"};for(int i=0;i<=sounds;i++){byte[] id=AafWriter.Hex("060a2b340101010501010d001300000000000000000000000000000000000001");id[20]=(byte)(i+1);c.Tracks.Add(new AafTrack{Video=i==0,Umid=id,Length=i==0?120:192192,Locator="file://isis/ws/Avid%20MediaFiles/MXF/MM/x"+i+".mxf"});}return c;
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
    string p=Path.Combine(root,n+".aaf");AafWriter.Save(Sample(n),p);check(CheckInAaf.Preparar(p).Length==64,"AAF com "+n+" áudios");Storage.Open(p,n+3,check);
    if(n==1)check(Throws<IOException>(delegate{AafWriter.Save(Sample(1),p);},""),"AAF existente não é substituído");
   }
   AafClip bad=Sample(2);bad.Tracks[2].Umid=bad.Tracks[1].Umid;check(Throws<ArgumentException>(delegate{AafWriter.Save(bad,Path.Combine(root,"b.aaf"));},"repetido"),"identificador repetido recusado");
   bad=Sample(2);bad.Tracks[2].Length-=48000;check(Throws<ArgumentException>(delegate{AafWriter.Save(bad,Path.Combine(root,"b.aaf"));},"durações"),"trilhas de tamanhos diferentes recusadas");
   bad=Sample(17);check(Throws<ArgumentException>(delegate{AafWriter.Save(bad,Path.Combine(root,"b.aaf"));},"16"),"mais de 16 áudios recusado");
   string p2=Path.Combine(root,"CONTENTS","VIDEO"),audio=Path.Combine(root,"CONTENTS","AUDIO");Directory.CreateDirectory(p2);Directory.CreateDirectory(audio);foreach(string x in new string[]{"0001AB01.MXF","0001AB00.MXF","0001AC00.MXF","0001AB00.XML"})File.WriteAllText(Path.Combine(audio,x),"");
   List<string> sounds=NativeCheckIn.P2Sounds(Path.Combine(p2,"0001AB.MXF"));check(sounds.Count==2&&sounds[0].EndsWith("0001AB00.MXF")&&NativeCheckIn.P2Sounds(Path.Combine(root,"0001AB.MXF")).Count==0,"áudios separados do P2");
  }finally{Directory.Delete(root,true);}
 }
 // The structured storage of Windows itself opens the file: an independent check of the container.
 static class Storage {
  [DllImport("ole32.dll",CharSet=CharSet.Unicode)]static extern int StgOpenStorageEx(string name,int mode,int format,int attributes,IntPtr options,IntPtr security,ref Guid id,[MarshalAs(UnmanagedType.IUnknown)]out object opened);
  [ComImport,Guid("0000000B-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IStorage {
   void CreateStream(string n,int m,int a,int b,out System.Runtime.InteropServices.ComTypes.IStream s);
   void OpenStream([MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr reserved,int mode,int reserved2,out System.Runtime.InteropServices.ComTypes.IStream stream);
   void CreateStorage(string n,int m,int a,int b,out IStorage s);
   void OpenStorage([MarshalAs(UnmanagedType.LPWStr)]string name,IStorage priority,int mode,IntPtr exclude,int reserved,out IStorage storage);
  }
  const int Read=0x10;
  public static void Open(string path,int mobs,Action<bool,string> check){
   if(Path.DirectorySeparatorChar!='\\')return;Guid id=new Guid("0000000B-0000-0000-C000-000000000046");object o;
   int hr=StgOpenStorageEx(path,0x20,5,0,IntPtr.Zero,IntPtr.Zero,ref id,out o);if(hr!=0)throw new Exception("O Windows recusou o AAF: 0x"+hr.ToString("x8"));
   IStorage root=(IStorage)o,header,content,meta;System.Runtime.InteropServices.ComTypes.IStream s;
   root.OpenStorage("MetaDictionary-1",null,Read,IntPtr.Zero,0,out meta);root.OpenStorage("Header-2",null,Read,IntPtr.Zero,0,out header);header.OpenStorage("Content-3b03",null,Read,IntPtr.Zero,0,out content);
   for(int i=0;i<mobs;i++){IStorage mob;content.OpenStorage("Mobs-1901{"+i.ToString("x")+"}",null,Read,IntPtr.Zero,0,out mob);mob.OpenStream("properties",IntPtr.Zero,Read,0,out s);byte[] b=new byte[4];s.Read(b,4,IntPtr.Zero);if(b[0]!=0x4c||b[1]!=0x20)throw new Exception("propriedades");Marshal.ReleaseComObject(s);Marshal.ReleaseComObject(mob);}
   foreach(object x in new object[]{content,header,meta,root})Marshal.ReleaseComObject(x);check(true,"o Windows abre o AAF por dentro");
  }
 }
 static void Make(string tool,string args){string error;System.Diagnostics.ProcessStartInfo i=new System.Diagnostics.ProcessStartInfo(tool,"-v error -y "+args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};using(System.Diagnostics.Process p=System.Diagnostics.Process.Start(i)){error=p.StandardError.ReadToEnd();p.WaitForExit();if(p.ExitCode!=0)throw new Exception(error);}}
 static int Count(byte[] all,byte[] what){int n=0;for(int i=0;i+what.Length<=all.Length;i++){int k=0;while(k<what.Length&&all[i+k]==what[k])k++;if(k==what.Length)n++;}return n;}
 // checkin <ffmpeg> [folder that keeps the AAF and the media for an outside reader]
 public static int Media(string tool,string keep,Action<bool,string> check){
  string root=Path.Combine(Path.GetTempPath(),"checkin-"+Guid.NewGuid().ToString("N")),isis=Path.Combine(root,"ISIS");Directory.CreateDirectory(isis);List<string> records=new List<string>(),extra=new List<string>();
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
   using(FakeInterplayServer server=new FakeInterplayServer(21234)){
    InterplayClient client=InterplayClient.Entrar(new TransporteHttp("localhost:21234"),new Credenciais("teste","teste"),new Diagnostico(Path.Combine(root,"diag.txt")));string target=IsisTransfer.Target(isis,"MMCENTRAL"),bin=client.Caminho("Projects/Jornalismo/Brutos");
    Func<string,string,string,IsisRecord> record=delegate(string path,string name,string mos){IsisRecord r=NativeCheckIn.Record(new CheckInClip{Path=path,Name=name,Mos=mos},target,"E",bin);records.Add(r.Id);return r;};
    Func<TransferControl,NativeCheckIn> engine=delegate(TransferControl t){return new NativeCheckIn(renderer,profile,t,null);};
    // Cancelled during the conversion and refused before it: nothing at the ISIS, nothing sent.
    TransferControl stop=new TransferControl();stop.Progress=delegate(long d,long t){if(d>t/2)stop.Cancelled=true;};bool cancelled=false;try{engine(stop).Run(record(phone,"x",""),client,2);}catch(OperationCanceledException){cancelled=true;}
    check(cancelled&&!Directory.Exists(target)&&server.CheckIns==0,"cancelar na conversão não grava na ISIS");
    IsisRecord wrong=record(phone,"x","");wrong.Bin="interplay://Outro/Projects";check(Throws<InvalidOperationException>(delegate{engine(new TransferControl()).Run(wrong,client,2);},"workgroup")&&!Directory.Exists(target)&&server.CheckIns==0,"pasta de outro Interplay recusada antes de converter");

    string[] paths={phone,camera,mute,hd};int[] sounds={2,4,0,2};string[] clocks={"00:00:00;00","10:20:30;05","09:08:07:14","01:00:00;00"};
    for(int i=0;i<paths.Length;i++){
     byte[] original=File.ReadAllBytes(paths[i]);IsisRecord r=record(paths[i],"Clipe Á "+i,i==1?"MOS&787879":"");long top=0,all=0;bool back=false;TransferControl go=new TransferControl{Progress=delegate(long d,long t){if(d*1000/t<top*1000/Math.Max(1,all))back=true;top=d;all=t;}};
     engine(go).Run(r,client,10);string name=Path.GetFileName(paths[i]);
     check(r.Stage=="Online no destino"&&r.Files.Count==sounds[i]+1&&server.CheckIns==i+1&&server.Into==bin,name+": registrado com "+sounds[i]+" áudios • "+r.Stage+" "+r.Detail+" "+r.Sound);
     check(!back&&top>=all*98/100,name+": progresso só avança");
     check(Convert.ToBase64String(server.Received)==Convert.ToBase64String(File.ReadAllBytes(r.Aaf)),name+": AAF recebido inteiro");
     check(Convert.ToBase64String(File.ReadAllBytes(paths[i]))==Convert.ToBase64String(original),name+": original intacto");
     check(server.Attributes==(i==1?"Video ID=MOS&787879":""),name+": MOS enviado só quando preenchido");
     Dictionary<string,bool> ids=new Dictionary<string,bool>();
     foreach(IsisFile f in r.Files){
      string p=Path.Combine(target,f.Name);XmlDocument x=renderer.Inspect(p,new TransferControl());string id=((XmlElement)x.SelectSingleNode("//stream//tag[@key='file_package_umid']")).GetAttribute("value"),clock=((XmlElement)x.SelectSingleNode("//tag[@key='timecode']")).GetAttribute("value");
      ids[id]=true;byte[] raw=File.ReadAllBytes(p);check(clock==clocks[i],f.Name+": timecode "+clock);
      // FFmpeg's own identifiers always carry this constant.
      byte[] old=AafWriter.Hex("52947134");int prefix=Count(raw,AafWriter.Hex("060a2b340101010501010d0013")),same=Count(raw,AafWriter.Hex(id.Substring(28,36)));check(prefix==same&&prefix>=4,f.Name+": identificador trocado em todos os lugares ("+same+" de "+prefix+")");
      if(prefix>0&&id.IndexOf("52947134",StringComparison.Ordinal)>=0)throw new Exception("identificador do FFmpeg");
     }
     check(ids.Count==r.Files.Count,name+": um identificador para cada arquivo");
     if(keep!=null){Directory.CreateDirectory(keep);File.Copy(r.Aaf,Path.Combine(keep,i+".aaf"),true);foreach(IsisFile f in r.Files)File.Copy(Path.Combine(target,f.Name),Path.Combine(keep,f.Name),true);}
     if(i==3){
      Func<string,string> hash=delegate(string p){System.Diagnostics.ProcessStartInfo s=new System.Diagnostics.ProcessStartInfo(tool,"-v error -i \""+p+"\" -map 0:v -c copy -f md5 -"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};using(System.Diagnostics.Process q=System.Diagnostics.Process.Start(s)){string t=q.StandardOutput.ReadToEnd();q.WaitForExit();return t;}};
      check(hash(hd)==hash(Path.Combine(target,r.Files[0].Name)),"XDCAM da emissora entra sem recompressão");
     }
     if(i==1){double[] tones={440,880,1320,1760};for(int a=0;a<4;a++){double found=Tone(tool,Path.Combine(target,r.Files[a+1].Name));check(Math.Abs(found-tones[a])<15,"A"+(a+1)+" traz o canal certo: "+found.ToString("0")+" Hz");}}
    }
    int media=Directory.GetFiles(target).Length,sent=server.CheckIns;
    // The server says no: explained, kept, and sent again only when asked.
    server.Refuse="OTHER ERROR";IsisRecord no=record(hd,"Recusado","");check(Throws<InterplayException>(delegate{engine(new TransferControl()).Run(no,client,2);},"detalhe do servidor")&&no.Stage==IsisTransfer.Refused&&no.Detail.Contains("OTHER ERROR")&&NativeCheckIn.CanRepeat(no)&&!NativeCheckIn.CanVerify(no),"recusa explica o motivo");
    check(server.CheckIns==sent+1&&Directory.GetFiles(target).Length==media+3,"recusa não repete nem apaga");
    server.Refuse=null;engine(new TransferControl()).Register(no,client,5);check(no.Stage=="Online no destino"&&!no.Detail.Contains("recusou")&&server.CheckIns==sent+2&&Directory.GetFiles(target).Length==media+3&&!NativeCheckIn.CanRepeat(no),"repetir aproveita a mídia já copiada");
    // The server cannot read the AAF: an old one is made again from the media at the destination, and then it goes by the other way.
    server.Unreadable="em anexo";IsisRecord blank=record(camera,"Ilegível","");try{engine(new TransferControl()).Run(blank,client,2);}catch(InterplayException){}string first=blank.Aaf;media=Directory.GetFiles(target).Length;sent=server.CheckIns;
    check(blank.Stage==IsisTransfer.Refused&&blank.Detail.Contains("AAF 2 em anexo")&&blank.Form==AafWriter.Form,"recusa diz como o AAF foi enviado: "+blank.Detail);
    blank.Form=0;try{engine(new TransferControl()).Register(blank,client,2);}catch(InterplayException){}string again=blank.Aaf;extra.Add(again);
    check(again!=first&&File.Exists(first)&&!blank.Inline&&!server.Inside&&blank.Form==AafWriter.Form&&Directory.GetFiles(target).Length==media&&new FileInfo(again).Length==new FileInfo(first).Length,"AAF antigo é refeito sem nova cópia");
    if(keep!=null){File.Copy(again,Path.Combine(keep,"9.aaf"),true);foreach(IsisFile f in blank.Files)File.Copy(Path.Combine(target,f.Name),Path.Combine(keep,f.Name),true);}
    engine(new TransferControl()).Register(blank,client,5);check(server.Inside&&blank.Stage=="Online no destino"&&server.CheckIns==sent+2&&Convert.ToBase64String(server.Received)==Convert.ToBase64String(File.ReadAllBytes(again)),"depois da recusa o AAF vai inteiro no corpo da mensagem");server.Unreadable=null;sent=server.CheckIns;
    // The answer is lost: never sent again, only looked for.
    server.Drop=true;IsisRecord lost=record(hd,"Perdido","");bool uncertain=false;try{engine(new TransferControl()).Run(lost,client,2);}catch(ResultadoIncertoException){uncertain=true;}server.Drop=false;
    check(uncertain&&server.CheckIns==sent+1&&lost.Stage==IsisTransfer.Uncertain&&!NativeCheckIn.CanRepeat(lost)&&NativeCheckIn.CanVerify(lost),"resposta perdida não libera novo envio");
    check(!engine(new TransferControl()).Check(lost,client,2)&&lost.Detail.Contains("não aparece")&&server.CheckIns==sent+1,"verificar só consulta");
    lost.Name=FakeInterplay.Named(client,"VT MATERIA 01").Nome;lost.Bin=client.Caminho("Projects/Jornalismo");check(!engine(new TransferControl()).Check(lost,client,2)&&lost.Detail.Contains("com este nome")&&lost.RemoteUri=="","nome igual não é tomado como certeza");
    string text=File.ReadAllText(Path.Combine(root,"diag.txt"))+File.ReadAllText(Path.Combine(IsisTransfer.DirectoryPath,no.Id+".xml"));check(!text.Contains("Password")&&!text.Contains(">teste<"),"sem credenciais nos registros");
   }
   check(Directory.GetDirectories(Path.GetTempPath(),"airspeed-*").Length==folders,"nenhuma pasta temporária esquecida");
   Console.WriteLine("Check-in: aprovado");return 0;
  }finally{Directory.Delete(root,true);foreach(string id in records)foreach(string x in new string[]{".xml",".aaf"})File.Delete(Path.Combine(IsisTransfer.DirectoryPath,id+x));foreach(string x in extra)File.Delete(x);}
 }
 // Frequency by zero crossings of the first second.
 static double Tone(string tool,string path){
  string raw=path+".s16";Make(tool,"-i \""+path+"\" -t 1 -f s16le \""+raw+"\"");byte[] b=File.ReadAllBytes(raw);File.Delete(raw);int n=0;for(int i=2;i+1<b.Length;i+=2)if(BitConverter.ToInt16(b,i-2)<0&&BitConverter.ToInt16(b,i)>=0)n++;return n*48000.0/(b.Length/2);
 }
}
