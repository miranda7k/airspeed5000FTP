using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Serialization;
using MmIe.Core.Ingest;
using MmIe.Core.Interplay;
using MmIe.Core.Modelo;

namespace AirSpeed {
 public class IsisFile {public string Track="",Source="",Name="",Hash="";public long Bytes;public string State="Aguardando";}
 // Written before each step, so what was done can always be reconstructed.
 public class IsisRecord {
  public string Id=Guid.NewGuid().ToString("N"),Name="",Mos="",SourceUri="",SourceServer="",Target="",Bin="",TargetServer="",Aaf="",RemoteUri="",Stage="Preparado",Detail="";
  // Filled only for a check-in made from a video of this computer; Mob is the identifier of the master clip.
  public string Mob="",AafHash="",Sound="",Headframe="";public long SourceBytes;public bool Hidden;
  // Form of the AAF that was made (0 before 0.10.2), and if it goes inside the message instead of attached to it.
  public int Form;public bool Inline;public const string Unread="getMetadata";
  public bool Native {get{return Mob!="";}}
  public DateTime Started=DateTime.UtcNow;public List<IsisFile> Files=new List<IsisFile>();
 }
 // Copies the media of one material to another ISIS and, when asked, registers it in the Interplay of that system.
 // Experimental: made from the public Avid documentation and never run on a real pair of systems.
 // Rules: every source file must be online; nothing is replaced, and a file that is already there is accepted only when
 // its content is the same, so a refused check-in can be tried again; files are written in the folder Creating of the destination, which the Avid indexer
 // ignores, and move to the final folder only after all were read back and compared; nothing is deleted or repeated after the check-in starts.
 public sealed class IsisTransfer {
  public const string MediaFolder="Avid MediaFiles";
  readonly TransferControl token;readonly Action<string> stage;
  public IsisTransfer(TransferControl token,Action<string> stage){this.token=token;this.stage=stage??delegate{};}
  public static string DirectoryPath {get{return Path.Combine(Path.GetDirectoryName(Settings.Location),"isis");}}
  internal static void Save(IsisRecord r){
   Directory.CreateDirectory(DirectoryPath);string path=Path.Combine(DirectoryPath,r.Id+".xml"),temp=path+".tmp";
   using(Stream s=File.Create(temp))new XmlSerializer(typeof(IsisRecord)).Serialize(s,r);
   if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
  }
  void Stage(IsisRecord r,string name){r.Stage=name;Save(r);stage(name);}

  public const string DefaultFolder="MMCentral";
  // Accepts the whole path, as copied from Windows Explorer: {workspace, folder}. Without a folder in the path, the other field counts.
  public static string[] Split(string root,string folder){
   root=(root??"").Trim().Trim('"').Trim();folder=(folder??"").Trim();
   Match m=Regex.Match(root,@"\A(.+?)[\\/]+"+MediaFolder+@"(?:[\\/]+MXF(?:[\\/]+([^\\/]+))?)?[\\/]*\z",RegexOptions.IgnoreCase);
   // "Z:" alone means the current folder of the drive, not its root.
   if(m.Success&&m.Groups[1].Value.EndsWith(":"))return new string[]{m.Groups[1].Value+"\\",m.Groups[2].Success?m.Groups[2].Value:folder};
   return m.Success?new string[]{m.Groups[1].Value,m.Groups[2].Success?m.Groups[2].Value:folder}:new string[]{root,folder};
  }
  // \\isis\workspace\Avid MediaFiles\MXF\folder. The workspace must exist; Avid's own folders are refused.
  public const string CreatingFolder="Creating";
  // Inside the final folder, as the other ingest systems do, so the move is only a change of name.
  static string Staging(string target){return Path.Combine(target,CreatingFolder);}
  public static string Target(string root,string folder){
   root=(root??"").Trim();folder=(folder??"").Trim();
   if(root==""||!Path.IsPathRooted(root)||!Directory.Exists(root))throw new DirectoryNotFoundException("O workspace de destino não existe ou não está acessível: "+root);
   root=Path.GetFullPath(root).TrimEnd('\\','/');if(root.EndsWith(":"))root+="\\";
   if(Regex.IsMatch(root,@"[\\/]"+MediaFolder+@"([\\/]|\z)",RegexOptions.IgnoreCase))throw new ArgumentException("Informe a raiz do workspace, sem a pasta Avid MediaFiles.");
   foreach(string part in root.Split('\\','/'))if(Array.Exists(new string[]{"_Master","_Database","_Import","_CheckIn","_Handover","_PropertyStore"},delegate(string x){return String.Equals(x,part,StringComparison.OrdinalIgnoreCase);}))throw new ArgumentException("Esta pasta é interna do Interplay Engine.");
   if(!Regex.IsMatch(folder,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,39}\z")||folder.EndsWith(".")||Regex.IsMatch(folder,"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])([.]|$)",RegexOptions.IgnoreCase))throw new ArgumentException("Pasta de mídia: até 40 letras sem acento, números, ponto, _ ou -.");
   // Media Composer and the ingest devices write in numbered folders and in folders named after the machine.
   if(Regex.IsMatch(folder,@"\A[0-9]+\z"))throw new ArgumentException("Pastas só com números são usadas pelo Media Composer. Escolha outro nome.");
   if(Regex.IsMatch(folder,@"\A(creating|temp)\z",RegexOptions.IgnoreCase))throw new ArgumentException("O Media Indexer ignora a pasta "+folder+". Escolha outro nome.");
   return Path.Combine(Path.Combine(Path.Combine(root,MediaFolder),"MXF"),folder);
  }
  // Every file of the material. A sequence brings the files of all its clips.
  public static List<IsisFile> Files(InterplayClient source,Asset asset,Func<string,string> path,TransferControl token){
   List<string> uris=new List<string>();
   if(asset.Tipo==TipoAsset.MasterClip)uris.Add(asset.Uri);
   else if(asset.Tipo==TipoAsset.Sequence){foreach(Segmento s in source.ObterSegmentos(asset.Uri))if(s.Clipe!=null&&!String.IsNullOrEmpty(s.Clipe.Uri)&&!uris.Contains(s.Clipe.Uri))uris.Add(s.Clipe.Uri);}
   else throw new InvalidOperationException("Escolha um master clip ou uma sequence.");
   if(uris.Count==0)throw new InvalidOperationException("O Interplay não informou nenhum clipe deste material.");
   List<IsisFile> files=new List<IsisFile>();Dictionary<string,string> names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(string uri in uris)foreach(ArquivoDeMidia a in source.ObterArquivos(uri)){
    token.Check();
    if(!a.Online||String.IsNullOrEmpty(a.Caminho))throw new InvalidOperationException("A trilha "+a.Trilha+" de "+(a.Nome??asset.Nome)+" não está online ("+(a.Status??"sem status")+"). Nada foi copiado.");
    string local=path(MmIe.Core.Export.CaminhoDeRede.ParaWindows(a.Caminho)),name=Path.GetFileName(local),same;
    if(names.TryGetValue(name,out same)){if(String.Equals(same,local,StringComparison.OrdinalIgnoreCase))continue;throw new InvalidOperationException("Dois arquivos diferentes têm o nome "+name+". Nada foi copiado.");}
    if(!String.Equals(Path.GetExtension(name),".mxf",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException(name+" não é MXF. Nada foi copiado.");
    if(!File.Exists(local))throw new FileNotFoundException("Este computador não abre "+local+". Nada foi copiado.");
    names[name]=local;files.Add(new IsisFile{Track=a.Trilha,Source=local,Name=name,Bytes=new FileInfo(local).Length});
   }
   if(files.Count==0)throw new InvalidOperationException("O Interplay não informou nenhum arquivo de mídia deste material.");
   return files;
  }
  const string There="Já estava no destino";
  // Free space, existing names and folder size, before anything is written. Returns warnings.
  public static List<string> Check(List<IsisFile> files,string target){
   List<string> warnings=new List<string>();long need=0;
   foreach(IsisFile f in files)if(String.Equals(Path.GetDirectoryName(f.Source),target,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Origem e destino são a mesma pasta.");
   foreach(IsisFile f in files){FileInfo old=new FileInfo(Path.Combine(target,f.Name));if(old.Exists&&old.Length!=f.Bytes)throw new IOException("Já existe no destino um arquivo diferente com o nome "+f.Name+". Nada foi substituído.");f.State=old.Exists?There:"Aguardando";if(!old.Exists)need+=f.Bytes;}
   string root=target;while(!Directory.Exists(root))root=Path.GetDirectoryName(root);
   for(DirectoryInfo d=new DirectoryInfo(root);d!=null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0&&d.Parent!=null)throw new InvalidOperationException("O destino passa por um atalho de pasta ("+d.FullName+"). Informe o caminho direto.");
   string staging=Staging(target);if(Directory.Exists(staging)&&(File.GetAttributes(staging)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("A pasta "+staging+" é um atalho. Informe outro workspace.");
   foreach(IsisFile f in files)if(File.Exists(Path.Combine(staging,f.Name)))throw new IOException("Há uma cópia interrompida ou em andamento em "+staging+" ("+f.Name+"). Confira se nenhum outro computador está transferindo este material e apague esse arquivo.");
   long free=Volumes.Free(root);
   if(free>=0&&free<need+(1L<<30))throw new IOException("Espaço insuficiente no destino: precisa de "+Gb(need)+" e há "+Gb(free)+".");
   if(free<0)warnings.Add("O espaço livre do destino não pôde ser lido.");
   if(Directory.Exists(target)){
    int count=Directory.GetFiles(target,"*.mxf").Length;if(count+files.Count>5000)warnings.Add("A pasta do destino já tem "+count+" arquivos. Pastas muito cheias deixam o sistema Avid lento; use outra pasta.");
   }
   return warnings;
  }
  static string Gb(long bytes){return (bytes/1073741824.0).ToString("0.##")+" GB";}

  public void Copy(IsisRecord r){
   long total=0,done=0;foreach(IsisFile f in r.Files)total+=f.Bytes*2;
   Check(r.Files,r.Target);Stage(r,"Copiando");string staging=Staging(r.Target);Directory.CreateDirectory(r.Target);Directory.CreateDirectory(staging);
   List<string> parts=new List<string>();
   try{
    byte[] block=new byte[DiskReader.Block];
    foreach(IsisFile f in r.Files)if(f.State==There){
     stage("Comparando "+f.Name);f.Hash=Hash(f.Source,block,ref done,total);
     if(Hash(Path.Combine(r.Target,f.Name),block,ref done,total)!=f.Hash)throw new IOException("Já existe no destino um arquivo diferente com o nome "+f.Name+". Nada foi substituído.");
    }
    foreach(IsisFile f in r.Files){
     if(f.State==There)continue;
     stage("Copiando "+f.Name);string part=Path.Combine(staging,f.Name);XxHash64 hash=new XxHash64();long size=0;
     using(FileStream input=new FileStream(f.Source,FileMode.Open,FileAccess.Read,FileShare.Read,1<<16,FileOptions.SequentialScan))
     using(FileStream output=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None,1<<16)){
      parts.Add(part);long before=done;size=Pipe(input,output,hash,delegate(long n){token.Check();done=before+n;Report(done,total);});
      output.Flush(true);
     }
     if(size!=f.Bytes)throw new IOException(f.Name+" mudou de tamanho durante a cópia. O material ainda está sendo gravado?");
     f.Hash=hash.Hex;f.State="Copiado";
    }
    Stage(r,"Conferindo");
    foreach(IsisFile f in r.Files){
     if(f.State==There)continue;stage("Conferindo "+f.Name);
     if(Hash(Path.Combine(staging,f.Name),block,ref done,total)!=f.Hash)throw new IOException(f.Name+": o arquivo gravado é diferente da origem.");
     f.State="Conferido";
    }
    token.Check();
   }catch{
    // Only what this copy created in the temporary folder is removed.
    foreach(string part in parts)try{File.Delete(part);}catch(IOException){}catch(UnauthorizedAccessException){}
    throw;
   }
   Stage(r,"Publicando");
   // From here on files are visible to the Avid indexer: whatever happens, they stay.
   foreach(IsisFile f in r.Files){if(f.State==There)continue;File.Move(Path.Combine(staging,f.Name),Path.Combine(r.Target,f.Name));f.State="No destino";}
   Stage(r,"Mídia no destino");
  }
  // Reads the next blocks while the last one is written: over the network neither side waits for the other. Returns the bytes copied.
  internal static long Pipe(Stream input,Stream output,XxHash64 hash,Action<long> step){
   const int count=4;object gate=new object();Queue<KeyValuePair<byte[],int>> ready=new Queue<KeyValuePair<byte[],int>>();Queue<byte[]> free=new Queue<byte[]>();for(int i=0;i<count;i++)free.Enqueue(new byte[DiskReader.Block]);
   bool stop=false,end=false;Exception problem=null;
   Thread reader=new Thread(delegate(){
    try{
     while(true){
      byte[] b;lock(gate){while(free.Count==0&&!stop)Monitor.Wait(gate);if(stop)return;b=free.Dequeue();}
      int n=input.Read(b,0,b.Length);if(n>0)hash.Add(b,0,n);
      lock(gate){if(n<=0)end=true;else ready.Enqueue(new KeyValuePair<byte[],int>(b,n));Monitor.PulseAll(gate);if(n<=0)return;}
     }
    }catch(Exception e){lock(gate){problem=e;end=true;Monitor.PulseAll(gate);}}
   }){IsBackground=true,Name="isis-read"};reader.Start();long total=0;
   try{
    while(true){
     KeyValuePair<byte[],int> b;lock(gate){while(ready.Count==0&&!end)Monitor.Wait(gate);if(problem!=null)break;if(ready.Count==0)break;b=ready.Dequeue();}
     output.Write(b.Key,0,b.Value);total+=b.Value;step(total);lock(gate){free.Enqueue(b.Key);Monitor.PulseAll(gate);}
    }
   }finally{lock(gate){stop=true;Monitor.PulseAll(gate);}reader.Join();}
   if(problem!=null)throw problem is IOException?new IOException(problem.Message,problem):problem;return total;
  }
  string Hash(string path,byte[] block,ref long done,long total){XxHash64 hash=new XxHash64();using(DiskReader reader=new DiskReader(path)){int n;while((n=reader.Read(block))>0){token.Check();hash.Add(block,0,n);done+=n;Report(done,total);}}return hash.Hex;}
  void Report(long done,long total){if(token.Progress!=null)token.Progress(done,Math.Max(1,total));}

  // Before the first byte goes: a folder that does not exist there is not found out after the whole copy.
  public static void Preflight(IsisRecord r,InterplayClient destination){destination.CriarCheckIn().ValidarDestino(r.Bin);destination.ListarPasta(r.Bin);}
  // The indexer takes some seconds to see new files, and the clip has to come after its media.
  public void Settle(IsisRecord r){
   if(r.Files.TrueForAll(delegate(IsisFile f){return f.State==There;}))return;
   stage("Dando tempo ao Media Indexer");for(int i=0;i<NativeCheckIn.IndexerDelay*10;i++){token.Check();Thread.Sleep(100);}
  }
  // Reads the current AAF at the source and sends it, unchanged, to a folder of the destination Interplay.
  public void Register(IsisRecord r,InterplayClient source,InterplayClient destination){
   Stage(r,"Lendo AAF da origem");byte[] aaf;
   try{using(CancellationTokenSource cancel=new CancellationTokenSource())aaf=source.CriarGetLatest().Download(r.SourceUri,cancel.Token);}
   catch(WebException e){throw new IOException("A mídia já está no destino, mas o Interplay de origem não entregou o AAF do material ("+e.Message+"). O check-in não foi feito.");}
   token.Check();r.Aaf=Path.Combine(DirectoryPath,r.Id+".aaf");File.WriteAllBytes(r.Aaf,aaf);string hash=CheckInAaf.Preparar(r.Aaf);
   CheckInAaf sender=destination.CriarCheckIn();sender.ValidarDestino(r.Bin);destination.ListarPasta(r.Bin);token.Check();
   Send(r,sender,hash,null);
  }
  public const string Refused="Check-in recusado",NotSent="Check-in não enviado",Uncertain="Check-in sem confirmação";
  // One attempt. Only an answer that says no, or a connection that never opened, leaves the record free to be sent again.
  internal void Send(IsisRecord r,CheckInAaf sender,string hash,string videoId){
   Stage(r,"Enviando check-in");
   try{r.RemoteUri=sender.Executar(r.Aaf,r.Bin,hash,CancellationToken.None,null,videoId,r.Inline).Uri;}
   catch(ResultadoIncertoException){Stage(r,Uncertain);throw;}
   catch(InterplayException e){r.Detail=e.Message+(r.Native&&e.Message.Contains(IsisRecord.Unread)?" [AAF "+r.Form+(r.Inline?" no corpo":" em anexo")+", MM Central "+Release.Version+"]":"");Stage(r,Refused);throw;}
   catch(ConexaoException e){r.Detail=e.Message;Stage(r,NotSent);throw;}
   Stage(r,"Check-in feito");
  }
  // The indexer of the destination takes a while to see new files. Read-only.
  public bool Online(IsisRecord r,InterplayClient destination,int seconds){
   DateTime end=DateTime.UtcNow.AddSeconds(seconds);string detail="";
   do{
    stage("Aguardando a mídia ficar online no destino");
    try{
     List<ArquivoDeMidia> files=new List<ArquivoDeMidia>(destination.ObterArquivos(r.RemoteUri));int online=0;SortedDictionary<string,string> others=new SortedDictionary<string,string>(StringComparer.Ordinal);
     // What the Interplay says of each track that is not online, in its own words.
     foreach(ArquivoDeMidia f in files){if(f.Online){online++;continue;}string state=String.IsNullOrEmpty(f.Status)?"sem status":f.Status.ToLowerInvariant(),before;others[state]=(others.TryGetValue(state,out before)?before+" ":"")+f.Trilha;}
     detail=online+" de "+files.Count+" arquivos online";foreach(KeyValuePair<string,string> o in others)detail+=" • "+o.Key+": "+o.Value;
     if(r.Native&&files.Count<r.Files.Count)detail+=" • o Interplay só conhece "+files.Count+" das "+r.Files.Count+" trilhas";
     if(files.Count>0&&online==files.Count&&(!r.Native||files.Count>=r.Files.Count)){r.Detail=detail;Stage(r,"Online no destino");return true;}
    }catch(InterplayException e){detail=e.Message;}catch(ConexaoException e){detail=e.Message;}
    for(int i=0;i<50&&DateTime.UtcNow<end;i++){token.Check();Thread.Sleep(100);}
   }while(DateTime.UtcNow<end);
   string indexed=Indexed(r.Target,destination);r.Detail=detail+(indexed==""?"":" • "+indexed);Stage(r,"Check-in feito, mídia ainda não confirmada");return false;
  }
  // The Media Indexer is who turns media online. The Interplay says which workspaces it reads.
  static string Indexed(string target,InterplayClient destination){
   try{return Indexed(NativeCheckIn.Network(target),destination.WorkspacesIndexados());}
   catch(InterplayException e){return "o Interplay não informou os workspaces do Media Indexer ("+e.Message+")";}catch(ConexaoException e){return "o Interplay não informou os workspaces do Media Indexer ("+e.Message+")";}
  }
  public static string Indexed(string path,IList<string> known){
   Match m=Regex.Match(path??"",@"\A\\\\[^\\/]+[\\/]([^\\/]+)");if(!m.Success)return "";string name=m.Groups[1].Value;
   if(known.Count==0)return "o Interplay não informou nenhum workspace lido pelo Media Indexer";
   // The form of each entry is not documented: only the name or the whole path.
   foreach(string k in known)foreach(string part in k.Split('\\','/'))if(String.Equals(part.Trim(),name,StringComparison.OrdinalIgnoreCase))return "o Media Indexer lê o workspace "+name;
   return "o workspace "+name+" não está entre os que o Media Indexer lê: "+String.Join(", ",new List<string>(known).ToArray());
  }
 }
}
