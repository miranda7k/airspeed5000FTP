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
 public enum MatchKey { ExactName, WithoutExtension, NameAndSize }
 public class Comparison {
  public string Name {get;set;} public string Group {get;set;} public string Detail {get;set;}
  public long? AirSpeedSize {get;set;} public long? OtherSize {get;set;}
 }
 public static class CrossCheck {
  static string Key(FileEntry e,MatchKey key){return (key==MatchKey.WithoutExtension?System.IO.Path.GetFileNameWithoutExtension(e.Name):e.Name)+(key==MatchKey.NameAndSize?"|"+(e.Size.HasValue?e.Size.Value.ToString(System.Globalization.CultureInfo.InvariantCulture):"?"):"");}
  public static List<Comparison> Compare(IEnumerable<FileEntry> left,IEnumerable<FileEntry> right,MatchKey key){
   Dictionary<string,List<FileEntry>> a=Index(left,key),b=Index(right,key); SortedSet<string> keys=new SortedSet<string>(a.Keys,StringComparer.Ordinal); keys.UnionWith(b.Keys); List<Comparison> result=new List<Comparison>();
   foreach(string k in keys){List<FileEntry> x,y;a.TryGetValue(k,out x);b.TryGetValue(k,out y); FileEntry l=x==null?null:x[0],r=y==null?null:y[0];
    Comparison c=new Comparison();c.Name=l==null?r.Name:l.Name;c.AirSpeedSize=l==null?null:l.Size;c.OtherSize=r==null?null:r.Size;
    if(l==null)c.Group="Só na outra fonte";else if(r==null)c.Group="Só no AirSpeed";else if(x.Count!=1||y.Count!=1){c.Group="Em ambos, divergentes";c.Detail="Chave duplicada: comparação ambígua";}
    else if(!l.Size.HasValue||!r.Size.HasValue||!l.Modified.HasValue||!r.Modified.HasValue){c.Group="Em ambos, divergentes";c.Detail="Metadados incompletos; igualdade não confirmada";}
    else if(l.Size!=r.Size||l.Modified!=r.Modified)c.Group="Em ambos, divergentes";else c.Group="Em ambos, iguais";
    result.Add(c);
   }return result;
  }
  static Dictionary<string,List<FileEntry>> Index(IEnumerable<FileEntry> entries,MatchKey key){Dictionary<string,List<FileEntry>> d=new Dictionary<string,List<FileEntry>>(StringComparer.Ordinal);foreach(FileEntry e in entries){if(e.Directory)continue;string k=Key(e,key);if(!d.ContainsKey(k))d[k]=new List<FileEntry>();d[k].Add(e);}return d;}
 }
}
