using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MmIe.Core.Export;
using MmIe.Core.Interplay;
using MmIe.Core.Modelo;

namespace AirSpeed {
 // Interplay choices of this computer. The password is never stored.
 public class InterplayServer {
  // Name = Interplay Engine; Host and Backup = machines that run Interplay Web Services for it.
  public string Name="",Host="",Backup="";
  public override string ToString(){return Name;}
  // One per line: name; machine; backup machine.
  public static List<InterplayServer> Parse(string text){
   List<InterplayServer> list=new List<InterplayServer>();int number=0;
   foreach(string raw in (text??"").Split('\n')){
    number++;string line=raw.Trim();if(line=="")continue;string[] p=line.Split(';');
    InterplayServer s=new InterplayServer{Name=p[0].Trim(),Host=p.Length>1?Machine(p[1]):"",Backup=p.Length>2?Machine(p[2]):""};
    foreach(string host in new string[]{s.Host,s.Backup})if(host!=""&&!Regex.IsMatch(host,@"\A[A-Za-z0-9.-]+(:[0-9]{1,5})?\z"))throw new ArgumentException("Linha "+number+": “"+host+"” não é um nome de máquina ou IP.");
    if(s.Name=="")throw new ArgumentException("Linha "+number+": falta o nome.");
    // The Engine usually does not run the Web Services: calling it gives HTTP 404.
    if(s.Host=="")throw new ArgumentException("Linha "+number+": falta a máquina do Web Services (o lookup). Use: "+s.Name+"; máquina; máquina reserva");
    if(list.Exists(delegate(InterplayServer o){return String.Equals(o.Name,s.Name,StringComparison.OrdinalIgnoreCase);}))throw new ArgumentException("Linha "+number+": o nome “"+s.Name+"” está repetido.");
    list.Add(s);
   }
   return list;
  }
  // List that comes with the program folder, so that every computer connects without typing addresses.
  // It wins over an entry of the same name saved before; the others are kept.
  public const string SharedFile="interplay-servidores.txt";
  public static List<InterplayServer> Merge(List<InterplayServer> shared,List<InterplayServer> saved){
   List<InterplayServer> all=new List<InterplayServer>(shared);
   foreach(InterplayServer s in saved)if(!all.Exists(delegate(InterplayServer o){return String.Equals(o.Name,s.Name,StringComparison.OrdinalIgnoreCase);}))all.Add(s);
   return all;
  }
  public static List<InterplayServer> Shared(string folder){string path=Path.Combine(folder,SharedFile);return File.Exists(path)?Parse(File.ReadAllText(path)):new List<InterplayServer>();}
  // Accepts a pasted address and keeps only the machine.
  static string Machine(string text){text=Regex.Replace(text.Trim(),@"\Ahttps?://","",RegexOptions.IgnoreCase);int i=text.IndexOf('/');return i<0?text:text.Substring(0,i);}
  public static string Text(IEnumerable<InterplayServer> list){StringBuilder b=new StringBuilder();foreach(InterplayServer s in list)b.Append(s.Name+"; "+s.Host+(s.Backup==""?"":"; "+s.Backup)+"\r\n");return b.ToString();}
 }
 // How this computer reaches a path that the Interplay informs, when it is not the same one.
 public class PathRule {
  public string From="",To="";
  public static List<PathRule> Parse(string text){
   List<PathRule> list=new List<PathRule>();int number=0;
   foreach(string raw in (text??"").Split('\n')){
    number++;string line=raw.Trim();if(line=="")continue;int at=line.IndexOf('=');
    if(at<=0||at==line.Length-1)throw new ArgumentException("Linha "+number+@": use o formato \\isis\workspace = Z:\");
    list.Add(new PathRule{From=Clean(line.Substring(0,at)),To=Clean(line.Substring(at+1))});
   }
   return list;
  }
  static string Clean(string p){return CaminhoDeRede.ParaWindows(p.Trim()).TrimEnd('\\');}
  public static string Text(IEnumerable<PathRule> list){StringBuilder b=new StringBuilder();foreach(PathRule r in list)b.Append(r.From+" = "+r.To+"\r\n");return b.ToString();}
  // The longest rule that matches whole folder names wins.
  public static string Map(IEnumerable<PathRule> rules,string path){
   if(String.IsNullOrEmpty(path))return path;PathRule best=null;
   foreach(PathRule r in rules)if((String.Equals(path,r.From,StringComparison.OrdinalIgnoreCase)||path.StartsWith(r.From+"\\",StringComparison.OrdinalIgnoreCase))&&(best==null||r.From.Length>best.From.Length))best=r;
   if(best==null)return path;
   string mapped=best.To+path.Substring(best.From.Length);
   return Path.DirectorySeparatorChar=='/'?mapped.Replace('\\','/'):mapped;
  }
 }
 // Where the check-in of each Interplay writes: an ISIS of one system must never be offered for another.
 public class CheckInPlace {public string Server="",Root="",Folder="",Bin="";}
 public class InterplaySettings {
  public List<CheckInPlace> Places=new List<CheckInPlace>();
  public List<InterplayServer> Servers=new List<InterplayServer>();public List<PathRule> Paths=new List<PathRule>();
  public string LastServer="",LastUser="",ExportFolder="",ExportFormat="mxf",TargetServer="",TargetRoot="",TargetFolder="",TargetBin="",CheckInRoot="",CheckInFolder="",CheckInBin="";
 }

 // From what the Interplay knows about a material to what the player and the renderer read.
 public static class InterplayMedia {
  sealed class Probe {public SourceMedia Video;public List<int> Tracks;}
  // `path` translates a path informed by the Interplay to one this computer reaches.
  public static List<SourceMedia> Load(FontesDeMidia found,string title,Func<string,string> path,FfmpegRenderer renderer,TransferControl token,List<string> warnings){
   Dictionary<string,Probe> cache=new Dictionary<string,Probe>(StringComparer.OrdinalIgnoreCase);
   Func<string,Probe> read=delegate(string original){
    Probe p;if(cache.TryGetValue(original,out p))return p;
    token.Check();string local=path(original);
    if(!File.Exists(local))throw new FileNotFoundException("Este computador não abre "+local+". Confira se a ISIS está montada e se o usuário do Windows tem acesso; se ela aparece com outro caminho, ajuste em Caminhos.");
    p=new Probe();SourceMedia m=null;
    try{m=renderer.Source(local,token);}catch(InvalidDataException){m=null;}
    p.Video=m;if(m!=null)p.Tracks=m.Tracks;else{p.Tracks=renderer.SoundTracks(local,token);}
    return cache[original]=p;
   };
   // Sounds that cannot be opened are left out and reported once; the picture is required.
   Func<string,List<int>> sound=delegate(string original){
    try{List<int> t=read(original).Tracks;if(t.Count>0)return t;throw new InvalidDataException("sem faixa de áudio");}
    catch(OperationCanceledException){throw;}
    catch(Exception e){cache[original]=new Probe{Tracks=new List<int>()};if(!warnings.Exists(delegate(string w){return w.StartsWith("Áudio "+Path.GetFileName(path(original)));}))warnings.Add("Áudio "+Path.GetFileName(path(original))+" ficou de fora: "+e.Message);return new List<int>();}
   };
   foreach(string w in found.Avisos)warnings.Add(w);
   double frame=(double)found.Taxa.Denominador/found.Taxa.Numerador;List<SourceMedia> result=new List<SourceMedia>();
   if(!found.ComCortes){
    SourceMedia m=Picture(read(found.Video),found.Video).Copy();m.Title=title;List<SoundFile> sounds=new List<SoundFile>();
    foreach(string a in found.Audios){List<int> t=sound(a);if(t.Count>0)sounds.Add(new SoundFile{Path=path(a),Tracks=new List<int>(t)});}
    Attach(m,sounds);result.Add(m);return result;
   }
   foreach(Cut c in Cuts(found)){
    if(c.Video==null){
     SourceMedia gap=new SourceMedia{Title=title,Path="",Black=true,Seconds=c.Frames*frame,Width=1920,Height=1080,Rate=30000/1001.0,AverageRate=30000/1001.0};
     Attach(gap,Tracks(c,sound,path,frame,0));result.Add(gap);continue;
    }
    SourceMedia m=Picture(read(c.Video.Arquivo),c.Video.Arquivo).Copy();m.Title=title;
    m.In=(c.Video.MarkIn+c.At-c.Video.Posicao)*frame;m.Out=Math.Min(m.Seconds,m.In+c.Frames*frame);
    if(m.In>=m.Seconds-frame/2)throw new InvalidDataException("O arquivo "+Path.GetFileName(m.Path)+" é mais curto do que a sequence informa.");
    Attach(m,Tracks(c,sound,path,frame,m.In));result.Add(m);
   }
   if(result.Count>1)for(int i=0;i<result.Count;i++)result[i].Title=title+" • "+(i+1);
   return result;
  }
  // One entry for each track, also where it is empty, so every channel keeps its number along the whole sequence.
  static List<SoundFile> Tracks(Cut c,Func<string,List<int>> sound,Func<string,string> path,double frame,double start){
   List<SoundFile> sounds=new List<SoundFile>();
   foreach(Peca a in c.Sounds){
    List<int> t=a==null?null:sound(a.Arquivo);
    sounds.Add(t==null||t.Count==0?new SoundFile{Path="",Tracks=new List<int>{1}}:new SoundFile{Path=path(a.Arquivo),Tracks=new List<int>(t),Shift=(a.MarkIn+c.At-a.Posicao)*frame-start});
   }
   return sounds;
  }
  static SourceMedia Picture(Probe p,string name){if(p.Video==null)throw new InvalidDataException("O arquivo "+Path.GetFileName(name.Replace('\\','/'))+" não tem um vídeo que o FFmpeg reconheça.");return p.Video;}
  internal static void Attach(SourceMedia m,List<SoundFile> sounds){
   if(sounds.Count==0)return;m.Sounds=sounds;m.Tracks=new List<int>();m.Channels=0;m.AudioDelay=0;
   foreach(SoundFile s in sounds){m.Tracks.AddRange(s.Tracks);m.Channels+=s.Channels;}
  }
  // Video is null where V1 is empty, and a sound is null where its track is.
  public sealed class Cut {public long At,Frames;public Peca Video;public List<Peca> Sounds=new List<Peca>();}
  // Stretches of a sequence where no track changes file.
  public static List<Cut> Cuts(FontesDeMidia found){
   SortedDictionary<long,bool> edges=new SortedDictionary<long,bool>();long end=found.QuadrosDaSequence>0?found.QuadrosDaSequence:Montagem.Fim(found.PecasDeVideo);
   List<IList<Peca>> all=new List<IList<Peca>>(found.PecasDeAudio??new List<IList<Peca>>());all.Insert(0,found.PecasDeVideo);
   foreach(IList<Peca> track in all)foreach(Peca p in track){edges[p.Posicao]=true;edges[p.Posicao+p.Quadros]=true;}edges[0]=true;edges[end]=true;
   List<long> at=new List<long>(edges.Keys);List<Cut> cuts=new List<Cut>();
   for(int i=0;i+1<at.Count;i++){
    if(at[i]>=end)break;Cut c=new Cut{At=at[i],Frames=Math.Min(end,at[i+1])-at[i]};
    for(int t=0;t<all.Count;t++){Peca at0=null;foreach(Peca p in all[t])if(p.Posicao<=c.At&&c.At<p.Posicao+p.Quadros){at0=p;break;}if(t==0)c.Video=at0;else c.Sounds.Add(at0);}
    cuts.Add(c);
   }
   return cuts;
  }
  public static double Length(IEnumerable<SourceMedia> pieces){double t=0;foreach(SourceMedia m in pieces)t+=JoinPlanner.SecondsAt(JoinPlanner.FramesOf(m.Duration));return t;}
  // The part between two moments of the assembled material.
  public static List<SourceMedia> Trim(IEnumerable<SourceMedia> pieces,double from,double to){
   List<SourceMedia> result=new List<SourceMedia>();double at=0;
   foreach(SourceMedia m in pieces){
    double length=JoinPlanner.SecondsAt(JoinPlanner.FramesOf(m.Duration)),a=Math.Max(0,from-at),b=Math.Min(length,to-at);
    if(b-a>0.02){SourceMedia c=m.Copy();c.In=m.In+a;if(b<length-0.0005)c.Out=m.In+b;result.Add(c);}
    at+=length;
   }
   return result;
  }
  public static string FileName(string name){
   StringBuilder b=new StringBuilder();foreach(char c in (name??"").Trim())b.Append(c<' '||"<>:\"/\\|?*".IndexOf(c)>=0?'_':c);
   string s=b.ToString().TrimEnd(' ','.');if(s.Length>120)s=s.Substring(0,120).TrimEnd();
   return s==""||Regex.IsMatch(s,"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$",RegexOptions.IgnoreCase)?"clipe":s;
  }
  // First free name in the folder: an existing file is never replaced.
  public static string Free(string folder,string name,string extension){string path=Path.Combine(folder,name+extension);for(int i=2;File.Exists(path)||File.Exists(path+".part");i++)path=Path.Combine(folder,name+" ("+i+")"+extension);return path;}
  // MXF ready for the playout, or a light MP4, from pieces already trimmed.
  public static void Export(FfmpegRenderer renderer,RenderJob job,string output,bool light,TransferControl token){
   string part=output+".part";double seconds=Length(job.Inputs);
   Action<long,long> progress=token.Progress;token.Progress=delegate(long d,long t){if(progress!=null&&t>0)progress(light?d*70/t:d*98/t,100);};
   string made=renderer.Render(job,token);
   try{
    if(light){token.Progress=delegate(long d,long t){if(progress!=null&&t>0)progress(70+Math.Min(t,d)*30/t,100);};renderer.Light(made,part,seconds,token);}
    else using(FileStream i=File.OpenRead(made))using(FileStream o=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] block=new byte[1<<20];int n;while((n=i.Read(block,0,block.Length))>0){token.Check();o.Write(block,0,n);}}
    File.Move(part,output);if(progress!=null)progress(100,100);
   }catch{if(File.Exists(part))File.Delete(part);throw;}
   finally{token.Progress=progress;try{File.Delete(made);Directory.Delete(Path.GetDirectoryName(made));}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
  // Read-only: saves the contracts (WSDL) that the station's Web Services publish, to find out what this installation offers.
  public static List<string> Contracts(string host,string folder,TransferControl token){
   List<string> lines=new List<string>();
   foreach(string service in new string[]{"Assets","Infrastructure","Transfer","Jobs"}){
    token.Check();string url="http://"+host+"/services/"+service+"?wsdl";
    try{
     HttpWebRequest q=(HttpWebRequest)WebRequest.Create(url);q.Proxy=null;q.Timeout=20000;q.ReadWriteTimeout=20000;q.AllowAutoRedirect=false;
     using(HttpWebResponse r=(HttpWebResponse)q.GetResponse())using(StreamReader s=new StreamReader(r.GetResponseStream(),Encoding.UTF8)){
      string text=s.ReadToEnd();if(text.IndexOf("definitions",StringComparison.Ordinal)<0){lines.Add(service+": respondeu, mas não é um WSDL");continue;}
      string file=Free(folder,service,".wsdl");File.WriteAllText(file,text,new UTF8Encoding(false));lines.Add(service+": gravado em "+file);
     }
    }catch(WebException e){lines.Add(service+": indisponível ("+e.Message+")");}
   }
   return lines;
  }
 }
}
