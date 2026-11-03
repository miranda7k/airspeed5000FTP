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
  public volatile bool Cancelled;
  public Action<long,long> Progress;
  public void Check(){if(Cancelled)throw new OperationCanceledException();}
 }
 public interface IClipAssociation { string ClipId(FileEntry file); }
 public class FileStemAssociation:IClipAssociation {
  public string ClipId(FileEntry file){return System.IO.Path.GetFileNameWithoutExtension(file.Name);}
 }
 public class ClipData {
  public string Id;
  public Dictionary<string,string> Fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  public string Get(string key){string value;return Fields.TryGetValue(key,out value)?value:"";}
 }
 public class ClipRow {
  public FileEntry File; public ClipData Clip;
  public string Name {get {return Clip!=null&&Clip.Get("Name")!=""?Clip.Get("Name"):File!=null?File.Name:Clip.Id;}}
  public string VideoId {get {return Clip==null?"":Clip.Get("ID");}}
  public string Type {get {return (File==null?"API":File.Extension.TrimStart('.').ToUpperInvariant())+(Clip!=null&&Clip.Get("Codec")!=""?" · "+Clip.Get("Codec"):"");}}
  public string Creation {get {return Clip!=null&&Clip.Get("CreationDate")!=""?Clip.Get("CreationDate"):File!=null&&File.Modified.HasValue?File.Modified.Value.ToString("u"):"";}}
 }
 public static class ClipJoin {
  public static void Apply(IEnumerable<ClipRow> rows,ClipData clip,IClipAssociation strategy){foreach(ClipRow row in rows)if(row.File!=null&&!row.File.Directory&&strategy.ClipId(row.File)==clip.Id)row.Clip=clip;}
 }
 public class TransferMeter {
  readonly long offset;
  public TransferMeter(long start){offset=start;}
  public double BytesPerSecond(long transferred,double elapsedSeconds){return elapsedSeconds>0?Math.Max(0,transferred-offset)/elapsedSeconds:0;}
  public double? SecondsRemaining(long transferred,long total,double elapsedSeconds){double speed=BytesPerSecond(transferred,elapsedSeconds);return total>=0&&speed>0?(double?)Math.Max(0,(total-transferred)/speed):null;}
 }
}
