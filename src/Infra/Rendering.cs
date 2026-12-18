using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;

namespace AirSpeed {
 public class PublishFiles:ITemplateCatalog {
  public static string DirectoryPath {get{return Path.GetDirectoryName(Settings.Location);}}
  public static string Local(Profile p,string extension){
   return Path.Combine(DirectoryPath,"publish-"+Guid.Parse(p.Id).ToString("N")+extension);
  }
  static T Read<T>(string file){
   using(XmlReader reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))
    return (T)new XmlSerializer(typeof(T)).Deserialize(reader);
  }
  public static OutputProfile LoadProfile(Profile p){
   string path=Local(p,".xml");
   if(!File.Exists(path))path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"xdcam.xml");
   OutputProfile result;
   if(File.Exists(path))result=Read<OutputProfile>(path);
   else using(Stream embedded=typeof(PublishFiles).Assembly.GetManifestResourceStream("AirSpeed.xdcam.xml")){
    if(embedded==null)throw new FileNotFoundException("Perfil xdcam.xml indisponível.");
    result=(OutputProfile)new XmlSerializer(typeof(OutputProfile)).Deserialize(embedded);
   }
   // Older profiles used five seconds.
   result.RetrySeconds=Math.Max(10,result.RetrySeconds);
   result.Validate();return result;
  }
  readonly string catalog=Path.Combine(DirectoryPath,"templates.xml");
  public List<Backdrop> Load(){return File.Exists(catalog)?Read<List<Backdrop>>(catalog):new List<Backdrop>();}
  public void Save(List<Backdrop> items){
   Directory.CreateDirectory(DirectoryPath);
   string temp=catalog+"."+Guid.NewGuid().ToString("N");
   try{
    using(Stream s=File.Create(temp))new XmlSerializer(typeof(List<Backdrop>)).Serialize(s,items);
    if(File.Exists(catalog))File.Replace(temp,catalog,null);else File.Move(temp,catalog);
   }finally{File.Delete(temp);}
  }
 }

 public class JoinPlanner:IJoinPlanner {
  public static string Quote(string path){
   if(String.IsNullOrEmpty(path)||path.Contains("\"")||path.EndsWith("\\"))throw new ArgumentException("Caminho inválido");
   return "\""+path+"\"";
  }
  static string Channel(SourceMedia media,int input,int channel){
   if(media.Channels==1)channel=1;
   if(channel<1||channel>media.Channels)throw new InvalidDataException("Canal indisponível em "+media.Path);
   for(int track=0;track<media.Tracks.Count;track++){
    if(channel<=media.Tracks[track])return "["+input+":a:"+track+"]pan=mono|c0=c"+(channel-1);
    channel-=media.Tracks[track];
   }
   throw new InvalidDataException("Faixa de áudio ausente.");
  }
  public string Arguments(RenderJob job,string output){return Arguments(job,output,false);}
  public string Arguments(RenderJob job,string output,bool conservative){
   if(job.Inputs.Count!=1)throw new ArgumentException("Converta um clipe por vez.");
   OutputProfile p=job.Profile;p.Validate();
   Backdrop b=job.Template;
   SourceMedia m=job.Inputs[0];
   int w=b==null?p.Width:b.W,h=b==null?p.Height:b.H;
   long frames=m.FramesAt(p);
   long samples=(long)Math.Round((double)frames*p.Scale*p.Rate/p.Frames);
   string fields=(2*p.Frames)+"/"+p.Scale;
   int threads=conservative?1:2;
   int decodeThreads=conservative||m.Width>1920||m.Height>1920?1:2;
   string args="-nostdin -n -v error -progress pipe:1 -filter_complex_threads "+threads+
    " -threads "+decodeThreads+" -noautorotate -i "+Quote(m.Path)+" ";
   StringBuilder graph=new StringBuilder();
   // Resize before cadence conversion so repeated frames share the scaled pixels.
   graph.Append("[0:v:0]setpts=PTS-STARTPTS");
   if(m.FieldOrder!="progressive")graph.Append(",yadif=mode=send_field:deint=interlaced");
   graph.Append(
    ",scale=w='max(2,trunc(min("+w+","+h+"*dar)/2)*2)':h='max(2,trunc(min("+h+","+w+"/dar)/2)*2)',setsar=1,fps="+fields);
   if(b==null)graph.Append(",pad="+w+":"+h+":(ow-iw)/2:(oh-ih)/2:black");
   else {
    // In recovery mode the image demuxer supplies a finite stream instead of a filter loop.
    string background=conservative?"-loop 1 -framerate 1 -t "+(Math.Ceiling(m.Seconds)+1).ToString(CultureInfo.InvariantCulture):"-framerate "+fields;
    args+="-threads 1 -noautorotate "+background+" -i "+Quote(b.ImagePath)+" ";
    graph.Append("[fit];[1:v]setsar=1,format="+p.Pixel+","+
     (conservative?"fps="+fields:"loop=loop=-1:size=1:start=0")+"[bg];"+
     "[bg][fit]overlay="+b.X+"+("+w+"-w)/2:"+b.Y+"+("+h+"-h)/2:shortest=1:format=yuv422");
   }
   graph.Append(",format="+p.Pixel+",tpad=stop_mode=clone:stop=4,tinterlace=mode=interleave_top,fps="+p.Frames+"/"+p.Scale+",trim=end_frame="+frames+",setfield=tff[out];");
   if(m.Channels==0)graph.Append("anullsrc=r="+p.Rate+":cl=stereo");
   else if(m.Channels==1)graph.Append("[0:a:0]pan=stereo|c0=c0|c1=c0");
   else {
    graph.Append(Channel(m,0,job.Left)+"[left];"+Channel(m,0,job.Right)+"[right];");
    graph.Append("[left][right]join=inputs=2:channel_layout=stereo:map=0.0-FL|1.0-FR");
   }
   graph.Append(",aresample="+p.Rate+",apad,atrim=end_sample="+samples+",asetpts=N/SR/TB[a]");
   return args+"-filter_complex "+Quote(graph.ToString())+" -map [out] -map [a] -map_metadata -1 -c:v "+p.Video+
    " -threads:v "+threads+" -pix_fmt "+p.Pixel+" -flags +ildct+ilme+cgop -sc_threshold 1000000000 -top 1 -r "+p.Frames+"/"+p.Scale+
    " -b:v "+p.Bitrate+" -minrate "+p.Bitrate+" -maxrate "+p.Bitrate+" -bufsize "+p.Buffer+
    " -g "+p.Gop+" -bf "+p.BFrames+" -c:a "+p.Audio+" -ar "+p.Rate+" -ac "+p.Channels+" -f "+p.Container+" "+Quote(output);
  }
  public string MergeArguments(string list,string output){
   return "-nostdin -n -v error -progress pipe:1 -f concat -safe 1 -i "+Quote(list)+
    " -map 0:v:0 -map 0:a:0 -c copy -f mxf "+Quote(output);
  }
 }

 public class FfmpegRenderer:IXdcamRenderer {
  static readonly Semaphore Slot=new Semaphore(1,1);
  readonly string encoder,probe;
  public FfmpegRenderer(string path){
   if(!File.Exists(path))throw new FileNotFoundException("Configure FFmpeg em Decodificador.");
   encoder=path;probe=Path.Combine(Path.GetDirectoryName(path),"ffprobe"+Path.GetExtension(path));
   if(!File.Exists(probe))throw new FileNotFoundException("Coloque ffprobe ao lado do FFmpeg.");
  }
  sealed class AllocationFailure:IOException {
   public AllocationFailure(string message):base(message){}
  }
  internal static bool IsAllocationFailure(string line){
   return line!=null&&(line.IndexOf("Cannot allocate memory",StringComparison.OrdinalIgnoreCase)>=0||
    line.IndexOf("out of memory",StringComparison.OrdinalIgnoreCase)>=0);
  }
  static string Run(string tool,string args,TransferControl token,long duration){
   token.Check();
   StringBuilder output=new StringBuilder(),errors=new StringBuilder();
   using(Process process=new Process()){
    process.StartInfo=new ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
    bool allocationFailed=false;
    process.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){
     if(e.Data==null)return;
     if(IsAllocationFailure(e.Data))allocationFailed=true;
     errors.AppendLine(e.Data);
     if(errors.Length>4096)errors.Remove(0,errors.Length-4096);
    };
    process.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){
     if(e.Data==null)return;
     if(duration==0){if(output.Length<1048576)output.AppendLine(e.Data);return;}
     long time;
     if(e.Data.StartsWith("out_time_ms=")&&long.TryParse(e.Data.Substring(12),out time)&&token.Progress!=null)
      token.Progress(Math.Max(0,Math.Min(time,duration)),duration);
    };
    process.Start();
    try{
     process.BeginErrorReadLine();process.BeginOutputReadLine();
     try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
     while(!process.WaitForExit(100)){
      token.Check();
      MediaTools.CheckMemory(process,token);
     }
     process.WaitForExit();token.Check();
     if(process.ExitCode!=0||allocationFailed){
      string reason=Path.GetFileName(tool)+" • saída "+process.ExitCode+" • "+errors;
      if(allocationFailed)throw new AllocationFailure(reason);
      throw new IOException(reason);
     }
    }finally{if(!process.HasExited){process.Kill();process.WaitForExit();}}
   }
   return output.ToString();
  }
  XmlDocument Inspect(string path,TransferControl token){
   XmlDocument doc=new XmlDocument{XmlResolver=null};
   doc.LoadXml(Run(probe,"-v error -threads 1 -of xml -show_entries stream=codec_type,codec_name,profile,width,height,pix_fmt,field_order,bit_rate,avg_frame_rate,sample_rate,channels,duration:format=format_name,duration:format_tags=operational_pattern_ul "+JoinPlanner.Quote(path),token,0));return doc;
  }
  public SourceMedia Source(string path,TransferControl token){
   XmlDocument doc=Inspect(path,token);
   XmlElement v=(XmlElement)doc.SelectSingleNode("//stream[@codec_type='video']");
   XmlNodeList audio=doc.SelectNodes("//stream[@codec_type='audio']");
   if(v==null)throw new InvalidDataException("Sem vídeo em "+path);
   double seconds;
   if(!Double.TryParse(v.GetAttribute("duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out seconds))
    seconds=Double.Parse(doc["ffprobe"]["format"].GetAttribute("duration"),CultureInfo.InvariantCulture);
   if(!(seconds>0)||Double.IsInfinity(seconds))throw new InvalidDataException("Duração inválida");
   SourceMedia media=new SourceMedia{Path=path,Seconds=seconds,Codec=v.GetAttribute("codec_name"),
    PixelFormat=v.GetAttribute("pix_fmt"),FieldOrder=v.GetAttribute("field_order"),Width=Int32.Parse(v.GetAttribute("width")),Height=Int32.Parse(v.GetAttribute("height"))};
   foreach(XmlNode track in audio){
    int channels=Int32.Parse(track.Attributes["channels"].Value);
    media.Tracks.Add(channels);media.Channels+=channels;
   }
   return media;
  }
  static void Require(XmlElement item,string key,object expected){
   if(item==null||item.GetAttribute(key)!=expected.ToString())throw new InvalidDataException("MXF fora do perfil: "+key+" esperado "+expected);
  }
  public void Validate(string path,OutputProfile p,TransferControl token){
   ValidateProbe(Inspect(path,token),p,0);
  }
  internal static void ValidateProbe(XmlDocument d,OutputProfile p,long expected){

   XmlElement v=(XmlElement)d.SelectSingleNode("//stream[@codec_type='video']"),a=(XmlElement)d.SelectSingleNode("//stream[@codec_type='audio']");
   Require(d["ffprobe"]["format"],"format_name",p.Container);
   Require((XmlElement)d.SelectSingleNode("//format//tag[@key='operational_pattern_ul']"),"value","060e2b34.04010101.0d010201.01010900");
   Require(v,"codec_name",p.Video);Require(v,"profile","4:2:2");Require(v,"width",p.Width);Require(v,"height",p.Height);
   Require(v,"pix_fmt",p.Pixel);Require(v,"field_order",p.FieldOrder);
   string bitrate=v.GetAttribute("bit_rate");
   if(bitrate==""||bitrate=="N/A")Log.Write("Aviso: ffprobe não informou bit_rate de vídeo. Taxa nominal não confirmada.");
   else Require(v,"bit_rate",p.Bitrate);
   if(expected>0){
    double seconds;
    string value=v.GetAttribute("duration");
    if(value==""||value=="N/A")value=d["ffprobe"]["format"].GetAttribute("duration");
    if(!Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out seconds)||
       !(seconds>0)||Math.Abs(seconds*p.Frames/p.Scale-expected)>1.0001)
     throw new InvalidDataException("Duração fora da tolerância de um quadro. Esperado: "+expected+" quadros, recebido: "+value+" s.");
   }
   Require(v,"avg_frame_rate",p.Frames+"/"+p.Scale);
   Require(a,"codec_name",p.Audio);Require(a,"sample_rate",p.Rate);Require(a,"channels",p.Channels);
  }
  public string Render(RenderJob job,TransferControl token){
   int count=job.Inputs.Count;
   if(count<1||count>3)throw new ArgumentException("Escolha de 1 a 3 arquivos.");
   string name=job.Profile.FileName(job.VideoId,job.Test);
   string dir=Path.Combine(Path.GetTempPath(),"airspeed-"+Guid.NewGuid().ToString("N"));
   if(!Slot.WaitOne(0))throw new InvalidOperationException("Já existe uma montagem em andamento.");
   try{
    token.Check();
    if(job.Template!=null)job.Template.Validate(job.Profile);
    double duration=0;long expectedFrames=0;
    foreach(SourceMedia m in job.Inputs){
     if(m.Channels>1&&Math.Max(job.Left,job.Right)>m.Channels)throw new InvalidDataException("Canal indisponível em "+m.Path);
     duration+=m.Seconds;expectedFrames+=m.FramesAt(job.Profile);
    }
    double required=duration*7000000*(count>1?2:1)+67108864;
    if(!dir.StartsWith(@"\\")&&new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace<required)
     throw new IOException("Espaço temporário insuficiente. Reserve pelo menos "+Math.Ceiling(required/1048576)+" MiB.");
    Directory.CreateDirectory(dir);
    string output=Path.Combine(dir,name),parts=Path.Combine(dir,"parts");
    if(count>1)Directory.CreateDirectory(parts);
    JoinPlanner planner=new JoinPlanner();
    List<string> files=new List<string>();
    for(int i=0;i<count;i++){
     token.Check();
     SourceMedia media=job.Inputs[i];
     string part="clip"+i+".mxf";
     string target=count==1?output:Path.Combine(parts,part);
     RenderJob single=new RenderJob{Profile=job.Profile,Template=job.Template,Left=job.Left,Right=job.Right,Inputs={media}};
     string label=(i+1)+"/"+count+" • "+Path.GetFileName(media.Path);
     string details=media.Width+"×"+media.Height+" "+media.Codec+" "+media.PixelFormat+" • "+
      (job.Template==null?"sem fundo":"com fundo");
     token.Report("Convertendo "+label+(count==1?" • sem junção":"")+" • "+details);
     long microseconds=(long)(media.Seconds*1000000);
     try{Run(encoder,planner.Arguments(single,target),token,microseconds);}
     catch(AllocationFailure first){
      token.Check();
      Log.Write("Falha de memória no clipe "+label+" • "+details+" • "+first.Message);
      // Only this private, incomplete segment is discarded. No FTP operation is repeated.
      File.Delete(target);
      token.Report("Memória reduzida • tentativa 2/2 • "+label);
      try{
       Run(encoder,planner.Arguments(single,target,true),token,microseconds);
       Validate(target,job.Profile,token);
       double actual=Source(target,token).Seconds;
       if(Math.Abs(actual-media.Seconds)>0.1)
        throw new InvalidDataException("Duração divergente após a recuperação. Envio bloqueado.");
      }
      catch(AllocationFailure last){
       throw new IOException("O FFmpeg ficou sem memória nas duas tentativas. Envio bloqueado. "+details+" • "+last.Message,last);
      }
     }
     files.Add("file "+part);
    }
    if(count>1){
     string list=Path.Combine(parts,"clips.txt");
     File.WriteAllLines(list,files.ToArray(),Encoding.ASCII);
     token.Report("Unindo "+count+" clipes (merge) • sem recodificar • "+name);
     Run(encoder,planner.MergeArguments(list,output),token,(long)(duration*1000000));
     Directory.Delete(parts,true);
    }
    token.Report("Validando MXF • "+name);
    Validate(output,job.Profile,token);
    return output;
   }catch{if(Directory.Exists(dir))Directory.Delete(dir,true);throw;}
   finally{Slot.Release();}
  }
 }
}
