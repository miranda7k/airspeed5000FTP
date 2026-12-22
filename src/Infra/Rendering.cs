using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;

namespace AirSpeed {
 public class RenderBusyException:InvalidOperationException {public RenderBusyException():base("Já existe uma montagem em andamento."){}}
 public class PublishFiles:ITemplateCatalog {
  public static string DirectoryPath {get{return Path.GetDirectoryName(Settings.Location);}}
  public static string Local(Profile p,string extension){
   return Path.Combine(DirectoryPath,"publish-"+Guid.Parse(p.Id).ToString("N")+extension);
  }
  // Work folders left by a crash or power loss: gigabytes that nothing else removes. Only this app's own names, two days old.
  public static void Sweep(){
   try{foreach(string dir in Directory.GetDirectories(Path.GetTempPath(),"airspeed-*"))
    if(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir),"^airspeed-[0-9a-f]{32}$")&&Directory.GetLastWriteTimeUtc(dir)<DateTime.UtcNow.AddDays(-2))
     try{Directory.Delete(dir,true);}catch(IOException){}catch(UnauthorizedAccessException){}
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  static T Read<T>(string file){
   using(XmlReader reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))
    return (T)new XmlSerializer(typeof(T)).Deserialize(reader);
  }
  public static OutputProfile LoadProfile(Profile p){
   string path=Local(p,".xml");
   OutputProfile result=Read<OutputProfile>(File.Exists(path)?path:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"xdcam.xml"));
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

 // One clip of the program, converted on its own so memory stays flat whatever the number of clips.
 public class Segment {
  public int Index;
  public long StartFrame,Frames,Samples;
 }

 public class JoinPlanner:IJoinPlanner {
  public const string FieldRate="60000/1001",FrameRate="30000/1001";
  public static string Quote(string path){
   if(String.IsNullOrEmpty(path)||path.Contains("\"")||path.EndsWith("\\"))throw new ArgumentException("Caminho inválido");
   return "\""+path+"\"";
  }
  static string Number(double value){return value.ToString("0.######",CultureInfo.InvariantCulture);}
  static int Even(double value){return Math.Max(2,(int)Math.Round(value/2)*2);}
  // Output grid: frames at 30000/1001, audio at 48 kHz (1601.6 samples per frame).
  public static long FramesOf(double seconds){return (long)Math.Round(seconds*30000/1001);}
  public static long SamplesAt(long frames){return (frames*16016+5)/10;}
  public static double SecondsAt(long frames){return frames*1001/30000.0;}
  static string Channel(SourceMedia media,int input,int channel){
   if(media.Channels==1)channel=1;
   if(channel<1||channel>media.Channels)throw new InvalidDataException("Canal indisponível em "+media.Path);
   for(int track=0;track<media.Tracks.Count;track++){
    if(channel<=media.Tracks[track])return "["+input+":a:"+track+"]pan=mono|c0=c"+(channel-1);
    channel-=media.Tracks[track];
   }
   throw new InvalidDataException("Faixa de áudio ausente.");
  }
  public List<Segment> Plan(RenderJob job){
   job.Profile.Validate();
   int count=job.Inputs.Count;
   if(count<1||count>RenderJob.MaxInputs)throw new ArgumentException("Escolha de 1 a "+RenderJob.MaxInputs+" vídeos.");
   if(job.Template!=null)job.Template.Validate(job.Profile);
   List<Segment> plan=new List<Segment>();long at=0;
   for(int i=0;i<count;i++){
    long frames=FramesOf(job.Inputs[i].Duration);
    if(frames<1)throw new ArgumentException("Trecho vazio em "+Path.GetFileName(job.Inputs[i].Path)+".");
    // Samples follow the cumulative frame grid, so rounding never accumulates between clips.
    plan.Add(new Segment{Index=i,StartFrame=at,Frames=frames,Samples=SamplesAt(at+frames)-SamplesAt(at)});
    at+=frames;
   }
   return plan;
  }
  // Inputs for one clip, starting `offset` seconds after its In point.
  static string Inputs(SourceMedia m,Backdrop b,double offset,double length,string rate){
   double start=m.In+offset;
   string args=(start>0?"-ss "+Number(start)+" ":"")+"-t "+Number(length+1)+" -i "+Quote(m.Path)+" ";
   if(b!=null)args+="-loop 1 -framerate "+rate+" -i "+Quote(b.ImagePath)+" ";
   return args;
  }
  static bool Native(SourceMedia m,Backdrop b,OutputProfile p,bool field){
   return field&&b==null&&!m.Hdr&&!m.Portrait&&m.Interlaced&&m.TopFirst&&!m.Variable&&Math.Abs(m.Rate-29.97)<0.02&&m.Width==p.Width&&m.Height==p.Height;
  }
  static string ToneMap(SourceMedia m){
   string trc=m.Transfer=="smpte2084"?"smpte2084":"arib-std-b67";
   return ",zscale=tin="+trc+":min=bt2020nc:pin=bt2020:rin=tv:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv";
  }
  // Video for one clip at a canvas of cw × ch. field=true builds the 1080i59.94 signal; false builds a progressive preview.
  public static string Video(SourceMedia m,Backdrop b,OutputProfile p,int cw,int ch,bool field,bool toneMap,string pixel,long frames){
   StringBuilder g=new StringBuilder("[0:v:0]");
   bool twice=field&&m.DoubleRate;
   string rate=twice?FieldRate:FrameRate;
   if(Native(m,b,p,field))g.Append("fps="+FrameRate+":start_time=0,setsar=1,format="+pixel);
   else{
    if(m.Interlaced)g.Append("yadif=mode="+(twice?"send_field":"send_frame")+":parity=auto:deint=all,");
    double k=(double)cw/p.Width;
    int w=b==null?cw:Even(b.W*k),h=b==null?ch:Even(b.H*k);
    // Scale at the source rate, before any frame duplication, keeping the display aspect.
    g.Append("scale=w='max(2,trunc(min("+w+","+h+"*dar)/2)*2)':h='max(2,trunc(min("+h+","+w+"/dar)/2)*2)':flags=bicubic,setsar=1");
    if(m.Hdr&&toneMap)g.Append(ToneMap(m));
    g.Append(",fps="+rate+":start_time=0");
    if(b==null)g.Append(",pad="+cw+":"+ch+":(ow-iw)/2:(oh-ih)/2:black");
    else{
     int x=(int)Math.Round(b.X*k/2)*2,y=(int)Math.Round(b.Y*k/2)*2;
     g.Append("[fit];[1:v]"+(cw!=p.Width?"scale="+cw+":"+ch+",":"")+"setsar=1[bg];[bg][fit]overlay="+x+"+("+w+"-w)/2:"+y+"+("+h+"-h)/2:shortest=1");
    }
    g.Append(",format="+pixel);
    if(twice)g.Append(",tinterlace=mode=interleave_top");
   }
   if(field)g.Append(",setfield=tff");
   g.Append(",tpad=stop_mode=clone:stop=-1,trim=end_frame="+frames+",setpts=N/("+FrameRate+")/TB[v]");
   return g.ToString();
  }
  public static string Audio(SourceMedia m,int left,int right,int rate,long samples){
   if(m.Channels==0)return "anullsrc=r="+rate+":cl=stereo,atrim=end_sample="+samples+"[a]";
   return Channel(m,0,left)+",aresample="+rate+"[l];"+Channel(m,0,right)+",aresample="+rate+"[r];"+
    "[l][r]join=inputs=2:channel_layout=stereo:map=0.0-FL|1.0-FR,aresample="+rate+":async=1:first_pts=0,apad,atrim=end_sample="+samples+",asetpts=N/SR/TB[a]";
  }
  public string Segment(RenderJob job,Segment segment,string output,bool toneMap){
   OutputProfile p=job.Profile;SourceMedia m=job.Inputs[segment.Index];Backdrop b=job.Template;
   string rate=Native(m,b,p,true)||!m.DoubleRate?FrameRate:FieldRate;
   return "-nostdin -n -v error -progress pipe:1 "+Inputs(m,b,0,m.Duration,rate)+
    "-filter_complex "+Quote(Video(m,b,p,p.Width,p.Height,true,toneMap,p.Pixel,segment.Frames)+";"+Audio(m,job.Left,job.Right,p.Rate,segment.Samples))+
    " -map [v] -map [a] -map_metadata -1 -c:v "+p.Video+" -pix_fmt "+p.Pixel+" -flags +ildct+ilme+cgop -top 1 -r "+p.Frames+"/"+p.Scale+
    " -b:v "+p.Bitrate+" -minrate "+p.Bitrate+" -maxrate "+p.Bitrate+" -bufsize "+p.Buffer+
    " -g "+p.Gop+" -bf "+p.BFrames+" -sc_threshold 1000000000 -c:a "+p.Audio+" -ar "+p.Rate+" -ac "+p.Channels+" -f "+p.Container+" "+Quote(output);
  }
  // Segments share codec settings and closed GOPs, so they are joined without re-encoding.
  public string Join(string list,string output,OutputProfile p){
   return "-nostdin -n -v error -f concat -safe 0 -i "+Quote(list)+" -map 0:v -map 0:a -c copy -map_metadata -1 -f "+p.Container+" "+Quote(output);
  }
  public static string List(IEnumerable<string> files){
   StringBuilder text=new StringBuilder();
   foreach(string file in files)text.Append("file '"+file.Replace("'","'\\''")+"'\n");
   return text.ToString();
  }
  // Preview of one clip from `offset`: raw BGR frames, or 16-bit stereo PCM.
  public static string PreviewVideo(RenderJob job,int index,double offset,int width,int height,bool toneMap){
   SourceMedia m=job.Inputs[index];
   long frames=Math.Max(1,FramesOf(m.Duration)-FramesOf(offset));
   return "-nostdin -v error "+Inputs(m,job.Template,offset,m.Duration-offset,FrameRate)+"-filter_complex "+
    Quote(Video(m,job.Template,job.Profile,width,height,false,toneMap,"bgr24",frames))+" -map [v] -f rawvideo -pix_fmt bgr24 pipe:1";
  }
  public static string PreviewAudio(RenderJob job,int index,double offset){
   SourceMedia m=job.Inputs[index];
   long frames=Math.Max(1,FramesOf(m.Duration)-FramesOf(offset));
   return "-nostdin -v error "+Inputs(m,null,offset,m.Duration-offset,FrameRate)+"-filter_complex "+
    Quote(Audio(m,job.Left,job.Right,48000,(long)Math.Round(SecondsAt(frames)*48000)))+" -map [a] -f s16le -ac 2 -ar 48000 pipe:1";
  }
  public static string Still(SourceMedia m,double at,int width,int height){
   return "-nostdin -v error -ss "+Number(Math.Max(0,at))+" -i "+Quote(m.Path)+" -frames:v 1 -vf "+
    Quote("scale="+width+":"+height+":force_original_aspect_ratio=decrease,pad="+width+":"+height+":(ow-iw)/2:(oh-ih)/2")+" -f rawvideo -pix_fmt bgr24 pipe:1";
  }
  public static string Waveform(SourceMedia m){
   return "-nostdin -v error -i "+Quote(m.Path)+" -map 0:a:0 -ac 1 -ar 8000 -f s16le pipe:1";
  }
  public string Arguments(RenderJob job,string output){
   List<Segment> plan=Plan(job);
   if(plan.Count!=1)throw new ArgumentException("Use Segment e Join para vários vídeos.");
   return Segment(job,plan[0],output,false);
  }
 }

 static class Native {
  [StructLayout(LayoutKind.Sequential)]
  class MemoryStatus {public uint Length=64,Load;public ulong Total,Free,TotalPage,FreePage,TotalVirtual,FreeVirtual,Extended;}
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalMemoryStatusEx([In,Out]MemoryStatus status);
  // Free physical memory in MiB, or 0 if unknown.
  public static long FreeMemory(){
   try{MemoryStatus status=new MemoryStatus();if(GlobalMemoryStatusEx(status))return (long)(status.Free/1048576);}
   catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   try{foreach(string line in File.ReadAllLines("/proc/meminfo"))if(line.StartsWith("MemAvailable:"))return Int64.Parse(line.Split(new char[]{' '},StringSplitOptions.RemoveEmptyEntries)[1])/1024;}
   catch(IOException){}catch(UnauthorizedAccessException){}
   return 0;
  }
 }

 public class FfmpegRenderer:IXdcamRenderer {
  static readonly Semaphore Slot=new Semaphore(1,1);
  static readonly Dictionary<string,bool> ZScale=new Dictionary<string,bool>();
  // A 4K HEVC clip uses about 550 MiB while converting; keep headroom for the system.
  public const long MemoryPerWorker=1200;
  readonly string encoder,probe;
  public string Encoder {get{return encoder;}}
  public FfmpegRenderer(string path){
   if(path==null||!File.Exists(path))throw new FileNotFoundException("Configure FFmpeg em Decodificador.");
   encoder=path;probe=Path.Combine(Path.GetDirectoryName(path),"ffprobe"+Path.GetExtension(path));
   if(!File.Exists(probe))throw new FileNotFoundException("Coloque ffprobe ao lado do FFmpeg.");
  }
  static string Run(string tool,string args,TransferControl token,long duration,Action<long> progress){
   token.Check();
   StringBuilder output=new StringBuilder(),errors=new StringBuilder();
   using(Process process=new Process()){
    process.StartInfo=new ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
    process.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){lock(errors)if(errors.Length<4096)errors.AppendLine(e.Data);};
    process.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){
     if(e.Data==null)return;
     if(duration==0){lock(output)output.AppendLine(e.Data);return;}
     long time;
     if(e.Data.StartsWith("out_time_ms=")&&long.TryParse(e.Data.Substring(12),out time)&&progress!=null)
      progress(Math.Max(0,Math.Min(time,duration)));
    };
    process.Start();
    try{
     try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(Exception){}
     process.BeginErrorReadLine();process.BeginOutputReadLine();
     while(!process.WaitForExit(150))token.Check();
     process.WaitForExit();token.Check();
     if(process.ExitCode!=0)throw new IOException(Path.GetFileNameWithoutExtension(tool)+" • "+errors);
    }finally{if(!process.HasExited){process.Kill();process.WaitForExit();}}
   }
   return output.ToString();
  }
  XmlDocument Inspect(string path,TransferControl token){
   XmlDocument doc=new XmlDocument{XmlResolver=null};
   doc.LoadXml(Run(probe,"-v error -of xml -show_streams -show_format "+JoinPlanner.Quote(path),token,0,null));return doc;
  }
  static double Ratio(string value){
   if(String.IsNullOrEmpty(value))return 0;
   string[] parts=value.Split('/');double a,b=1;
   if(!Double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out a))return 0;
   if(parts.Length>1&&(!Double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out b)||b==0))return 0;
   return a/b;
  }
  static double Seconds(XmlElement item,string key){
   double value;
   return item!=null&&Double.TryParse(item.GetAttribute(key),NumberStyles.Float,CultureInfo.InvariantCulture,out value)?value:Double.NaN;
  }
  public static SourceMedia Describe(XmlDocument doc,string path){
   XmlElement v=(XmlElement)doc.SelectSingleNode("//stream[@codec_type='video' and not(disposition/@attached_pic='1')]")??(XmlElement)doc.SelectSingleNode("//stream[@codec_type='video']");
   XmlNodeList audio=doc.SelectNodes("//stream[@codec_type='audio']");
   if(v==null)throw new InvalidDataException("Sem vídeo em "+path);
   double seconds=Seconds(v,"duration");
   if(Double.IsNaN(seconds))seconds=Seconds(doc["ffprobe"]["format"],"duration");
   if(!(seconds>0)||Double.IsInfinity(seconds))throw new InvalidDataException("Duração inválida");
   SourceMedia media=new SourceMedia{Path=path,Seconds=seconds,Width=Int32.Parse(v.GetAttribute("width")),Height=Int32.Parse(v.GetAttribute("height"))};
   media.Codec=v.GetAttribute("codec_name");media.Transfer=v.GetAttribute("color_transfer");
   media.Hdr=media.Transfer=="arib-std-b67"||media.Transfer=="smpte2084";
   double real=Ratio(v.GetAttribute("r_frame_rate")),average=Ratio(v.GetAttribute("avg_frame_rate"));
   media.AverageRate=average;
   // Phones write a nominal rate that differs from the measured average when timing varies.
   media.Variable=real>0&&average>0&&Math.Abs(real-average)/real>0.0005;
   media.Rate=media.Variable||real<=0||real>120?average:real;
   string order=v.GetAttribute("field_order");
   media.Interlaced=order=="tt"||order=="bb"||order=="tb"||order=="bt";media.TopFirst=order=="tt";
   XmlElement matrix=(XmlElement)v.SelectSingleNode("side_data_list/side_data[@rotation]");
   XmlElement tag=(XmlElement)v.SelectSingleNode("tags/tag[@key='rotate']");
   int rotation;
   if(matrix!=null&&Int32.TryParse(matrix.GetAttribute("rotation"),out rotation))media.Rotation=rotation;
   else if(tag!=null&&Int32.TryParse(tag.GetAttribute("value"),out rotation))media.Rotation=rotation;
   foreach(XmlNode track in audio){
    int channels=Int32.Parse(track.Attributes["channels"].Value);
    media.Tracks.Add(channels);media.Channels+=channels;
   }
   if(audio.Count>0){
    double a=Seconds((XmlElement)audio[0],"start_time"),b=Seconds(v,"start_time");
    if(!Double.IsNaN(a)&&!Double.IsNaN(b))media.AudioDelay=a-b;
   }
   return media;
  }
  public SourceMedia Source(string path,TransferControl token){return Describe(Inspect(path,token),path);}
  public bool CanToneMap(TransferControl token){
   lock(ZScale){
    bool known;if(ZScale.TryGetValue(encoder,out known))return known;
    bool value=false;
    try{value=Run(encoder,"-hide_banner -filters",token,0,null).Contains(" zscale ");}catch(IOException){}
    ZScale[encoder]=value;return value;
   }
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
  public static int Workers(OutputProfile p,int clips){
   int cores=Environment.ProcessorCount;
   int wanted=p.Workers>0?p.Workers:cores>=12?3:cores>=4?2:1;
   long free=Native.FreeMemory();
   if(free>0)wanted=(int)Math.Min(wanted,Math.Max(1,free/MemoryPerWorker));
   return Math.Max(1,Math.Min(wanted,clips));
  }
  // Called with (done, total) while converting; Stage tells which step is running.
  public Action<string> Stage;
  public string Render(RenderJob job,TransferControl token){
   string name=job.Profile.FileName(job.VideoId,job.Test);
   JoinPlanner planner=new JoinPlanner();
   List<Segment> plan=planner.Plan(job);
   string dir=Path.Combine(Path.GetTempPath(),"airspeed-"+Guid.NewGuid().ToString("N"));
   if(!Slot.WaitOne(0))throw new RenderBusyException();
   try{
    Directory.CreateDirectory(dir);
    string output=Path.Combine(dir,name);
    bool toneMap=false;
    foreach(SourceMedia m in job.Inputs)if(m.Hdr){toneMap=CanToneMap(token);break;}
    long total=0;foreach(Segment s in plan)total+=(long)(JoinPlanner.SecondsAt(s.Frames)*1000000);
    long[] done=new long[plan.Count];
    Action report=delegate{
     if(token.Progress==null)return;
     long sum=0;lock(done)foreach(long d in done)sum+=d;
     token.Progress(sum*95/100,total);
    };
    string[] files=new string[plan.Count];
    for(int i=0;i<plan.Count;i++)files[i]=Path.Combine(dir,"part"+i.ToString("000")+".mxf");
    int workers=Workers(job.Profile,plan.Count),next=0,finished=0;
    TransferControl local=new TransferControl();Exception failure=null;object gate=new object();
    List<Thread> threads=new List<Thread>();
    for(int w=0;w<workers;w++){
     Thread thread=new Thread(delegate(){
      while(true){
       int index;
       lock(gate){if(failure!=null||next>=plan.Count)return;index=next++;}
       Segment s=plan[index];
       try{
        Run(encoder,planner.Segment(job,s,files[index],toneMap),local,(long)(JoinPlanner.SecondsAt(s.Frames)*1000000),
         delegate(long time){lock(done)done[index]=time;report();});
        lock(done)done[index]=(long)(JoinPlanner.SecondsAt(s.Frames)*1000000);report();
        lock(gate){finished++;if(Stage!=null)Stage("Convertendo clipes • "+finished+" de "+plan.Count);}
       }catch(Exception ex){lock(gate){if(failure==null)failure=ex;}local.Cancelled=true;return;}
      }
     }){IsBackground=true,Name="render-"+w};
     threads.Add(thread);
    }
    if(Stage!=null)Stage("Convertendo clipes • 0 de "+plan.Count+(workers>1?" • "+workers+" em paralelo":""));
    foreach(Thread t in threads)t.Start();
    while(true){
     bool alive=false;foreach(Thread t in threads)if(t.IsAlive)alive=true;
     if(!alive)break;
     if(token.Cancelled)local.Cancelled=true;
     Thread.Sleep(100);
    }
    token.Check();
    if(failure!=null)throw failure;
    if(Stage!=null)Stage("Juntando "+plan.Count+" clipes sem recompressão…");
    if(plan.Count==1)File.Move(files[0],output);
    else{
     string list=Path.Combine(dir,"join.txt");
     File.WriteAllText(list,JoinPlanner.List(files),new UTF8Encoding(false));
     Run(encoder,planner.Join(list,output,job.Profile),token,0,null);
     foreach(string f in files)File.Delete(f);File.Delete(list);
    }
    if(token.Progress!=null)token.Progress(total*98/100,total);
    if(Stage!=null)Stage("Validando MXF com ffprobe…");
    Validate(output,job.Profile,token);
    if(token.Progress!=null)token.Progress(total,total);
    return output;
   }catch{if(Directory.Exists(dir))Directory.Delete(dir,true);throw;}
   finally{Slot.Release();}
  }
 }
}
