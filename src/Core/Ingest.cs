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
  // Video ID suggested for a clip: unique in the batch, up to 32 ASCII characters.
  public static string VideoId(string card,string clip,ICollection<string> taken){
   string stem=Safe(Path.GetFileNameWithoutExtension(clip.Substring(clip.LastIndexOf('\\')+1))),head=Safe(card);
   string id=head==""||stem.StartsWith(head,StringComparison.OrdinalIgnoreCase)?stem:head+"_"+stem;
   if(id=="")id="CLIPE";
   if(id.Length>32)id=stem.Length>=32?stem.Substring(stem.Length-32):head.Substring(0,Math.Max(0,31-stem.Length))+"_"+stem;
   id=id.Trim('_','-').ToUpperInvariant();string result=id;
   for(int n=2;taken.Contains(result);n++){string end="_"+n;result=id.Substring(0,Math.Min(id.Length,32-end.Length))+end;}
   taken.Add(result);return result;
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
   s.Append("    <tool>AirSpeed FTP ").Append(version).Append("</tool>\n    <startdate>").Append(started.ToString(iso)).Append("</startdate>\n    <finishdate>").Append(finished.ToString(iso)).Append("</finishdate>\n  </creatorinfo>\n");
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
 public class IngestSettings {
  public List<string> Destinations=new List<string>();
  public string Operator="",Camera="",Template=IngestNames.Default,ProfileId="",Mode="Safe";
  public int Counter=1;
 }

 // ---- MultiRez check-in through the AirSpeed ----------------------------------------------------
 // State names below are the ones the AirSpeed API guide lists for ProxyStatus, TransferStatus and TransferInfo.
 public class InterplayStatus {public string Proxy="",ProxyPercent="",Transfer="",State="",Error="";public int Percent=-1;}
 public enum InterplayAction {Wait,CreateProxy,Transfer,Done,Fail}
 public class InterplayStep {public InterplayAction Action;public string Text;public bool ProxyDone,TransferActive,TransferDone;public int Percent=-1;}
 public class InterplayOptions {public bool Proxy=true,Transfer=true;public int GraceSeconds=30;}
 public static class InterplayPlanner {
  static bool Is(string value,string expected){return String.Equals((value??"").Trim(),expected,StringComparison.OrdinalIgnoreCase);}
  // Decides the next step from what the AirSpeed reports. Commands are sent once, and only after giving
  // the FTP folder's own automation (auto-ingest / generate proxy) time to act.
  public static InterplayStep Next(InterplayStatus s,InterplayOptions o,double seconds,bool proxyAsked,bool transferAsked){
   InterplayStep step=new InterplayStep{Action=InterplayAction.Wait};
   bool late=seconds>=o.GraceSeconds;
   bool proxyFailed=Is(s.Proxy,"Failed");
   step.ProxyDone=Is(s.Proxy,"Completed");
   bool failed=Is(s.Transfer,"Transfer Error")||Is(s.State,"Error")||Is(s.State,"Cancelled");
   step.TransferDone=!failed&&(Is(s.Transfer,"Transfer Done")||Is(s.State,"Completed"));
   step.TransferActive=!step.TransferDone&&!failed&&(Is(s.Transfer,"Transferring Out")||Is(s.Transfer,"Transfer Request")||Is(s.Transfer,"Transfer Paused")||Is(s.State,"Running")||Is(s.State,"Pending")||Is(s.State,"Paused"));
   step.Percent=s.Percent;
   if(failed){step.Action=InterplayAction.Fail;step.Text="Transferência ao Interplay falhou"+(String.IsNullOrEmpty(s.Error)?".":": "+s.Error);return step;}
   if(o.Proxy&&proxyFailed){step.Action=InterplayAction.Fail;step.Text="O AirSpeed não gerou o proxy H.264. Sem ele o clipe fica só em alta.";return step;}
   if(step.TransferDone&&(!o.Proxy||step.ProxyDone)){step.Action=InterplayAction.Done;step.Text=o.Proxy?"Alta e proxy prontos • transferência ao Interplay concluída":"Transferência ao Interplay concluída, sem proxy";return step;}
   if(o.Proxy&&!step.ProxyDone){
    if(late&&!proxyAsked&&(Is(s.Proxy,"No Proxy")||Is(s.Proxy,""))){step.Action=InterplayAction.CreateProxy;step.Text="Pedindo o proxy H.264 ao AirSpeed…";return step;}
    step.Text=Is(s.Proxy,"Transcoding")?"Gerando proxy H.264"+(String.IsNullOrEmpty(s.ProxyPercent)?"…":" • "+s.ProxyPercent):"Aguardando o proxy H.264…";return step;
   }
   if(step.TransferActive){step.Text="Transferindo ao Interplay"+(s.Percent>=0?" • "+s.Percent+"%":"…");return step;}
   if(o.Transfer&&late&&!transferAsked){step.Action=InterplayAction.Transfer;step.Text="Pedindo a transferência ao Interplay…";return step;}
   step.Text="Aguardando a transferência ao Interplay…";return step;
  }
 }
}
