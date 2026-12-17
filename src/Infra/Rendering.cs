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
  public string Arguments(RenderJob job,string output){
   OutputProfile p=job.Profile;p.Validate();
   int count=job.Inputs.Count;
   if(count<1||count>3)throw new ArgumentException("Escolha de 1 a 3 arquivos.");
   Backdrop b=job.Template;
   if(b!=null)b.Validate(p);
   string fields=(2*p.Frames)+"/"+p.Scale;
   StringBuilder args=new StringBuilder("-nostdin -n -v error -progress pipe:1 -filter_complex_threads 2 ");
   StringBuilder graph=new StringBuilder(),joins=new StringBuilder();
   for(int i=0;i<count;i++){
    SourceMedia m=job.Inputs[i];
    args.Append("-noautorotate -i "+Quote(m.Path)+" ");
    int w=b==null?p.Width:b.W,h=b==null?p.Height:b.H;
    // Fit display aspect (including non-square pixels) into even dimensions.
    graph.Append("["+i+":v:0]setpts=PTS-STARTPTS,yadif=mode=send_field:deint=interlaced,fps="+fields+
     ",scale=w='max(2,trunc(min("+w+","+h+"*dar)/2)*2)':h='max(2,trunc(min("+h+","+w+"/dar)/2)*2)',setsar=1");
    if(b==null)graph.Append(",pad="+w+":"+h+":(ow-iw)/2:(oh-ih)/2:black");
    else graph.Append("[fit"+i+"];["+count+":v]fps="+fields+",setsar=1[bg"+i+"];[bg"+i+"][fit"+i+"]overlay="+b.X+"+("+w+"-w)/2:"+b.Y+"+("+h+"-h)/2:shortest=1:format=yuv422");
    graph.Append(",format="+p.Pixel+"[v"+i+"];");
    if(m.Channels==0)graph.Append("anullsrc=r="+p.Rate+":cl=stereo");
    else {
     graph.Append(Channel(m,i,job.Left)+"[left"+i+"];"+Channel(m,i,job.Right)+"[right"+i+"];");
     graph.Append("[left"+i+"][right"+i+"]join=inputs=2:channel_layout=stereo:map=0.0-FL|1.0-FR");
    }
    graph.Append(",aresample="+p.Rate+",apad,atrim=duration="+m.Seconds.ToString("0.######",CultureInfo.InvariantCulture)+",asetpts=PTS-STARTPTS[a"+i+"];");
    joins.Append("[v"+i+"][a"+i+"]");
   }
   if(b!=null)args.Append("-noautorotate -loop 1 -i "+Quote(b.ImagePath)+" ");
   graph.Append(joins).Append("concat=n="+count+":v=1:a=1[v][a];[v]fps="+fields+",tinterlace=mode=interleave_top,setfield=tff[out]");
   return args+"-filter_complex "+Quote(graph.ToString())+" -map [out] -map [a] -map_metadata -1 -c:v "+p.Video+
    " -pix_fmt "+p.Pixel+" -flags +ildct+ilme -top 1 -r "+p.Frames+"/"+p.Scale+
    " -b:v "+p.Bitrate+" -minrate "+p.Bitrate+" -maxrate "+p.Bitrate+" -bufsize "+p.Buffer+
    " -g "+p.Gop+" -bf "+p.BFrames+" -c:a "+p.Audio+" -ar "+p.Rate+" -ac "+p.Channels+" -f "+p.Container+" "+Quote(output);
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
  static string Run(string tool,string args,TransferControl token,long duration){
   token.Check();
   StringBuilder output=new StringBuilder(),errors=new StringBuilder();
   using(Process process=new Process()){
    process.StartInfo=new ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
    process.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(errors.Length<4096)errors.AppendLine(e.Data);};
    process.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){
     if(e.Data==null)return;
     if(duration==0){output.AppendLine(e.Data);return;}
     long time;
     if(e.Data.StartsWith("out_time_ms=")&&long.TryParse(e.Data.Substring(12),out time)&&token.Progress!=null)
      token.Progress(Math.Max(0,Math.Min(time,duration)),duration);
    };
    process.Start();
    try{
     process.BeginErrorReadLine();process.BeginOutputReadLine();
     while(!process.WaitForExit(150))token.Check();
     process.WaitForExit();token.Check();
     if(process.ExitCode!=0)throw new IOException(tool+" • "+errors);
    }finally{if(!process.HasExited){process.Kill();process.WaitForExit();}}
   }
   return output.ToString();
  }
  XmlDocument Inspect(string path,TransferControl token){
   XmlDocument doc=new XmlDocument{XmlResolver=null};
   doc.LoadXml(Run(probe,"-v error -of xml -show_streams -show_format "+JoinPlanner.Quote(path),token,0));return doc;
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
   SourceMedia media=new SourceMedia{Path=path,Seconds=seconds,Width=Int32.Parse(v.GetAttribute("width")),Height=Int32.Parse(v.GetAttribute("height"))};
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
   XmlDocument d=Inspect(path,token);
   XmlElement v=(XmlElement)d.SelectSingleNode("//stream[@codec_type='video']"),a=(XmlElement)d.SelectSingleNode("//stream[@codec_type='audio']");
   Require(d["ffprobe"]["format"],"format_name",p.Container);
   Require((XmlElement)d.SelectSingleNode("//format//tag[@key='operational_pattern_ul']"),"value","060e2b34.04010101.0d010201.01010900");
   Require(v,"codec_name",p.Video);Require(v,"profile","4:2:2");Require(v,"width",p.Width);Require(v,"height",p.Height);
   Require(v,"pix_fmt",p.Pixel);Require(v,"field_order",p.FieldOrder);Require(v,"bit_rate",p.Bitrate);
   Require(v,"avg_frame_rate",p.Frames+"/"+p.Scale);
   Require(a,"codec_name",p.Audio);Require(a,"sample_rate",p.Rate);Require(a,"channels",p.Channels);
  }
  public string Render(RenderJob job,TransferControl token){
   string name=job.Profile.FileName(job.VideoId,job.Test);
   string dir=Path.Combine(Path.GetTempPath(),"airspeed-"+Guid.NewGuid().ToString("N"));
   if(!Slot.WaitOne(0))throw new InvalidOperationException("Já existe uma montagem em andamento.");
   try{
    Directory.CreateDirectory(dir);
    string output=Path.Combine(dir,name);
    double duration=0;foreach(SourceMedia m in job.Inputs)duration+=m.Seconds;
    Run(encoder,new JoinPlanner().Arguments(job,output),token,(long)(duration*1000000));
    Validate(output,job.Profile,token);return output;
   }catch{if(Directory.Exists(dir))Directory.Delete(dir,true);throw;}
   finally{Slot.Release();}
  }
 }
}
