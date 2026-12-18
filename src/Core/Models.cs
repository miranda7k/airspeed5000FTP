using System;
using System.Collections.Generic;
using System.IO;
namespace AirSpeed {
 public class FileEntry {
  public string Name {get;set;} public string Path {get;set;} public long? Size {get;set;} public DateTime? Modified {get;set;} public bool Directory {get;set;}
  public string Extension {get {return System.IO.Path.GetExtension(Name);}}
  public Dictionary<string,string> Metadata {get;private set;}
  public FileEntry(){Metadata=new Dictionary<string,string>();}
 }
 public interface IMetadataProvider { void Enrich(FileEntry entry); }
 public interface IFtpClient {
  List<FileEntry> List(string path);
  long Size(string path);
  void Download(string remote,string local,long offset,TransferControl control);
  void Upload(string local,string remote,TransferControl control);
 }
 public class TransferControl {
  volatile bool cancelled; readonly object gate=new object(); Action activeAbort;
  public bool Cancelled {get{return cancelled;}set{Action abort=null;lock(gate){cancelled=value;if(value)abort=activeAbort;}if(abort!=null){try{abort();}catch{}}}}
  public void WithAbort(Action abort,Action operation){
   lock(gate){Check();activeAbort=abort;}
   try{Check();operation();Check();}catch{Check();throw;}finally{lock(gate){activeAbort=null;}}
  }
  public Action<string> Stage;
  public Action<long> Memory;
  public void Report(string stage){Check();if(Stage!=null)Stage(stage);}
  public Action<long,long> Progress;
  public void Check(){if(Cancelled)throw new OperationCanceledException();}
 }
 public interface IClipAssociation { int Rank(FileEntry file,ClipData clip); }
 public class FileStemAssociation:IClipAssociation {
  public int Rank(FileEntry file,ClipData clip){return System.IO.Path.GetFileNameWithoutExtension(file.Name)==clip.Id?0:-1;}
 }
 public class AirSpeedAssociation:IClipAssociation {
  public int Rank(FileEntry file,ClipData clip){
   string stem=System.IO.Path.GetFileNameWithoutExtension(file.Name);
   if(stem==clip.Id)return 0;
   if(clip.Get("ID")!=""&&(stem==clip.Get("ID")||file.Name==clip.Get("ID")))return 1;
   if(clip.Get("Name")!=""&&(stem==clip.Get("Name")||file.Name==clip.Get("Name")))return 2;
   return -1;
  }
 }
 public class ClipData {
  public string Id;
  public Dictionary<string,string> Fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  public string Get(string key){string value;return Fields.TryGetValue(key,out value)?value:"";}
 }
 public static class ClipLookup {
  public static List<string> DirectIds(IEnumerable<FileEntry> files){List<string> ids=new List<string>();foreach(FileEntry file in files){if(file.Directory)continue;string id=System.IO.Path.GetFileNameWithoutExtension(file.Name);if(System.Text.RegularExpressions.Regex.IsMatch(id,@"^[0-9]+_[0-9]+$")&&!ids.Contains(id))ids.Add(id);}return ids;}
 }
 public class ClipRow {
  public FileEntry File; public ClipData Clip;public string Association="Sem correspondência";
  public string Name {get {return File!=null&&File.Directory?File.Name:Clip!=null&&!String.IsNullOrWhiteSpace(Clip.Get("Name"))?Clip.Get("Name"):"Nome indisponível";}}
  public string VideoId {get {return Clip==null?"":Clip.Get("ID");}}
  public string Type {get {return (File==null?"API":File.Directory?"Pasta":File.Extension==""?"Sem extensão":File.Extension.TrimStart('.').ToUpperInvariant())+(Clip!=null&&Clip.Get("Codec")!=""?" · "+Clip.Get("Codec"):"");}}
  public string RecordingState {get{if(File!=null&&File.Directory)return "";string value=Clip==null?"":Clip.Get("IngestStatus");if(String.IsNullOrWhiteSpace(value))value="Estado indisponível";if(value.Equals("Recording",StringComparison.OrdinalIgnoreCase)||value.Equals("Ingesting",StringComparison.OrdinalIgnoreCase)||value.Equals("Capturing",StringComparison.OrdinalIgnoreCase))value="Gravando";if(value.Trim().Equals("Done",StringComparison.OrdinalIgnoreCase)||value.Equals("Complete",StringComparison.OrdinalIgnoreCase)||value.Equals("Completed",StringComparison.OrdinalIgnoreCase))value="Concluída";return value+(File==null?" • aguardando FTP":"");}}
  public string Creation {get {return Clip!=null&&Clip.Get("CreationDate")!=""?Clip.Get("CreationDate"):File!=null&&File.Modified.HasValue?File.Modified.Value.ToString("u"):"";}}
 }
 public static class ClipJoin {
  // Recompute from all cached clips: a later result can make an early name match ambiguous.
  public static void Reconcile(IEnumerable<ClipRow> rows,IEnumerable<ClipData> clips,IClipAssociation strategy){
   foreach(ClipRow row in rows){row.Clip=null;row.Association="Sem correspondência";if(row.File==null||row.File.Directory)continue;
    int best=int.MaxValue;ClipData selected=null;bool ambiguous=false;
    foreach(ClipData clip in clips){int rank=strategy.Rank(row.File,clip);if(rank<0)continue;if(rank<best){best=rank;selected=clip;ambiguous=false;}else if(rank==best&&selected.Id!=clip.Id)ambiguous=true;}
    if(ambiguous)row.Association="Ambígua: mais de um clipe corresponde";
    else if(selected!=null){row.Clip=selected;row.Association=best==0?"ID interno":best==1?"Video ID":"Nome exato";}
   }
  }
  public static void Apply(IEnumerable<ClipRow> rows,ClipData clip,IClipAssociation strategy){Reconcile(rows,new ClipData[]{clip},strategy);}
 }
 public class TransferSnapshot {
  public long? Total; public bool Estimated; public int Percent; public double Speed; public double? Remaining;
  public static TransferSnapshot Create(long done,long responseTotal,long? inventoryTotal,long offset,double seconds){
   TransferSnapshot result=new TransferSnapshot();
   result.Estimated=responseTotal<=0&&inventoryTotal.HasValue&&inventoryTotal.Value>0;
   result.Total=responseTotal>0?(long?)responseTotal:result.Estimated?inventoryTotal:null;
   TransferMeter meter=new TransferMeter(offset);result.Speed=meter.BytesPerSecond(done,seconds);
   result.Percent=result.Total.HasValue?(int)Math.Min(99,Math.Max(0,done*100.0/result.Total.Value)):-1;
   result.Remaining=result.Total.HasValue&&done<result.Total.Value?meter.SecondsRemaining(done,result.Total.Value,seconds):null;
   return result;
  }
 }
 public class TransferMeter {
  readonly long offset;
  public TransferMeter(long start){offset=start;}
  public double BytesPerSecond(long transferred,double elapsedSeconds){return elapsedSeconds>0?Math.Max(0,transferred-offset)/elapsedSeconds:0;}
  public double? SecondsRemaining(long transferred,long total,double elapsedSeconds){double speed=BytesPerSecond(transferred,elapsedSeconds);return total>=0&&speed>0?(double?)Math.Max(0,(total-transferred)/speed):null;}
 }
}
