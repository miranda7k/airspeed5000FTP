using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AirSpeed;
// Card copy engine, manifests, names and the MultiRez decision table. Everything runs in a temporary folder.
static class IngestTests {
 static Action<bool,string> Check;
 static bool Throws<T>(Action a) where T:Exception{try{a();return false;}catch(T){return true;}}
 static string P(params string[] parts){string p=parts[0];for(int i=1;i<parts.Length;i++)p=Path.Combine(p,parts[i]);return p;}
 static void Put(string file,int size,int seed){Directory.CreateDirectory(Path.GetDirectoryName(file));byte[] b=new byte[size];new Random(seed).NextBytes(b);File.WriteAllBytes(file,b);File.SetLastWriteTimeUtc(file,new DateTime(2026,3,4,10,20,30,DateTimeKind.Utc));}
 static bool Same(string a,string b){byte[] x=File.ReadAllBytes(a),y=File.ReadAllBytes(b);if(x.Length!=y.Length)return false;for(int i=0;i<x.Length;i++)if(x[i]!=y[i])return false;return true;}
 static IngestJob Job(CardScan card,IngestMode mode,string folder,params string[] roots){IngestJob j=new IngestJob{Card=card,Mode=mode,Folder=folder,Operator="Operação"};foreach(string r in roots)j.Targets.Add(new IngestTarget{Root=r});return j;}
 static CardScan Scan(string root){return CardScan.Read(root,new TransferControl());}

 public static void Run(Action<bool,string> check){
  Check=check;Hash();Names();Lists();Planner();
  string root=Path.Combine(Path.GetTempPath(),"ingest-"+Guid.NewGuid().ToString("N"));
  try{Engine(root);}finally{Directory.Delete(root,true);}
 }
 static void Hash(){
  Check(XxHash64.Of(new byte[0])=="ef46db3751d8e999"&&XxHash64.Of(Encoding.ASCII.GetBytes("abc"))=="44bc2cf5ad770999","xxHash64: vetores curtos");
  byte[] data=new byte[1283];for(int i=0;i<1280;i++)data[i]=(byte)i;data[1280]=(byte)'x';data[1281]=(byte)'y';data[1282]=(byte)'z';
  Check(XxHash64.Of(data)=="afd18a3957d3670a","xxHash64: vetor longo");
  foreach(int step in new int[]{1,7,31,32,33,500}){XxHash64 h=new XxHash64();for(int i=0;i<data.Length;i+=step)h.Add(data,i,Math.Min(step,data.Length-i));Check(h.Hex=="afd18a3957d3670a","xxHash64 em blocos de "+step);}
 }
 static void Names(){
  DateTime now=new DateTime(2026,12,22,9,5,0);
  Check(IngestNames.Folder("{data}\\{contador}_{cartao}_{operador}","A 001","João","",7,now)=="20261222\\007_A_001_Joao","modelo de pasta com subpasta e acentos");
  Check(IngestNames.Folder("{cartao}","..\\x","","",1,now)=="x","valor não cria subpasta");
  Check(Throws<FormatException>(delegate{IngestNames.Folder("{foo}","a","","",1,now);}),"campo desconhecido recusado");
  List<string> taken=new List<string>();
  string one=IngestNames.VideoId("CARD","X\\C0001.MP4",taken),two=IngestNames.VideoId("CARD","Y\\C0001.MP4",taken),big=IngestNames.VideoId(new string('A',40),new string('b',50)+".mov",taken);
  Check(one=="CARD_C0001"&&two=="CARD_C0001_2"&&big.Length<=32,"Video ID único e até 32 caracteres");
 }
 static void Lists(){
  List<CardFile> files=new List<CardFile>{new CardFile{Relative="A\\ç & d.mxf",Size=3,Modified=DateTime.UtcNow,Hash="44bc2cf5ad770999"}};
  Check(Manifest.Parse(Manifest.List(files),false)[0].Relative=="A\\ç & d.mxf","lista .xxh ida e volta");
  CardFile back=Manifest.Parse(Manifest.Mhl(files,"Zé <x>",DateTime.UtcNow,DateTime.UtcNow,"t"),true)[0];
  Check(back.Relative=="A\\ç & d.mxf"&&back.Hash=="44bc2cf5ad770999"&&back.Size==3,"MHL ida e volta");
  foreach(string bad in new string[]{"../x","C:/x","/x","a/../../x"})Check(Throws<FormatException>(delegate{Manifest.Parse("44bc2cf5ad770999 *"+bad+"\n",false);}),"lista não sai da pasta: "+bad);
 }
 static InterplayStep Next(string proxy,string transfer,string state,double seconds,bool p,bool t){return InterplayPlanner.Next(new InterplayStatus{Proxy=proxy,Transfer=transfer,State=state},new InterplayOptions(),seconds,p,t);}
 static void Planner(){
  Check(Next("No Proxy","Ready To Transfer","",5,false,false).Action==InterplayAction.Wait,"dá tempo à automação da pasta");
  Check(Next("No Proxy","Ready To Transfer","",40,false,false).Action==InterplayAction.CreateProxy,"pede proxy");
  Check(Next("No Proxy","Ready To Transfer","",40,true,false).Action==InterplayAction.Wait,"proxy pedido uma vez só");
  Check(Next("Transcoding","Ready To Transfer","",40,true,false).Action==InterplayAction.Wait,"não transfere antes do proxy");
  Check(Next("Completed","Ready To Transfer","",40,true,false).Action==InterplayAction.Transfer,"pede transferência");
  Check(Next("Completed","Transferring Out","Running",40,true,false).Action==InterplayAction.Wait,"não repete transferência em curso");
  Check(Next("Transcoding","Transfer Done","Completed",40,true,true).Action==InterplayAction.Wait,"só conclui com as duas resoluções");
  Check(Next("Completed","Transfer Done","Completed",40,true,true).Action==InterplayAction.Done,"conclui MultiRez");
  Check(Next("Failed","Ready To Transfer","",1,false,false).Action==InterplayAction.Fail&&Next("Completed","Transfer Error","Error",1,true,true).Action==InterplayAction.Fail,"falhas do AirSpeed aparecem");
 }
 static void Engine(string root){
  string card=P(root,"card"),a=P(root,"a"),b=P(root,"b");Directory.CreateDirectory(a);Directory.CreateDirectory(b);
  Put(P(card,"PRIVATE","M4ROOT","CLIP","C0001.MP4"),9*1024*1024+123,1);Put(P(card,"PRIVATE","M4ROOT","CLIP","C0001M01.XML"),700,2);
  Put(P(card,"PRIVATE","M4ROOT","SUB","C0001S03.MP4"),4096,3);Put(P(card,"vazio.txt"),0,4);Directory.CreateDirectory(P(card,"PRIVATE","M4ROOT","GENERAL"));
  Directory.CreateDirectory(P(card,"System Volume Information"));
  CardScan scan=Scan(card);
  Check(scan.Files.Count==4&&scan.Clips.Count==1&&scan.Camera=="Sony XAVC","leitura do cartão: "+scan.Files.Count+" arquivos, "+scan.Camera);
  Check(scan.Fingerprint==Scan(card).Fingerprint,"identidade do cartão é estável");

  IngestJob ok=Job(scan,IngestMode.Double,"dia\\001",a,b);new IngestEngine(new TransferControl()).Run(ok);
  Check(ok.Ok&&ok.Verified&&ok.Outcome=="Verificado"&&ok.Phase==IngestPhase.Done,"cópia dupla verificada");
  foreach(string d in new string[]{a,b}){
   string clip=P(d,"dia","001","PRIVATE","M4ROOT","CLIP","C0001.MP4");
   Check(Same(clip,P(card,"PRIVATE","M4ROOT","CLIP","C0001.MP4"))&&File.GetLastWriteTimeUtc(clip)==new DateTime(2026,3,4,10,20,30,DateTimeKind.Utc),"conteúdo e data preservados");
   Check(Directory.Exists(P(d,"dia","001","PRIVATE","M4ROOT","GENERAL"))&&!File.Exists(P(d,"dia","001",IngestEngine.Marker))&&Directory.GetFiles(d,"*"+IngestEngine.Part,SearchOption.AllDirectories).Length==0,"estrutura completa e sem temporários");
   Check(File.Exists(P(d,"dia","001","001.mhl"))&&File.ReadAllText(P(d,"dia","001","001_relatorio.html")).Contains("Verificado"),"MHL e relatório");
  }
  if(Environment.OSVersion.Platform==PlatformID.Win32NT)Check(!ok.Targets[0].CacheUsed,"releitura fora do cache do Windows");
  Check(ok.Targets[0].Copied==scan.Bytes&&ok.Targets[0].Verified==scan.Bytes&&ok.Reread==scan.Bytes,"contadores fecham em 100%");
  Check(Scan(card).Fingerprint==scan.Fingerprint,"o cartão não foi alterado");

  Check(Throws<InvalidOperationException>(delegate{new IngestEngine(new TransferControl()).Run(Job(scan,IngestMode.Safe,"dia\\001",a));}),"não grava sobre pasta existente");
  Check(Throws<InvalidOperationException>(delegate{IngestEngine.Preflight(Job(scan,IngestMode.Safe,"x",card));}),"não grava no cartão");
  Check(Throws<InvalidOperationException>(delegate{IngestEngine.Preflight(Job(scan,IngestMode.Safe,"x",a,a+Path.DirectorySeparatorChar));}),"destino repetido");

  IngestEngine engine=new IngestEngine(new TransferControl());IngestEngine.FolderCheck good=new IngestEngine.FolderCheck();engine.Check(P(a,"dia","001"),good);
  Check(good.Errors.Count==0&&good.Good==4,"conferência posterior aprova");
  using(FileStream f=File.OpenWrite(P(a,"dia","001","PRIVATE","M4ROOT","CLIP","C0001.MP4"))){f.Position=5000000;f.WriteByte(1);f.WriteByte(2);f.WriteByte(3);}
  File.Delete(P(a,"dia","001","vazio.txt"));
  IngestEngine.FolderCheck bad=new IngestEngine.FolderCheck();engine.Check(P(a,"dia","001"),bad);
  Check(bad.Errors.Count==2&&bad.Good==2,"conferência posterior acha arquivo alterado e ausente");

  // Same size, one wrong byte, in a folder the engine started: only reading the content back can tell.
  string half=P(a,"meio"),wrong=P(half,"PRIVATE","M4ROOT","CLIP","C0001.MP4");Directory.CreateDirectory(Path.GetDirectoryName(wrong));
  byte[] data=File.ReadAllBytes(P(card,"PRIVATE","M4ROOT","CLIP","C0001.MP4"));data[8000000]^=1;File.WriteAllBytes(wrong,data);
  File.WriteAllText(P(half,IngestEngine.Marker),"<ingest cartao=\""+scan.Fingerprint+"\"/>");
  IngestJob corrupt=Job(scan,IngestMode.Safe,"meio",a,b);new IngestEngine(new TransferControl()).Run(corrupt);
  Check(!corrupt.Ok&&!corrupt.Verified&&corrupt.Outcome=="Com erros"&&corrupt.Targets[0].ErrorCount==1&&corrupt.Targets[1].ErrorCount==0,"um bit errado reprova só aquele destino");
  Check(!File.Exists(wrong)&&File.Exists(P(half,IngestEngine.Marker)),"cópia reprovada perde o nome do clipe");
  Check(!File.ReadAllText(P(half,"meio.xxh")).Contains("C0001.MP4"),"lista só traz o que passou");
  IngestJob again=Job(scan,IngestMode.Safe,"meio",a);new IngestEngine(new TransferControl()).Run(again);
  Check(again.Verified&&File.Exists(wrong)&&!File.Exists(wrong+IngestEngine.Part),"repetir corrige o que faltou");

  TransferControl stop=new TransferControl();IngestJob cut=Job(scan,IngestMode.Safe,"corte",a);
  System.Threading.Thread watcher=new System.Threading.Thread(delegate(){while(System.Threading.Interlocked.Read(ref cut.Targets[0].Copied)==0)System.Threading.Thread.Sleep(0);stop.Cancelled=true;});watcher.Start();
  bool cancelled=Throws<OperationCanceledException>(delegate{new IngestEngine(stop).Run(cut);});watcher.Join();
  if(cancelled){
   Check(cut.Phase==IngestPhase.Cancelled&&!cut.Ok&&!cut.Verified,"cancelar nunca vira verificado");
   IngestJob resumed=Job(scan,IngestMode.Safe,"corte",a);new IngestEngine(new TransferControl()).Run(resumed);Check(resumed.Verified,"retoma depois de cancelar");
  }
  IngestJob fast=Job(scan,IngestMode.Fast,"rapido",a);new IngestEngine(new TransferControl()).Run(fast);
  Check(fast.Ok&&!fast.Verified&&fast.Outcome=="Copiado, sem verificação"&&!File.Exists(P(a,"rapido","rapido.mhl")),"modo rápido não diz verificado");
 }

 // Against tests/fixtures/server.py only: synthetic AirSpeed, never a real one.
 public static int Interplay(string ffmpeg,string clip){
  Check=delegate(bool v,string m){if(!v)throw new Exception(m);Console.WriteLine("ok "+m);};
  Profile server=new Profile{Name="Fixture",Host="127.0.0.1",Port=21210,ApiPort=59461,User="anonymous",FtpPath="/",InterplayFolder="/pasta/interplay"};
  InterplayOptions options=new InterplayOptions{GraceSeconds=4};
  Check(Throws<InvalidOperationException>(delegate{new InterplaySender(server,ffmpeg,options,new TransferControl()).Run(new List<InterplayItem>{new InterplayItem{Path=clip,VideoId="AUTO_1"}});}),"somente leitura bloqueia o envio");
  server.ReadOnly=false;List<string> log=new List<string>();
  List<InterplayItem> items=new List<InterplayItem>();foreach(string id in new string[]{"AUTO_1","MANUAL_1","FAIL_1"})items.Add(new InterplayItem{Path=clip,VideoId=id});
  new InterplaySender(server,ffmpeg,options,new TransferControl()){Log=log.Add}.Run(items);
  foreach(InterplayItem i in items)Console.WriteLine(i.VideoId+" "+i.Stage+" "+i.Text);
  Check(items[0].Stage==InterplayStage.Done&&items[0].ProxyDone&&items[0].TransferDone&&!log.Exists(delegate(string l){return l.StartsWith("AUTO_1")&&l.Contains("pedido");}),"pasta com auto-ingest: nenhum comando extra");
  Check(items[1].Stage==InterplayStage.Done&&log.FindAll(delegate(string l){return l.StartsWith("MANUAL_1")&&l.Contains("pedido");}).Count==2,"pasta sem automação: proxy e transferência pedidos uma vez");
  Check(items[2].Stage==InterplayStage.Failed&&items[2].Text.Contains("Fixture transfer failure"),"motivo da falha aparece");
  Check(Throws<InvalidOperationException>(delegate{new InterplaySender(server,ffmpeg,options,new TransferControl()).Run(new List<InterplayItem>{new InterplayItem{Path=clip,VideoId="AUTO_1"}});}),"não substitui clipe existente");
  return 0;
 }
}
