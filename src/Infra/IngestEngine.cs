using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Win32.SafeHandles;

namespace AirSpeed {
 // Reads a file past the Windows cache, so a verification reads the disk and not the memory that was just written.
 public sealed class DiskReader:IDisposable {
  const uint GenericRead=0x80000000,ShareRead=1,OpenExisting=3,NoBuffering=0x20000000,Sequential=0x08000000;
  [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool ReadFile(SafeFileHandle file,IntPtr buffer,int count,out int read,IntPtr overlapped);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr VirtualAlloc(IntPtr address,UIntPtr size,uint type,uint protect);
  [DllImport("kernel32.dll")]static extern bool VirtualFree(IntPtr address,UIntPtr size,uint type);
  public const int Block=1024*1024;
  SafeFileHandle handle;IntPtr memory;FileStream plain;long left;
  // False when the volume refuses uncached reads and the normal cache had to be used.
  public bool Uncached {get{return handle!=null;}}
  public DiskReader(string path){
   if(Environment.OSVersion.Platform==PlatformID.Win32NT){
    SafeFileHandle h=CreateFile(path,GenericRead,ShareRead,IntPtr.Zero,OpenExisting,NoBuffering|Sequential,IntPtr.Zero);
    if(!h.IsInvalid){
     // VirtualAlloc returns page-aligned memory, which uncached reads require.
     memory=VirtualAlloc(IntPtr.Zero,new UIntPtr((uint)Block),0x3000,4);
     if(memory!=IntPtr.Zero){handle=h;left=new FileInfo(path).Length;return;}
    }
    h.Dispose();
   }
   plain=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1<<16,FileOptions.SequentialScan);
  }
  public int Read(byte[] buffer){
   if(handle==null)return plain.Read(buffer,0,Math.Min(buffer.Length,Block));
   // After the last, partial sector the file position is no longer aligned, so the end is tracked here.
   if(left<=0)return 0;
   int read;
   if(!ReadFile(handle,memory,Block,out read,IntPtr.Zero)){
    int code=Marshal.GetLastWin32Error();
    if(code==38)return 0; // end of file
    throw new IOException(new System.ComponentModel.Win32Exception(code).Message);
   }
   Marshal.Copy(memory,buffer,0,read);left=read==0?0:left-read;return read;
  }
  public void Dispose(){
   if(handle!=null)handle.Dispose();if(plain!=null)plain.Dispose();
   if(memory!=IntPtr.Zero){VirtualFree(memory,UIntPtr.Zero,0x8000);memory=IntPtr.Zero;}
  }
 }

 public class IngestError {public string File,Step,Message;}
 // One destination of one card. Counters are written by the engine and polled by the interface.
 public class IngestTarget {
  public string Root,Folder;
  public long Copied,Verified;
  public volatile IngestPhase Phase=IngestPhase.Waiting;
  public volatile bool CacheUsed;
  public readonly List<IngestError> Errors=new List<IngestError>();
  readonly HashSet<string> bad=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  public void Fail(string file,string step,string message){lock(Errors){Errors.Add(new IngestError{File=file,Step=step,Message=message});bad.Add(file);}}
  public bool Bad(string file){lock(Errors)return bad.Contains(file);}
  public int ErrorCount {get{lock(Errors)return Errors.Count;}}
 }
 public class IngestJob {
  public CardScan Card;public IngestMode Mode=IngestMode.Safe;
  public string Folder="",Operator="",Camera="",Notes="";
  public List<IngestTarget> Targets=new List<IngestTarget>();
  public long Reread;
  public volatile IngestPhase Phase=IngestPhase.Waiting;public volatile string Current="",Message="";
  public DateTime Started,Finished;
  // True only when every file on every destination passed. With Fast it means sizes matched, nothing more.
  public bool Ok;
  public bool Verified {get{return Ok&&Mode!=IngestMode.Fast;}}
  public string Outcome {get{
   if(Phase==IngestPhase.Cancelled)return "Cancelado";
   if(!Ok)return "Com erros";
   return Mode==IngestMode.Fast?"Copiado, sem verificação":"Verificado";
  }}
 }

 public class IngestEngine {
  public const string Marker=".airspeed-ingest.xml",Part=".ingest-part";
  const int BlockSize=4*1024*1024,Buffers=6;
  readonly TransferControl token;
  volatile bool paused;
  public bool Paused {get{return paused;}set{paused=value;}}
  public IngestEngine(TransferControl control){token=control;}
  void Gate(){token.Check();while(paused){Thread.Sleep(80);token.Check();}}

  public static string Disk(string root,string relative){return Path.Combine(root,relative.Replace('\\',Path.DirectorySeparatorChar));}
  static string Slashed(string path){return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;}
  static bool Within(string inner,string outer){return Slashed(inner).StartsWith(Slashed(outer),StringComparison.OrdinalIgnoreCase);}

  // Everything that can be known to be wrong is refused here, before a single byte is written.
  public static void Preflight(IngestJob job){
   CardScan card=job.Card;
   if(card.Files.Count==0)throw new InvalidOperationException("Não há arquivos em "+card.Name+". Nada foi copiado.");
   if(!Directory.Exists(card.Root))throw new IOException("O cartão "+card.Name+" não está mais conectado. Nada foi copiado.");
   if(job.Targets.Count==0)throw new InvalidOperationException("Escolha ao menos um destino.");
   HashSet<string> seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   Dictionary<string,int> perVolume=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
   foreach(IngestTarget t in job.Targets){
    if(!Directory.Exists(t.Root))throw new IOException("Destino indisponível: "+t.Root+". Nada foi copiado.");
    t.Folder=Disk(t.Root,job.Folder);
    if(!seen.Add(Slashed(t.Root)))throw new InvalidOperationException("Destino repetido: "+t.Root);
    if(Within(t.Folder,card.Root)||Within(card.Root,t.Folder))throw new InvalidOperationException("O destino "+t.Root+" fica no próprio cartão. O cartão nunca é gravado.");
    if(Directory.Exists(t.Folder)&&new DirectoryInfo(t.Folder).GetFileSystemInfos().Length>0&&ReadMarker(t.Folder)!=card.Fingerprint)
     throw new InvalidOperationException("A pasta "+t.Folder+" já existe com outro conteúdo. Nada foi copiado: mude o contador ou o modelo de pasta.");
    foreach(CardFile f in card.Files)if((Path.Combine(t.Folder,f.Relative)+Part).Length>=260)throw new PathTooLongException("O caminho no destino passa do limite do Windows: "+f.Relative+". Use uma pasta mais curta.");
    string volume=Path.GetPathRoot(Path.GetFullPath(t.Root));int n;perVolume.TryGetValue(volume,out n);perVolume[volume]=n+1;
   }
   foreach(IngestTarget t in job.Targets){
    long done=0;if(Directory.Exists(t.Folder))foreach(CardFile f in card.Files){FileInfo old=new FileInfo(Disk(t.Folder,f.Relative));if(old.Exists&&old.Length==f.Size)done+=f.Size;}
    long free=Volumes.Free(t.Root);int copies=perVolume[Path.GetPathRoot(Path.GetFullPath(t.Root))];
    if(free>=0&&free<(card.Bytes-done)*copies+50L*1024*1024)throw new IOException("Espaço insuficiente em "+t.Root+": livres "+Size(free)+", necessários "+Size((card.Bytes-done)*copies)+". Nada foi copiado.");
   }
  }
  public static string Size(long n){return n>=1000000000?(n/1e9).ToString("0.0")+" GB":n>=1000000?(n/1e6).ToString("0")+" MB":(n/1000)+" KB";}
  static string ReadMarker(string folder){
   string path=Path.Combine(folder,Marker);
   try{if(!File.Exists(path))return null;XmlDocument d=new XmlDocument{XmlResolver=null};d.LoadXml(File.ReadAllText(path));return d.DocumentElement.GetAttribute("cartao");}
   catch(XmlException){return null;}catch(IOException){return null;}
  }

  public void Run(IngestJob job){
   job.Started=DateTime.UtcNow;job.Ok=false;
   try{
    Preflight(job);
    foreach(IngestTarget t in job.Targets){
     Directory.CreateDirectory(t.Folder);
     File.WriteAllText(Path.Combine(t.Folder,Marker),"<ingest cartao=\""+job.Card.Fingerprint+"\" inicio=\""+job.Started.ToString("s")+"Z\"/>",Encoding.UTF8);
     // Empty folders matter too: P2 and XDCAM readers expect the full structure.
     foreach(string folder in job.Card.Folders)Directory.CreateDirectory(Disk(t.Folder,folder));
    }
    job.Phase=IngestPhase.Copying;Copy(job);token.Check();
    job.Phase=IngestPhase.Verifying;Verify(job);token.Check();
    if(job.Mode==IngestMode.Double){job.Phase=IngestPhase.Rereading;Reread(job);token.Check();}
    job.Phase=IngestPhase.Writing;job.Finished=DateTime.UtcNow;
    bool ok=true;foreach(IngestTarget t in job.Targets)if(t.ErrorCount>0)ok=false;
    job.Ok=ok;
    foreach(IngestTarget t in job.Targets)Close(job,t);
    foreach(IngestTarget t in job.Targets)if(t.ErrorCount>0)job.Ok=false;
    job.Phase=job.Ok?IngestPhase.Done:IngestPhase.Failed;
   }catch(OperationCanceledException){job.Phase=IngestPhase.Cancelled;job.Message="Cancelado. Repita com o mesmo cartão e a mesma pasta para continuar de onde parou.";throw;}
   catch(Exception e){job.Phase=IngestPhase.Failed;job.Message=e.Message;throw;}
   finally{
    if(job.Finished<job.Started)job.Finished=DateTime.UtcNow;job.Current="";
    foreach(IngestTarget t in job.Targets)t.Phase=job.Phase==IngestPhase.Cancelled?IngestPhase.Cancelled:t.ErrorCount>0||job.Phase==IngestPhase.Failed&&!job.Ok&&t.Phase!=IngestPhase.Done?IngestPhase.Failed:IngestPhase.Done;
   }
  }

  // ---- Copy: the card is read once; each destination has its own writer thread -------------------
  sealed class Block {public byte[] Data;public int Count,Users;}
  enum Kind {Open,Data,Close,Abort}
  sealed class Packet {public Kind Kind;public CardFile File;public Block Block;public string Hash;}
  sealed class Writer {public IngestTarget Target;public BlockingCollection<Packet> Queue=new BlockingCollection<Packet>(Buffers);public Thread Thread;}
  void Copy(IngestJob job){
   BlockingCollection<Block> free=new BlockingCollection<Block>();for(int i=0;i<Buffers;i++)free.Add(new Block{Data=new byte[BlockSize]});
   List<Writer> writers=new List<Writer>();
   foreach(IngestTarget t in job.Targets){
    Writer w=new Writer{Target=t};t.Phase=IngestPhase.Copying;
    w.Thread=new Thread(delegate(){Write(w,free,job);}){IsBackground=true,Name="ingest-write"};w.Thread.Start();writers.Add(w);
   }
   try{
    foreach(CardFile file in job.Card.Files){
     Gate();job.Current=file.Relative;
     List<Writer> open=new List<Writer>();
     foreach(Writer w in writers){
      FileInfo old=new FileInfo(Disk(w.Target.Folder,file.Relative));
      // Already there from an interrupted run: it is not written again, but it is verified like any other.
      if(old.Exists&&old.Length==file.Size)Interlocked.Add(ref w.Target.Copied,file.Size);
      else open.Add(w);
     }
     if(open.Count==0&&job.Mode==IngestMode.Fast)continue;
     foreach(Writer w in open)w.Queue.Add(new Packet{Kind=Kind.Open,File=file});
     bool complete=false;
     try{
      XxHash64 hash=new XxHash64();long read=0;
      using(FileStream input=new FileStream(Disk(job.Card.Root,file.Relative),FileMode.Open,FileAccess.Read,FileShare.Read,1<<16,FileOptions.SequentialScan))
       while(true){
        Gate();Block block=free.Take();int n;
        try{n=input.Read(block.Data,0,BlockSize);}catch{free.Add(block);throw;}
        if(n==0||open.Count==0){if(n>0){hash.Add(block.Data,0,n);read+=n;}free.Add(block);if(n==0)break;continue;}
        block.Count=n;block.Users=open.Count;
        foreach(Writer w in open)w.Queue.Add(new Packet{Kind=Kind.Data,File=file,Block=block});
        // Writers only read the block, and only this thread takes returned blocks, so hashing it here is safe.
        hash.Add(block.Data,0,n);read+=n;
       }
      if(read!=file.Size)throw new IOException("O arquivo mudou no cartão durante a leitura.");
      file.Hash=hash.Hex;complete=true;
     }catch(Exception e){
      if(!(e is IOException)&&!(e is UnauthorizedAccessException))throw;
      file.Hash=null;foreach(IngestTarget t in job.Targets)t.Fail(file.Relative,"Leitura do cartão",e.Message);
     }finally{foreach(Writer w in open)w.Queue.Add(new Packet{Kind=complete?Kind.Close:Kind.Abort,File=file});}
    }
   }finally{foreach(Writer w in writers)w.Queue.CompleteAdding();foreach(Writer w in writers)w.Thread.Join();}
  }
  static void Discard(string part){try{if(File.Exists(part))File.Delete(part);}catch(IOException){}catch(UnauthorizedAccessException){}}
  static void Write(Writer w,BlockingCollection<Block> free,IngestJob job){
   FileStream output=null;string part=null,final=null;bool failed=false;long done=0;
   foreach(Packet p in w.Queue.GetConsumingEnumerable()){
    try{
     switch(p.Kind){
      case Kind.Open:
       failed=false;done=0;final=Disk(w.Target.Folder,p.File.Relative);part=final+Part;output=null;
       if(File.Exists(final))throw new IOException("Já existe um arquivo diferente com este nome no destino.");
       output=new FileStream(part,FileMode.Create,FileAccess.Write,FileShare.None,1<<16);
       if(p.File.Size>0){output.SetLength(p.File.Size);}break;
      case Kind.Data:
       if(!failed){output.Write(p.Block.Data,0,p.Block.Count);done+=p.Block.Count;}
       Interlocked.Add(ref w.Target.Copied,p.Block.Count);break;
      case Kind.Close:
       if(failed)break;
       // Flush(true) waits for the disk, so the read-back below finds the real bytes.
       output.Flush(true);output.Dispose();output=null;
       if(new FileInfo(part).Length!=p.File.Size)throw new IOException("Tamanho gravado diferente do cartão.");
       File.SetLastWriteTimeUtc(part,p.File.Modified);File.Move(part,final);break;
      case Kind.Abort:
       if(output!=null){output.Dispose();output=null;}if(!failed)Discard(part);break;
     }
    }catch(Exception e){
     if(output!=null){try{output.Dispose();}catch(IOException){}output=null;}
     if(!failed){failed=true;w.Target.Fail(p.File.Relative,"Gravação",e.Message);if(p.Kind!=Kind.Open)Discard(part);}
    }finally{
     if(p.Block!=null&&Interlocked.Decrement(ref p.Block.Users)==0)free.Add(p.Block);
    }
   }
   if(output!=null)output.Dispose();
  }

  // ---- Verification ----------------------------------------------------------------------------
  string HashOf(string path,Action<int> progress,out long size,out bool uncached){
   byte[] buffer=new byte[DiskReader.Block];XxHash64 hash=new XxHash64();size=0;
   using(DiskReader reader=new DiskReader(path)){
    uncached=reader.Uncached;int n;
    while((n=reader.Read(buffer))>0){Gate();hash.Add(buffer,0,n);size+=n;progress(n);}
   }
   return hash.Hex;
  }
  void Verify(IngestJob job){
   List<Thread> threads=new List<Thread>();
   foreach(IngestTarget target in job.Targets){
    IngestTarget t=target;t.Phase=IngestPhase.Verifying;
    Thread thread=new Thread(delegate(){
     try{
      foreach(CardFile f in job.Card.Files){
       Gate();if(t.Bad(f.Relative)){Interlocked.Add(ref t.Verified,f.Size);continue;}
       string path=Disk(t.Folder,f.Relative);
       try{
        if(job.Mode==IngestMode.Fast){
         FileInfo file=new FileInfo(path);if(!file.Exists||file.Length!=f.Size)throw new IOException("Tamanho diferente do cartão.");
         Interlocked.Add(ref t.Verified,f.Size);continue;
        }
        job.Current=f.Relative;long size;bool uncached;
        string hash=HashOf(path,delegate(int n){Interlocked.Add(ref t.Verified,n);},out size,out uncached);
        if(!uncached)t.CacheUsed=true;
        if(size!=f.Size||hash!=f.Hash){
         // A copy proved wrong never keeps the clip's name, and the next attempt replaces it.
         File.Delete(path+Part);File.Move(path,path+Part);
         throw new IOException("Conteúdo diferente do cartão (xxHash64).");
        }
       }catch(Exception e){if(!(e is IOException)&&!(e is UnauthorizedAccessException))throw;t.Fail(f.Relative,"Verificação",e.Message);}
      }
     }catch(OperationCanceledException){}
     catch(Exception e){t.Fail("","Verificação",e.Message);}
    }){IsBackground=true,Name="ingest-verify"};
    threads.Add(thread);thread.Start();
   }
   foreach(Thread thread in threads)thread.Join();
  }
  // A failing card can return different bytes each time: compare a second reading with the first.
  void Reread(IngestJob job){
   foreach(CardFile f in job.Card.Files){
    Gate();if(f.Hash==null)continue;job.Current=f.Relative;
    try{
     long size;bool uncached;string hash=HashOf(Disk(job.Card.Root,f.Relative),delegate(int n){Interlocked.Add(ref job.Reread,n);},out size,out uncached);
     if(hash!=f.Hash)throw new IOException("O cartão devolveu outro conteúdo na segunda leitura. O cartão ou o leitor pode estar com defeito.");
    }catch(Exception e){if(!(e is IOException)&&!(e is UnauthorizedAccessException))throw;foreach(IngestTarget t in job.Targets)t.Fail(f.Relative,"Segunda leitura",e.Message);}
   }
  }
  static string Own(IngestJob job,string folder,string extension){
   HashSet<string> card=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(CardFile f in job.Card.Files)card.Add(f.Relative);
   string stem=Path.GetFileName(folder),name=stem+extension;for(int n=2;card.Contains(name);n++)name=stem+"_"+n+extension;
   return Path.Combine(folder,name);
  }
  void Close(IngestJob job,IngestTarget t){
   try{
    List<CardFile> good=new List<CardFile>();foreach(CardFile f in job.Card.Files)if(!t.Bad(f.Relative))good.Add(f);
    if(job.Mode!=IngestMode.Fast&&good.Count>0){
     File.WriteAllText(Own(job,t.Folder,".xxh"),Manifest.List(good),new UTF8Encoding(false));
     File.WriteAllText(Own(job,t.Folder,".mhl"),Manifest.Mhl(good,job.Operator,job.Started,job.Finished,Release.Version),new UTF8Encoding(false));
    }
    File.WriteAllText(Own(job,t.Folder,"_relatorio.html"),IngestReport.Html(job,t),new UTF8Encoding(false));
    // The marker stays while something is missing, so the same card can resume into this folder.
    if(t.ErrorCount==0)File.Delete(Path.Combine(t.Folder,Marker));
   }catch(Exception e){if(!(e is IOException)&&!(e is UnauthorizedAccessException))throw;t.Fail("","Relatório",e.Message);}
  }

  // ---- Checking a folder that was copied earlier ------------------------------------------------
  public class FolderCheck {public int Files,Good;public List<IngestError> Errors=new List<IngestError>();public string List;public long Done,Total;}
  public static string FindList(string folder){
   foreach(string pattern in new string[]{"*.xxh","*.mhl"}){string[] found=Directory.GetFiles(folder,pattern);if(found.Length>0){Array.Sort(found,StringComparer.OrdinalIgnoreCase);return found[0];}}
   return null;
  }
  public void Check(string folder,FolderCheck result){
   string list=FindList(folder);if(list==null)throw new FileNotFoundException("Não há lista .xxh nem .mhl nesta pasta.");
   result.List=Path.GetFileName(list);
   List<CardFile> files=Manifest.Parse(File.ReadAllText(list,Encoding.UTF8),list.EndsWith(".mhl",StringComparison.OrdinalIgnoreCase));
   if(files.Count==0)throw new InvalidDataException("A lista "+result.List+" está vazia.");
   foreach(CardFile f in files){FileInfo info=new FileInfo(Disk(folder,f.Relative));if(info.Exists)result.Total+=info.Length;}
   result.Files=files.Count;
   foreach(CardFile f in files){
    Gate();string path=Disk(folder,f.Relative);
    try{
     if(!File.Exists(path))throw new FileNotFoundException("Arquivo ausente.");
     long size;bool uncached;string hash=HashOf(path,delegate(int n){Interlocked.Add(ref result.Done,n);},out size,out uncached);
     if(hash!=f.Hash)throw new IOException("Conteúdo diferente da lista.");
     result.Good++;
    }catch(Exception e){if(!(e is IOException)&&!(e is UnauthorizedAccessException))throw;result.Errors.Add(new IngestError{File=f.Relative,Step="Conferência",Message=e.Message});}
   }
  }
 }

 public static class Release {public const string Version="0.10.2";}

 public static class IngestReport {
  static string E(object value){return SecurityElement.Escape(value==null?"":value.ToString());}
  static string Mode(IngestMode mode){return mode==IngestMode.Fast?"Rápida • só tamanhos, conteúdo não verificado":mode==IngestMode.Safe?"Segura • relida no destino, xxHash64":"Dupla • relida no destino e no cartão, xxHash64";}
  public static string Html(IngestJob job,IngestTarget t){
   bool ok=t.ErrorCount==0;string result=!ok?"Com erros":job.Mode==IngestMode.Fast?"Copiado, sem verificação":"Verificado";
   StringBuilder s=new StringBuilder("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Ingest "+E(job.Card.Name)+"</title><style>body{font:14px 'Segoe UI',Arial,sans-serif;color:#1b2430;margin:40px;max-width:1000px}h1{font-size:22px;margin:0 0 4px}.r{font-weight:600;color:"+(ok?(job.Mode==IngestMode.Fast?"#8a5a00":"#1c7a4b"):"#b3362d")+"}table{border-collapse:collapse;width:100%;margin:18px 0}td,th{text-align:left;padding:5px 10px 5px 0;border-bottom:1px solid #dde3ea;vertical-align:top}th{color:#5a6675;font-weight:600}td.n{text-align:right;font-variant-numeric:tabular-nums}code{font:12px Consolas,monospace}</style></head><body>");
   s.Append("<h1>").Append(E(job.Card.Name)).Append("</h1><div class=\"r\">").Append(result).Append("</div><table>");
   Action<string,object> row=delegate(string k,object v){if(v!=null&&v.ToString()!="")s.Append("<tr><th>").Append(E(k)).Append("</th><td>").Append(E(v)).Append("</td></tr>");};
   row("Data",job.Started.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss"));row("Duração",(job.Finished-job.Started).ToString(@"hh\:mm\:ss"));row("Origem",job.Card.Root);row("Destino",t.Folder);
   row("Conteúdo",job.Card.Files.Count+" arquivos • "+job.Card.Clips.Count+" clipes • "+IngestEngine.Size(job.Card.Bytes));row("Modo",Mode(job.Mode));
   row("Operador",job.Operator);row("Câmera",job.Camera);row("Observações",job.Notes);
   if(t.CacheUsed)row("Atenção","Este destino não aceitou leitura sem cache: parte da conferência pode ter vindo da memória do Windows.");
   s.Append("</table>");
   if(!ok){s.Append("<h2>Erros</h2><table><tr><th>Arquivo</th><th>Etapa</th><th>Motivo</th></tr>");lock(t.Errors)foreach(IngestError x in t.Errors)s.Append("<tr><td>").Append(E(x.File)).Append("</td><td>").Append(E(x.Step)).Append("</td><td>").Append(E(x.Message)).Append("</td></tr>");s.Append("</table>");}
   s.Append("<table><tr><th>Arquivo</th><th>Bytes</th><th>xxHash64</th></tr>");
   foreach(CardFile f in job.Card.Files)s.Append("<tr><td>").Append(E(f.Relative)).Append(t.Bad(f.Relative)?" (falhou)":"").Append("</td><td class=\"n\">").Append(f.Size.ToString("N0",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))).Append("</td><td><code>").Append(job.Mode==IngestMode.Fast||t.Bad(f.Relative)?"—":f.Hash).Append("</code></td></tr>");
   return s.Append("</table></body></html>").ToString();
  }
 }

 public class VolumeInfo {
  public string Root,Label,Format;public long Total,Free;public bool Removable,Network;
  public string Key {get{return Root+"|"+Label+"|"+Total;}}
 }
 public static class Volumes {
  [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]static extern bool GetDiskFreeSpaceEx(string folder,out ulong available,out ulong total,out ulong free);
  // Free bytes for this user at any folder, UNC shares included; -1 when unknown.
  public static long Free(string folder){
   try{ulong available,total,free;if(GetDiskFreeSpaceEx(folder.TrimEnd('\\')+"\\",out available,out total,out free))return (long)Math.Min(available,(ulong)Int64.MaxValue);return -1;}
   catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   try{return new DriveInfo(folder).AvailableFreeSpace;}catch(Exception){return -1;}
  }
  // May block for seconds on a sleeping disk or a dead share: call it from a worker thread.
  public static List<VolumeInfo> Cards(){
   List<VolumeInfo> list=new List<VolumeInfo>();
   foreach(DriveInfo d in DriveInfo.GetDrives()){
    try{
     if(d.DriveType!=DriveType.Removable&&d.DriveType!=DriveType.CDRom&&!(d.DriveType==DriveType.Fixed&&LooksLikeCard(d.RootDirectory.FullName)))continue;
     if(!d.IsReady)continue;
     list.Add(new VolumeInfo{Root=d.RootDirectory.FullName,Label=d.VolumeLabel,Format=d.DriveFormat,Total=d.TotalSize,Free=d.AvailableFreeSpace,Removable=true});
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return list;
  }
  // Readers for CFexpress, SxS and P2 often present the card as a fixed disk.
  static bool LooksLikeCard(string root){
   if(String.Equals(root,Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase))return false;
   foreach(string name in new string[]{"DCIM","PRIVATE","XDROOT","BPAV","CONTENTS","M4ROOT"})if(Directory.Exists(Path.Combine(root,name)))return true;
   return false;
  }
 }

 // Every ingest made on this computer, and the last choices of the operator.
 public static class IngestStore {
  static readonly object gate=new object();
  static string PathOf(string name){return Path.Combine(Path.GetDirectoryName(Settings.Location),name);}
  internal static T Load<T>(string name) where T:new(){
   string path=PathOf(name);if(!File.Exists(path))return new T();
   try{using(XmlReader r=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))return (T)new XmlSerializer(typeof(T)).Deserialize(r);}
   catch(InvalidOperationException){
    // Unreadable file: keep it aside instead of overwriting it with an empty one.
    string aside=path+"."+DateTime.Now.ToString("yyyyMMddHHmmss")+".ilegivel";File.Move(path,aside);Log.Write("Arquivo ilegível guardado em "+aside);return new T();
   }
  }
  internal static void Save<T>(string name,T value){
   string path=PathOf(name),temp=path+"."+Guid.NewGuid().ToString("N");Directory.CreateDirectory(Path.GetDirectoryName(path));
   try{using(Stream s=File.Create(temp))new XmlSerializer(typeof(T)).Serialize(s,value);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
   finally{if(File.Exists(temp))File.Delete(temp);}
  }
  public static List<IngestRecord> History(){lock(gate)return Load<List<IngestRecord>>("ingest-historico.xml");}
  public static void Add(IngestRecord record){lock(gate){List<IngestRecord> all=Load<List<IngestRecord>>("ingest-historico.xml");all.Add(record);Save("ingest-historico.xml",all);}}
  public static IngestSettings Options(){lock(gate)return Load<IngestSettings>("ingest.xml");}
  public static void Save(IngestSettings settings){lock(gate)Save("ingest.xml",settings);}
  public static IngestRecord Record(IngestJob job){
   IngestRecord r=new IngestRecord{When=job.Started.ToLocalTime(),Card=job.Card.Name,Fingerprint=job.Card.Fingerprint,Source=job.Card.Root,Folder=job.Folder,Camera=job.Camera,Operator=job.Operator,Notes=job.Notes,Mode=job.Mode.ToString(),Result=job.Outcome,
    Files=job.Card.Files.Count,Clips=job.Card.Clips.Count,Bytes=job.Card.Bytes,Seconds=(job.Finished-job.Started).TotalSeconds,Complete=job.Ok,Verified=job.Verified};
   foreach(IngestTarget t in job.Targets)r.Destinations.Add(new IngestDestinationRecord{Path=t.Folder,Ok=t.ErrorCount==0&&job.Message=="",Errors=t.ErrorCount});
   return r;
  }
 }
}
