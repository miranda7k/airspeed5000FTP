using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AirSpeed {
 // Fast: sizes only. Safe: every destination is read back and compared. Double: the card is read a second time too.
 public enum IngestMode {Fast,Safe,Double}
 public enum IngestPhase {Waiting,Copying,Verifying,Rereading,Writing,Done,Failed,Cancelled}

 // xxHash64 (seed 0), streaming. Public algorithm by Yann Collet; output checked against reference vectors.
 public sealed class XxHash64 {
  const ulong P1=11400714785074694791UL,P2=14029467366897019727UL,P3=1609587929392839161UL,P4=9650029242287828579UL,P5=2870177450012600261UL;
  ulong a,b,c,d,total;readonly byte[] tail=new byte[32];int held;
  public XxHash64(){unchecked{a=P1+P2;b=P2;c=0;d=0-P1;}}
  static ulong Left(ulong v,int n){return (v<<n)|(v>>(64-n));}
  static ulong Round(ulong acc,ulong lane){unchecked{return Left(acc+lane*P2,31)*P1;}}
  static ulong Merge(ulong acc,ulong lane){unchecked{return (acc^Round(0,lane))*P1+P4;}}
  void Stripe(byte[] data,int at){
   a=Round(a,BitConverter.ToUInt64(data,at));b=Round(b,BitConverter.ToUInt64(data,at+8));
   c=Round(c,BitConverter.ToUInt64(data,at+16));d=Round(d,BitConverter.ToUInt64(data,at+24));
  }
  public void Add(byte[] data,int offset,int count){
   total+=(ulong)count;int end=offset+count;
   if(held>0){
    int take=Math.Min(32-held,count);Buffer.BlockCopy(data,offset,tail,held,take);held+=take;offset+=take;
    if(held<32)return;
    Stripe(tail,0);held=0;
   }
   while(offset+32<=end){Stripe(data,offset);offset+=32;}
   held=end-offset;if(held>0)Buffer.BlockCopy(data,offset,tail,0,held);
  }
  public ulong Value {get{unchecked{
   ulong h;
   if(total>=32){h=Left(a,1)+Left(b,7)+Left(c,12)+Left(d,18);h=Merge(h,a);h=Merge(h,b);h=Merge(h,c);h=Merge(h,d);}
   else h=P5;
   h+=total;int i=0;
   for(;i+8<=held;i+=8)h=Left(h^Round(0,BitConverter.ToUInt64(tail,i)),27)*P1+P4;
   if(i+4<=held){h=Left(h^(BitConverter.ToUInt32(tail,i)*P1),23)*P2+P3;i+=4;}
   for(;i<held;i++)h=Left(h^(tail[i]*P5),11)*P1;
   h^=h>>33;h*=P2;h^=h>>29;h*=P3;h^=h>>32;return h;
  }}}
  public string Hex {get{return Value.ToString("x16");}}
  public static string Of(byte[] data){XxHash64 h=new XxHash64();h.Add(data,0,data.Length);return h.Hex;}
 }

 public class CardFile {public string Relative;public long Size;public DateTime Modified;public string Hash;}

 // What is on a card, read once before anything is written.
 public class CardScan {
  public string Root,Name,Camera="",Fingerprint="";
  public List<CardFile> Files=new List<CardFile>();
  public List<string> Folders=new List<string>();
  public List<string> Clips=new List<string>();
  public long Bytes;
  static readonly HashSet<string> Skipped=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"System Volume Information","$RECYCLE.BIN",".Trashes",".Spotlight-V100",".fseventsd",".TemporaryItems"};
  public static readonly HashSet<string> Video=new HashSet<string>(StringComparer.OrdinalIgnoreCase){".mxf",".mp4",".mov",".m4v",".mts",".m2ts",".avi",".mkv",".mpg",".mpeg",".3gp"};
  public static CardScan Read(string root,TransferControl token){
   CardScan scan=new CardScan{Root=Path.GetFullPath(root)};scan.Name=NameOf(scan.Root);
   scan.Walk(scan.Root,"",token);
   scan.Files.Sort(delegate(CardFile x,CardFile y){return String.CompareOrdinal(x.Relative,y.Relative);});
   StringBuilder id=new StringBuilder();
   foreach(CardFile f in scan.Files){
    scan.Bytes+=f.Size;
    // Two-second steps: FAT and exFAT keep times with that precision.
    id.Append(f.Relative.ToUpperInvariant()).Append('|').Append(f.Size).Append('|').Append(f.Modified.Ticks/20000000).Append('\n');
    if(IsClip(f.Relative))scan.Clips.Add(f.Relative);
   }
   scan.Fingerprint=scan.Files.Count==0?"":XxHash64.Of(Encoding.UTF8.GetBytes(id.ToString()));
   scan.Camera=Detect(scan.Files);
   return scan;
  }
  public static string NameOf(string root){
   string name="";
   if(String.Equals(Path.GetPathRoot(root),root,StringComparison.OrdinalIgnoreCase)){
    try{name=new DriveInfo(root).VolumeLabel;}catch(Exception e){if(!(e is IOException)&&!(e is UnauthorizedAccessException)&&!(e is ArgumentException)&&!(e is SecurityException))throw;}
    if(String.IsNullOrEmpty(name))name="CARTAO_"+root.Substring(0,1);
   }else name=Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar));
   return name;
  }
  // Errors stop the scan: a folder that cannot be read must never be left out in silence.
  void Walk(string folder,string relative,TransferControl token){
   token.Check();
   foreach(FileInfo f in new DirectoryInfo(folder).GetFiles())
    Files.Add(new CardFile{Relative=relative+f.Name,Size=f.Length,Modified=f.LastWriteTimeUtc});
   foreach(DirectoryInfo d in new DirectoryInfo(folder).GetDirectories()){
    if(relative==""&&Skipped.Contains(d.Name))continue;
    if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("A pasta "+relative+d.Name+" é um atalho para outro lugar. Copie a pasta de origem diretamente.");
    Folders.Add(relative+d.Name);Walk(d.FullName,relative+d.Name+"\\",token);
   }
  }
  // Media a journalist would send on: proxies, thumbnails and P2 audio files are part of another clip.
  public static bool IsClip(string relative){
   if(!Video.Contains(Path.GetExtension(relative))||relative.Substring(relative.LastIndexOf('\\')+1).StartsWith("._"))return false;
   string path="\\"+relative.ToUpperInvariant();
   foreach(string other in new string[]{"\\SUB\\","\\PROXY\\","\\PROXIES\\","\\CONTENTS\\AUDIO\\","\\THMBNL\\"})if(path.Contains(other))return false;
   return true;
  }
  static bool Any(List<CardFile> files,string pattern){Regex r=new Regex(pattern,RegexOptions.IgnoreCase);foreach(CardFile f in files)if(r.IsMatch(f.Relative))return true;return false;}
  // Recognised from the folder structure each maker writes, never from the content.
  static string Detect(List<CardFile> files){
   if(Any(files,@"(^|\\)M4ROOT\\"))return "Sony XAVC";
   if(Any(files,@"^XDROOT\\"))return "Sony XDCAM";
   if(Any(files,@"^BPAV\\"))return "Sony XDCAM EX";
   if(Any(files,@"^CONTENTS\\CLIPS\d+\\"))return "Canon XF";
   if(Any(files,@"^CONTENTS\\(VIDEO|CLIP)\\"))return "Panasonic P2";
   if(Any(files,@"\\?[^\\]+\.RDC\\"))return "RED";
   if(Any(files,@"\\BDMV\\STREAM\\"))return "AVCHD";
   if(Any(files,@"^DCIM\\\d{3}GOPRO\\"))return "GoPro";
   if(Any(files,@"^DCIM\\(DJI_|\d{3}MEDIA\\DJI_)"))return "DJI";
   if(Any(files,@"^DCIM\\\d{3}APPLE\\"))return "iPhone";
   if(Any(files,@"^DCIM\\\d{3}CANON\\"))return "Canon";
   if(Any(files,@"\.braw$"))return "Blackmagic";
   return "";
  }
 }

 public static class IngestNames {
  public const string Default="{data}_{contador}_{cartao}";
  // Letters, digits, _ and - only: the folder must survive every filesystem and tool on the way.
  public static string Safe(string value){
   StringBuilder s=new StringBuilder();
   foreach(char c in (value??"").Normalize(NormalizationForm.FormD)){
    if(CharUnicodeInfo.GetUnicodeCategory(c)==UnicodeCategory.NonSpacingMark)continue;
    if(c<128&&(Char.IsLetterOrDigit(c)||c=='_'||c=='-'))s.Append(c);
    else if(Char.IsWhiteSpace(c)||c=='.')s.Append('_');
   }
   return Regex.Replace(s.ToString(),"_{2,}","_").Trim('_','-');
  }
  // A backslash or slash in the template makes a subfolder; a value never does.
  public static string Folder(string template,string card,string operatorName,string camera,int counter,DateTime now){
   if(String.IsNullOrWhiteSpace(template))template=Default;
   List<string> levels=new List<string>();
   foreach(string part in template.Split('\\','/')){
    string text=part.Replace("{contador}",counter.ToString("000")).Replace("{cartao}",Safe(card)==""?"CARTAO":Safe(card)).Replace("{operador}",Safe(operatorName)).Replace("{camera}",Safe(camera))
     .Replace("{data}",now.ToString("yyyyMMdd")).Replace("{hora}",now.ToString("HHmm"));
    if(text.IndexOf('{')>=0||text.IndexOf('}')>=0)throw new FormatException("Modelo de pasta com campo desconhecido: "+part);
    text=Safe(text);if(text!="")levels.Add(DownloadNames.Clean(text));
   }
   if(levels.Count==0)throw new FormatException("O modelo de pasta ficou vazio.");
   if(levels.Count>4)throw new FormatException("Use até quatro níveis de pasta.");
   return String.Join("\\",levels.ToArray());
  }
 }

 // Checksum files other ingest tools can read: "hash *path" list and classic MHL.
 public static class Manifest {
  static string Slash(string relative){return relative.Replace('\\','/');}
  public static string List(IEnumerable<CardFile> files){
   StringBuilder s=new StringBuilder();
   foreach(CardFile f in files)if(f.Hash!=null)s.Append(f.Hash).Append(" *").Append(Slash(f.Relative)).Append('\n');
   return s.ToString();
  }
  public static string Mhl(IEnumerable<CardFile> files,string operatorName,DateTime started,DateTime finished,string version){
   const string iso="yyyy-MM-ddTHH:mm:ssZ";
   StringBuilder s=new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<hashlist version=\"1.1\">\n  <creatorinfo>\n");
   s.Append("    <name>").Append(SecurityElement.Escape(operatorName??"")).Append("</name>\n    <username>").Append(SecurityElement.Escape(Environment.UserName)).Append("</username>\n    <hostname>").Append(SecurityElement.Escape(Environment.MachineName)).Append("</hostname>\n");
   s.Append("    <tool>MM Central ").Append(version).Append("</tool>\n    <startdate>").Append(started.ToString(iso)).Append("</startdate>\n    <finishdate>").Append(finished.ToString(iso)).Append("</finishdate>\n  </creatorinfo>\n");
   foreach(CardFile f in files)if(f.Hash!=null)
    s.Append("  <hash>\n    <file>").Append(SecurityElement.Escape(Slash(f.Relative))).Append("</file>\n    <size>").Append(f.Size).Append("</size>\n    <lastmodificationdate>").Append(f.Modified.ToString(iso)).Append("</lastmodificationdate>\n    <xxhash64be>").Append(f.Hash).Append("</xxhash64be>\n    <hashdate>").Append(finished.ToString(iso)).Append("</hashdate>\n  </hash>\n");
   return s.Append("</hashlist>\n").ToString();
  }
  // Paths come from a file: anything that would leave the folder is refused.
  static string Inside(string path){
   path=path.Trim().Replace('/','\\');
   if(path==""||path[0]==(char)92||Path.IsPathRooted(path)||path.IndexOf(':')>=0||Array.IndexOf(path.Split('\\'),"..")>=0)throw new FormatException("Caminho inválido na lista: "+path);
   return path;
  }
  public static List<CardFile> Parse(string text,bool mhl){
   List<CardFile> files=new List<CardFile>();
   if(!mhl){
    foreach(string raw in text.TrimStart('\uFEFF').Split('\n')){
     string line=raw.TrimEnd('\r');if(line.Trim()==""||line.StartsWith(";")||line.StartsWith("#"))continue;
     Match m=Regex.Match(line,@"^\s*([0-9A-Fa-f]{16})\s+\*?(.+)$");
     if(!m.Success)throw new FormatException("Linha não reconhecida. São aceitas listas xxHash64.");
     files.Add(new CardFile{Hash=m.Groups[1].Value.ToLowerInvariant(),Relative=Inside(m.Groups[2].Value),Size=-1});
    }
    return files;
   }
   XmlDocument doc=new XmlDocument{XmlResolver=null};
   using(XmlReader reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))doc.Load(reader);
   foreach(XmlNode node in doc.SelectNodes("//hash")){
    XmlNode hash=node["xxhash64be"],file=node["file"],size=node["size"];long bytes;
    if(hash==null||file==null)throw new FormatException("O MHL não usa xxHash64.");
    files.Add(new CardFile{Hash=hash.InnerText.Trim().ToLowerInvariant(),Relative=Inside(file.InnerText),Size=size!=null&&Int64.TryParse(size.InnerText,out bytes)?bytes:-1});
   }
   return files;
  }
 }

 public class IngestDestinationRecord {public string Path="";public bool Ok;public int Errors;}
 public class IngestRecord {
  public DateTime When;public string Card="",Fingerprint="",Source="",Folder="",Camera="",Operator="",Notes="",Mode="",Result="";
  public int Files,Clips;public long Bytes;public double Seconds;public bool Complete,Verified;
  public List<IngestDestinationRecord> Destinations=new List<IngestDestinationRecord>();
 }
 // Everything that a kind of ingest repeats, under a name: the copy of the card, and where the check-in goes. Never a user nor a password.
 public class IngestPreset {
  public string Name="",Camera="",Template="",Mode="";public List<string> Destinations=new List<string>();
  // The check-in half is empty until it is saved in the check-in window.
  public string Server="",Root="",Folder="",Bin="";
  public bool Copies {get{return Template!="";}}
  public bool ChecksIn {get{return Server!=""&&Bin!="";}}
  // The folder of the Interplay without the name of the workgroup.
  public string Place {get{int at=Bin.IndexOf("://");at=at<0?-1:Bin.IndexOf('/',at+3);return Uri.UnescapeDataString(at<0?Bin:Bin.Substring(at+1)).TrimEnd('/');}}
  public override string ToString(){return Name;}
  public static string Clean(string name){name=Regex.Replace(name??"",@"[\s\x00-\x1f]+"," ").Trim();if(name=="")throw new ArgumentException("Dê um nome ao preset.");return name.Length>60?name.Substring(0,60).Trim():name;}
 }
 public class IngestSettings {
  public List<IngestPreset> Presets=new List<IngestPreset>();public string Preset="";
  public IngestPreset Find(string name){return Presets.Find(delegate(IngestPreset p){return String.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase);});}
  public List<string> Destinations=new List<string>();
  public string Operator="",Camera="",Template=IngestNames.Default,Mode="Safe";
  public int Counter=1;
  // Check-ins converted and copied at the same time.
  public const int MostTogether=6;public int Together=4;
 }
}
