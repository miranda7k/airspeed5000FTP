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
  public static OutputProfile LoadProfile(Profile p){string path=Local(p,".xml");return File.Exists(path)?Checked(path):DefaultProfile();}
  // The station's format, for work that does not belong to one AirSpeed.
  public static OutputProfile DefaultProfile(){return Checked(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"xdcam.xml"));}
  static OutputProfile Checked(string path){OutputProfile result=Read<OutputProfile>(path);result.Validate();return result;}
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

 // One clip of the program, or a stretch of a long one, converted on its own: memory stays flat and the processor is used in full.
 public class Segment {
  public int Index;
  // Offset counts frames from the clip's In point; StartFrame counts from the start of the program.
  public long StartFrame,Offset,Frames,Samples;
 }

 public struct SizeD {public double Width,Height;}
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
  // Which file and stream hold a channel, counting channels from 1 across all tracks. file is -1 when it is the picture's own file.
  static void Locate(SourceMedia media,int channel,out int file,out int track,out int position){
   if(media.Channels==1)channel=1;
   if(channel<1||channel>media.Channels)throw new InvalidDataException("Canal "+channel+" indisponível em "+media.Name);
   for(int f=media.Sounds.Count==0?-1:0;f<media.Sounds.Count;f++){
    List<int> tracks=f<0?media.Tracks:media.Sounds[f].Tracks;
    for(track=0;track<tracks.Count;track++){
     if(channel<=tracks[track]){file=f;position=channel-1;return;}
     channel-=tracks[track];
    }
   }
   throw new InvalidDataException("Faixa de áudio ausente.");
  }
  // Separate audio files needed for the two channels, in input order.
  static List<int> SoundInputs(SourceMedia m,int left,int right){
   List<int> files=new List<int>();if(m.Channels==0||m.Sounds.Count==0)return files;
   foreach(int channel in new int[]{left,right}){int file,track,position;Locate(m,channel,out file,out track,out position);if(!files.Contains(file))files.Add(file);}
   return files;
  }
  static string Channel(SourceMedia media,int firstSound,List<int> files,int channel){
   int file,track,position;Locate(media,channel,out file,out track,out position);
   if(file>=0&&media.Sounds[file].Silent)track=position=0;
   return "["+(file<0?0:firstSound+files.IndexOf(file))+":a:"+track+"]pan=mono|c0=c"+position;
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
  // Splits long clips so one clip can use every core. Cuts fall on whole GOPs of the output, so joining the pieces gives the same stream.
  // Transport streams have no reliable index to start from the middle, and stay whole.
  public static bool Splittable(SourceMedia m){
   string x=(Path.GetExtension(m.Path)??"").ToLowerInvariant();return x==".mov"||x==".mp4"||x==".m4v"||x==".mxf"||x==".mkv"||x==".3gp";
  }
  public static List<Segment> Split(RenderJob job,List<Segment> plan,int workers){
   // Multiples of 5 frames last a whole number of audio samples and of microseconds.
   long unit=job.Profile.Gop;while(unit%5!=0)unit+=job.Profile.Gop;
   long total=0;foreach(Segment s in plan)total+=s.Frames;
   long size=Math.Max(150,Math.Min(1800,total/Math.Max(1,workers*3)));size=(size+unit-1)/unit*unit;
   List<Segment> result=new List<Segment>();
   foreach(Segment s in plan){
    long parts=workers<2||!Splittable(job.Inputs[s.Index])||Copyable(job.Inputs[s.Index],job.Template,job.Profile)?1:Math.Max(1,s.Frames/size),step=(s.Frames/parts+unit-1)/unit*unit;
    for(long at=0;at<s.Frames;){
     long n=Math.Min(step,s.Frames-at);
     // A very short tail costs more to start than to convert.
     if(s.Frames-at-n<step/4)n=s.Frames-at;
     result.Add(new Segment{Index=s.Index,StartFrame=s.StartFrame+at,Offset=at,Frames=n});at+=n;
    }
   }
   return result;
  }
  static string Time(double start,string path,double length,string options){
   // A negative start happens when the picture begins before the separate audio: the file is delayed instead.
   return options+(start>0?"-ss "+Number(start)+" ":start<0?"-itsoffset "+Number(-start)+" ":"")+"-t "+Number(length+1)+" -i "+Quote(path)+" ";
  }
  // Picture of one clip, starting `offset` seconds after its In point, and the backdrop when there is one.
  static string PictureInputs(SourceMedia m,Backdrop b,double offset,double length,string rate,string options){
   return (m.Black?"-f lavfi -i color=c=black:s=1920x1080:r="+FrameRate+":d="+Number(length+1)+" ":Time(m.In+offset,m.Path,length,options))+(b!=null?"-loop 1 -framerate "+rate+" -i "+Quote(b.ImagePath)+" ":"");
  }
  static string SoundInputs(SourceMedia m,List<int> files,double offset,double length){
   string args="";foreach(int f in files)args+=m.Sounds[f].Silent?"-f lavfi -t "+Number(length+1)+" -i anullsrc=r=48000:cl=mono ":Time(m.In+offset+m.Sounds[f].Shift,m.Sounds[f].Path,length,"");return args;
  }
  static bool Native(SourceMedia m,Backdrop b,OutputProfile p,bool field){
   return field&&b==null&&!m.Reframed&&!m.Hdr&&!m.Portrait&&m.Interlaced&&m.TopFirst&&!m.Variable&&Math.Abs(m.Rate-29.97)<0.02&&m.Width==p.Width&&m.Height==p.Height;
  }
  // The whole clip already is what the station plays: nothing to gain from decoding and encoding it again.
  public static bool Copyable(SourceMedia m,Backdrop b,OutputProfile p){
   return p.CopyNative&&Native(m,b,p,true)&&m.In<=0&&m.End>=m.Seconds-0.0005&&m.Codec==p.Video&&m.CodecProfile=="4:2:2"&&m.Pixel==p.Pixel&&m.Bitrate==p.Bitrate;
  }
  public static string Copy(SourceMedia m,long frames,string output,OutputProfile p){
   return "-nostdin -n -v error -progress pipe:1 -i "+Quote(m.Path)+" -map 0:v:0 -c copy -frames:v "+frames+" -map_metadata -1 -f "+p.Container+" "+Quote(output);
  }
  static string ToneMap(SourceMedia m){
   string trc=m.Transfer=="smpte2084"?"smpte2084":"arib-std-b67";
   return ",zscale=tin="+trc+":min=bt2020nc:pin=bt2020:rin=tv:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv";
  }
  // Size of the picture inside a w × h window, and what is cut or left empty around it.
  static string Fit(SourceMedia m,int w,int h){
   bool plain=!m.Reframed;Framing mode=m.Mode==Framing.Blur?Framing.Fit:m.Mode;
   if(plain||mode==Framing.Fit&&m.Zoom<=1)
    return "scale=w='max(2,trunc(min("+w+","+h+"*dar)*"+Number(plain?1:m.Zoom)+"/2)*2)':h='max(2,trunc(min("+h+","+w+"/dar)*"+Number(plain?1:m.Zoom)+"/2)*2)':flags=bicubic,setsar=1";
   string z=Number(Math.Max(0.1,Math.Min(8,m.Zoom)));
   string sw=mode==Framing.Stretch?w.ToString():(mode==Framing.Fill?"max(":"min(")+w+","+h+"*dar)",sh=mode==Framing.Stretch?h.ToString():(mode==Framing.Fill?"max(":"min(")+h+","+w+"/dar)";
   return "scale=w='max(2,trunc("+sw+"*"+z+"/2)*2)':h='max(2,trunc("+sh+"*"+z+"/2)*2)':flags=bicubic,setsar=1"+
    ",crop=w='min(iw,"+w+")':h='min(ih,"+h+")':x='(iw-ow)*"+Number(0.5-m.PanX/2)+"':y='(ih-oh)*"+Number(0.5-m.PanY/2)+"'";
  }
  static string Place(double pan,string room){return "trunc(("+room+")*"+Number(0.5+pan/2)+"/2)*2";}
  // Size of the picture in a w × h window, to move it with the mouse.
  public static SizeD PictureSize(SourceMedia m,double w,double h){
   double dar=m.Height==0?16.0/9:(double)m.Width/m.Height;if(m.Portrait)dar=1/dar;
   double fw=Math.Min(w,h*dar),fh=Math.Min(h,w/dar);
   if(m.Mode==Framing.Fill){fw=Math.Max(w,h*dar);fh=Math.Max(h,w/dar);}else if(m.Mode==Framing.Stretch){fw=w;fh=h;}
   return new SizeD{Width=fw*m.Zoom,Height=fh*m.Zoom};
  }
  // Video for one clip at a canvas of cw × ch. field=true builds the 1080i59.94 signal; false builds a progressive preview.
  // lead = seconds decoded before the first frame, for pieces that start in the middle of a clip.
  public static string Video(SourceMedia m,Backdrop b,OutputProfile p,int cw,int ch,bool field,bool toneMap,string pixel,long frames,double lead){
   StringBuilder g=new StringBuilder("[0:v:0]");
   bool twice=field&&m.DoubleRate;
   string rate=twice?FieldRate:FrameRate,start=":start_time="+Number(lead);
   if(Native(m,b,p,field))g.Append("fps="+FrameRate+start+",setsar=1,format="+pixel);
   else{
    if(m.Interlaced)g.Append("yadif=mode="+(twice?"send_field":"send_frame")+":parity=auto:deint=all,");
    double k=(double)cw/p.Width;
    int w=b==null?cw:Even(b.W*k),h=b==null?ch:Even(b.H*k);
    // Scale at the source rate, before any frame duplication, keeping the display aspect.
    bool blur=b==null&&m.Mode==Framing.Blur;
    if(blur)g.Append("split[front][back];[back]scale=w='max(2,trunc(max(480,270*dar)/2)*2)':h='max(2,trunc(max(270,480/dar)/2)*2)':flags=fast_bilinear,setsar=1,crop=480:270,boxblur=12:2,eq=brightness=-0.08:saturation=0.8,scale="+cw+":"+ch+":flags=bilinear,setsar=1[soft];[front]");
    g.Append(Fit(m,w,h));
    if(blur)g.Append("[sharp];[soft][sharp]overlay=x='"+Place(m.PanX,"W-w")+"':y='"+Place(m.PanY,"H-h")+"'");
    if(m.Hdr&&toneMap)g.Append(ToneMap(m));
    g.Append(",fps="+rate+start);
    if(b!=null){
     int x=(int)Math.Round(b.X*k/2)*2,y=(int)Math.Round(b.Y*k/2)*2;
     g.Append("[fit];[1:v]"+(cw!=p.Width?"scale="+cw+":"+ch+",":"")+"setsar=1[bg];[bg][fit]overlay=x='"+x+"+"+Place(m.PanX,w+"-w")+"':y='"+y+"+"+Place(m.PanY,h+"-h")+"':shortest=1");
    }else if(!blur)g.Append(",pad="+cw+":"+ch+":x='"+Place(m.PanX,"ow-iw")+"':y='"+Place(m.PanY,"oh-ih")+"':color=black");
    g.Append(",format="+pixel);
    if(twice)g.Append(",tinterlace=mode=interleave_top");
   }
   if(field)g.Append(",setfield=tff");
   g.Append(",tpad=stop_mode=clone:stop=-1,trim=end_frame="+frames+",setpts=N/("+FrameRate+")/TB[v]");
   return g.ToString();
  }
  static string Audio(SourceMedia m,int firstSound,List<int> files,int left,int right,int rate,long samples){
   if(m.Channels==0)return "anullsrc=r="+rate+":cl=stereo,atrim=end_sample="+samples+"[a]";
   return Channel(m,firstSound,files,left)+",aresample="+rate+"[l];"+Channel(m,firstSound,files,right)+",aresample="+rate+"[r];"+
    "[l][r]join=inputs=2:channel_layout=stereo:map=0.0-FL|1.0-FR,aresample="+rate+":async=1:first_pts=0,apad,atrim=end_sample="+samples+",asetpts=N/SR/TB[a]";
  }
  // Frames decoded before a piece that starts in the middle of a clip: long enough to reach a key frame of XDCAM and to settle the deinterlacer.
  const long LeadFrames=30;
  static string Encoder(OutputProfile p){
   return " -map_metadata -1 -c:v "+p.Video+" -pix_fmt "+p.Pixel+" -flags +ildct+ilme+cgop -top 1 -r "+p.Frames+"/"+p.Scale+
    " -b:v "+p.Bitrate+" -minrate "+p.Bitrate+" -maxrate "+p.Bitrate+" -bufsize "+p.Buffer+
    " -g "+p.Gop+" -bf "+p.BFrames+" -sc_threshold 1000000000";
  }
  // The picture of one piece, without sound.
  public string Picture(RenderJob job,Segment piece,string output,bool toneMap,int threads){
   OutputProfile p=job.Profile;SourceMedia m=job.Inputs[piece.Index];Backdrop b=job.Template;
   string rate=Native(m,b,p,true)||!m.DoubleRate?FrameRate:FieldRate,limit=threads>0?"-threads "+threads+" ":"";
   double offset=SecondsAt(piece.Offset),lead=piece.Offset==0?0:Math.Min(SecondsAt(LeadFrames),m.In+offset);
   return "-nostdin -n -v error -progress pipe:1 "+(threads>0?"-filter_complex_threads "+threads+" ":"")+PictureInputs(m,b,offset-lead,SecondsAt(piece.Frames)+lead,rate,limit)+
    "-filter_complex "+Quote(Video(m,b,p,p.Width,p.Height,true,toneMap,p.Pixel,piece.Frames,lead))+" -map [v] -an"+Encoder(p)+(threads>0?" -threads "+threads:"")+" -f "+p.Container+" "+Quote(output);
  }
  // The sound of one whole clip.
  public string Sound(RenderJob job,Segment segment,string output){
   SourceMedia m=job.Inputs[segment.Index];List<int> files=SoundInputs(m,job.Left,job.Right);
   return "-nostdin -n -v error -progress pipe:1 "+(m.Channels==0?"":files.Count>0?SoundInputs(m,files,0,m.Duration):Time(m.In,m.Path,m.Duration,"-vn "))+
    "-filter_complex "+Quote(Audio(m,0,files,job.Left,job.Right,job.Profile.Rate,segment.Samples))+" -map [a] -map_metadata -1 -c:a "+job.Profile.Audio+" -ar "+job.Profile.Rate+" -ac "+job.Profile.Channels+" -rf64 auto -f wav "+Quote(output);
  }
  // Every channel of a whole clip in its own file of plain samples, on the same time base as the picture. Channels count from 1.
  public static string Mono(SourceMedia m,List<int> channels,long samples,List<string> outputs){
   List<int> files=new List<int>();if(m.Sounds.Count>0)foreach(int c in channels){int file,track,position;Locate(m,c,out file,out track,out position);if(!files.Contains(file))files.Add(file);}
   StringBuilder graph=new StringBuilder(),maps=new StringBuilder();
   for(int i=0;i<channels.Count;i++){
    graph.Append((i>0?";":"")+Channel(m,0,files,channels[i])+",aresample=48000:async=1:first_pts=0,apad,atrim=end_sample="+samples+",asetpts=N/SR/TB[a"+i+"]");
    maps.Append(" -map [a"+i+"] -map_metadata -1 -c:a pcm_s24le -ar 48000 -ac 1 -f s24le "+Quote(outputs[i]));
   }
   return "-nostdin -n -v error -progress pipe:1 "+(files.Count>0?SoundInputs(m,files,0,m.Duration):Time(m.In,m.Path,m.Duration,"-vn "))+"-filter_complex "+Quote(graph.ToString())+maps;
  }
  // The picture of a finished MXF as a plain stream, without compressing it again.
  public static string Plain(string source,string output){
   return "-nostdin -n -v error -progress pipe:1 -i "+Quote(source)+" -map 0:v:0 -an -c copy -map_metadata -1 -f mpeg2video "+Quote(output);
  }
  // Picture and sound of a short clip in a single step.
  public string Segment(RenderJob job,Segment segment,string output,bool toneMap){
   OutputProfile p=job.Profile;SourceMedia m=job.Inputs[segment.Index];Backdrop b=job.Template;
   string rate=Native(m,b,p,true)||!m.DoubleRate?FrameRate:FieldRate;List<int> files=SoundInputs(m,job.Left,job.Right);
   return "-nostdin -n -v error -progress pipe:1 "+PictureInputs(m,b,0,m.Duration,rate,"")+SoundInputs(m,files,0,m.Duration)+
    "-filter_complex "+Quote(Video(m,b,p,p.Width,p.Height,true,toneMap,p.Pixel,segment.Frames,0)+";"+Audio(m,b==null?1:2,files,job.Left,job.Right,p.Rate,segment.Samples))+
    " -map [v] -map [a]"+Encoder(p)+" -c:a "+p.Audio+" -ar "+p.Rate+" -ac "+p.Channels+" -f "+p.Container+" "+Quote(output);
  }
  // Pieces share codec settings and closed GOPs, so they are joined without re-encoding.
  public string Join(string pictures,string sounds,string output,OutputProfile p){
   return "-nostdin -n -v error -progress pipe:1 -f concat -safe 0 -i "+Quote(pictures)+" -f concat -safe 0 -i "+Quote(sounds)+" -map 0:v -map 1:a -c copy -map_metadata -1 -f "+p.Container+" "+Quote(output);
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
   return "-nostdin -v error "+PictureInputs(m,job.Template,offset,m.Duration-offset,FrameRate,"")+"-filter_complex "+
    Quote(Video(m,job.Template,job.Profile,width,height,false,toneMap,"bgr24",frames,0))+" -map [v] -f rawvideo -pix_fmt bgr24 pipe:1";
  }
  public static string PreviewAudio(RenderJob job,int index,double offset){
   SourceMedia m=job.Inputs[index];List<int> files=SoundInputs(m,job.Left,job.Right);
   long frames=Math.Max(1,FramesOf(m.Duration)-FramesOf(offset));
   return "-nostdin -v error "+(m.Channels==0?"":files.Count>0?SoundInputs(m,files,offset,m.Duration-offset):Time(m.In+offset,m.Path,m.Duration-offset,"-vn "))+"-filter_complex "+
    Quote(Audio(m,0,files,job.Left,job.Right,48000,(long)Math.Round(SecondsAt(frames)*48000)))+" -map [a] -f s16le -ac 2 -ar 48000 pipe:1";
  }
  public static string Still(SourceMedia m,double at,int width,int height){
   return "-nostdin -v error -ss "+Number(Math.Max(0,at))+" -i "+Quote(m.Path)+" -frames:v 1 -vf "+
    Quote("scale="+width+":"+height+":force_original_aspect_ratio=decrease,pad="+width+":"+height+":(ow-iw)/2:(oh-ih)/2")+" -f rawvideo -pix_fmt bgr24 pipe:1";
  }
  // The picture that the Interplay shows for the clip: it keeps 400x300, so the bars are made here instead of squeezing the image.
  public static string Headframe(string source,double at,string output){
   return "-nostdin -n -v error -progress pipe:1 -ss "+Number(Math.Max(0,at))+" -i "+Quote(source)+" -map 0:v:0 -frames:v 1 -vf yadif,scale=400:224:out_range=pc,pad=400:300:0:38,format=yuvj420p -c:v mjpeg -q:v 3 -map_metadata -1 -f mjpeg "+Quote(output);
  }
  // One small frame for the lists, in the shape the camera recorded. Only to look at.
  public static string Glance(string source,double at,string output){
   return "-nostdin -n -v error -progress pipe:1 -threads 1 -ss "+Number(Math.Max(0,at))+" -i "+Quote(source)+" -map 0:v:0 -frames:v 1 -vf scale=256:144:force_original_aspect_ratio=decrease:force_divisible_by=2,setsar=1,pad=256:144:-1:-1 -c:v png -map_metadata -1 -f image2 -update 1 "+Quote(output);
  }
  // Peaks follow the picture's time, also when the sound comes from another file.
  public static string Waveform(SourceMedia m){
   if(m.Sounds.Count==0)return "-nostdin -v error -i "+Quote(m.Path)+" -map 0:a:0 -ac 1 -ar 8000 -f s16le pipe:1";
   SoundFile first=m.Sounds.Find(delegate(SoundFile s){return !s.Silent;});double shift=first.Shift;int delay=(int)Math.Round(-shift*1000);
   return "-nostdin -v error "+(shift>0?"-ss "+Number(shift)+" ":"")+"-i "+Quote(first.Path)+" -map 0:a:0 "+(delay>0?"-af adelay="+delay+":all=1 ":"")+"-ac 1 -ar 8000 -t "+Number(m.Seconds)+" -f s16le pipe:1";
  }
  // A light copy for the web or messaging, made from a finished MXF.
  public static string Light(string source,string output){
   return "-nostdin -n -v error -progress pipe:1 -i "+Quote(source)+" -vf yadif=mode=send_field:parity=tff,scale=1280:720:flags=bicubic,format=yuv420p -c:v libx264 -preset veryfast -crf 21 -c:a aac -b:a 192k -movflags +faststart -map_metadata -1 -f mp4 "+Quote(output);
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
  // Every conversion of the program takes its ffmpeg processes from the same number, so several clips together do not fight for the processor.
  // A clip with nothing running goes first; what is left goes to the oldest clip, so the first ones finish soon.
  internal sealed class Turns {
   readonly object gate=new object();readonly List<object> clips=new List<object>();readonly Dictionary<object,int> running=new Dictionary<object,int>(),waiting=new Dictionary<object,int>();int used;
   public int Most;
   public void Open(object clip){lock(gate){clips.Add(clip);running[clip]=0;waiting[clip]=0;}}
   public void Close(object clip){lock(gate){clips.Remove(clip);running.Remove(clip);waiting.Remove(clip);Monitor.PulseAll(gate);}}
   object First(){object best=null;foreach(object c in clips)if(waiting[c]>0){if(running[c]==0)return c;if(best==null)best=c;}return best;}
   public void Enter(object clip,int limit,long memory,TransferControl token){
    lock(gate){
     waiting[clip]++;
     try{
      while(true){
       token.Check();
       if(used<limit&&First()==clip){long free=used==0?0:Native.FreeMemory();if(free<=0||free-512>=memory){used++;running[clip]++;if(used>Most)Most=used;return;}}
       Monitor.Wait(gate,200);
      }
     }finally{waiting[clip]--;Monitor.PulseAll(gate);}
    }
   }
   public void Leave(object clip){lock(gate){used--;running[clip]--;Monitor.PulseAll(gate);}}
  }
  internal static readonly Turns Processes=new Turns();
  static int Limit(OutputProfile p){return p.Workers>0?p.Workers:Math.Max(1,Math.Min(16,(Environment.ProcessorCount*3+3)/4));}
  static readonly Dictionary<string,bool> ZScale=new Dictionary<string,bool>();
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
     while(!process.WaitForExit(50))token.Check();
     process.WaitForExit();token.Check();
     if(process.ExitCode!=0)throw new IOException(Path.GetFileNameWithoutExtension(tool)+" • "+errors);
    }finally{if(!process.HasExited){process.Kill();process.WaitForExit();}}
   }
   return output.ToString();
  }
  // One conversion with progress in microseconds.
  internal void Convert(string args,double seconds,TransferControl token,Action<long> progress){Run(encoder,args,token,Math.Max(1,(long)(seconds*1000000)),progress);}
  internal XmlDocument Inspect(string path,TransferControl token){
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
   media.Codec=v.GetAttribute("codec_name");media.Transfer=v.GetAttribute("color_transfer");media.Pixel=v.GetAttribute("pix_fmt");media.CodecProfile=v.GetAttribute("profile");Int64.TryParse(v.GetAttribute("bit_rate"),out media.Bitrate);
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
    // iPhones also record a spatial track in a format of their own.
    XmlAttribute codec=track.Attributes["codec_name"];if(channels<1||codec==null||codec.Value==""||codec.Value=="unknown"||codec.Value=="none")media.Unreadable.Add(media.Tracks.Count);
    media.Tracks.Add(channels);media.Channels+=channels;
   }
   XmlElement clock=(XmlElement)doc.SelectSingleNode("//tag[@key='timecode']");if(clock!=null)media.Timecode=clock.GetAttribute("value");
   if(audio.Count>0){
    double a=Seconds((XmlElement)audio[0],"start_time"),b=Seconds(v,"start_time");
    if(!Double.IsNaN(a)&&!Double.IsNaN(b))media.AudioDelay=a-b;
   }
   return media;
  }
  public SourceMedia Source(string path,TransferControl token){return Describe(Inspect(path,token),path);}
  // Channels of each audio stream of a file that has no picture.
  public List<int> SoundTracks(string path,TransferControl token){List<int> list=new List<int>();foreach(XmlNode track in Inspect(path,token).SelectNodes("//stream[@codec_type='audio']"))list.Add(Int32.Parse(track.Attributes["channels"].Value));return list;}
  public void Light(string source,string output,double seconds,TransferControl token){long total=(long)(seconds*1000000);Run(encoder,JoinPlanner.Light(source,output),token,Math.Max(1,total),delegate(long time){if(token.Progress!=null)token.Progress(time,total);});}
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
  // A copied clip must start on a closed GOP and bring every frame; otherwise it is converted like any other.
  bool Intact(string file,long frames,TransferControl token){
   byte[] head=new byte[1<<20];int n;using(FileStream s=File.OpenRead(file))n=Pipes.Fill(s,head,head.Length);
   bool closed=false;
   for(int i=0;i+7<n;i++)if(head[i]==0&&head[i+1]==0&&head[i+2]==1&&head[i+3]==0xB8){closed=(head[i+7]&0x40)!=0;break;}
   if(!closed)return false;
   string count=Run(probe,"-v error -select_streams v:0 -count_packets -show_entries stream=nb_read_packets -of csv=p=0 "+JoinPlanner.Quote(file),token,0,null).Trim().TrimEnd(',');
   return count==frames.ToString();
  }
  // Free memory one conversion may need, by the size of what it decodes.
  public static long MemoryFor(RenderJob job){
   long pixels=0;foreach(SourceMedia m in job.Inputs)pixels=Math.Max(pixels,(long)m.Width*m.Height);
   return pixels>3000000?1200:600;
  }
  // Three conversions for every four logical processors, while memory allows.
  public static int Workers(OutputProfile p,long memory){
   int wanted=p.Workers>0?p.Workers:Math.Max(1,Math.Min(8,(Environment.ProcessorCount*3+3)/4));
   long free=Native.FreeMemory();
   if(free>0)wanted=(int)Math.Min(wanted,Math.Max(1,(free-512)/memory));
   return Math.Max(1,wanted);
  }
  // Called with (done, total) while converting; Stage tells which step is running.
  public Action<string> Stage;
  // Waits for another conversion to finish instead of refusing to start.
  public bool Patient;
  // A check-in: it does not wait for other clips, only shares the processes with them.
  public bool Together;
  public string Render(RenderJob job,TransferControl token){
   string name=job.Profile.FileName(job.VideoId,job.Test);
   JoinPlanner planner=new JoinPlanner();
   List<Segment> plan=planner.Plan(job);
   string dir=Path.Combine(Path.GetTempPath(),"airspeed-"+Guid.NewGuid().ToString("N"));
   if(Together){}
   else if(Patient)while(!Slot.WaitOne(200)){if(Stage!=null)Stage("Aguardando outra conversão terminar");token.Check();}
   else if(!Slot.WaitOne(0))throw new InvalidOperationException("Já existe uma montagem em andamento.");
   object turn=new object();Processes.Open(turn);long memory=MemoryFor(job);int limit=Limit(job.Profile);
   try{
    Directory.CreateDirectory(dir);
    string output=Path.Combine(dir,name);
    bool toneMap=false;
    foreach(SourceMedia m in job.Inputs)if(m.Hdr){toneMap=CanToneMap(token);break;}
    int workers=Workers(job.Profile,memory);List<Segment> pieces=JoinPlanner.Split(job,plan,workers);
    workers=Math.Min(workers,pieces.Count);
    // Each entry is one ffmpeg: a short single clip in one step, or pictures and sounds that are joined at the end.
    bool single=pieces.Count==1&&!JoinPlanner.Copyable(job.Inputs[0],job.Template,job.Profile);Dictionary<int,int> copies=new Dictionary<int,int>();List<string> commands=new List<string>(),pictures=new List<string>(),sounds=new List<string>();List<long> lengths=new List<long>();
    // Every process may use the whole processor: the last one running is not left with a share of it.
    int threads=workers<2?0:Math.Min(8,Environment.ProcessorCount);
    for(int i=0;i<pieces.Count;i++){
     string file=Path.Combine(dir,"part"+i.ToString("0000")+".mxf");pictures.Add(file);
     if(single)pieces[i].Samples=plan[0].Samples;
     bool copy=JoinPlanner.Copyable(job.Inputs[pieces[i].Index],job.Template,job.Profile);
     if(copy)copies[plan.Count+i]=i;
     commands.Add(copy?JoinPlanner.Copy(job.Inputs[pieces[i].Index],pieces[i].Frames,file,job.Profile):single?planner.Segment(job,pieces[i],file,toneMap):planner.Picture(job,pieces[i],file,toneMap,threads));lengths.Add((long)(JoinPlanner.SecondsAt(pieces[i].Frames)*1000000));
    }
    long total=0;foreach(long n in lengths)total+=n;
    if(!single)for(int i=0;i<plan.Count;i++){
     string file=Path.Combine(dir,"sound"+i.ToString("0000")+".wav");sounds.Add(file);
     // Sound is quick to convert: it runs along with the pictures and does not count for the progress bar.
     commands.Insert(i,planner.Sound(job,plan[i],file));lengths.Insert(i,0);
    }
    long[] done=new long[commands.Count];
    Action report=delegate{
     if(token.Progress==null)return;
     long sum=0;lock(done)foreach(long d in done)sum+=d;
     token.Progress(sum*93/100,total);
    };
    // Longest first, so the end does not wait for one late conversion. Sounds go before everything.
    int[] order=new int[commands.Count];for(int i=0;i<order.Length;i++)order[i]=i;
    Array.Sort(order,delegate(int a,int b){long x=lengths[a]==0?Int64.MaxValue:lengths[a],y=lengths[b]==0?Int64.MaxValue:lengths[b];return x==y?a.CompareTo(b):y.CompareTo(x);});
    int next=0,finished=0;
    TransferControl local=new TransferControl();Exception failure=null;object gate=new object();
    List<Thread> threadList=new List<Thread>();
    for(int w=0;w<workers;w++){
     Thread thread=new Thread(delegate(){
      while(true){
       int index;
       lock(gate){if(failure!=null||next>=commands.Count)return;index=order[next++];}
       bool inside=false;
       try{
        Processes.Enter(turn,limit,memory,local);inside=true;
        long length=lengths[index];
        Run(encoder,commands[index],local,Math.Max(1,length),delegate(long time){if(length==0)return;lock(done)done[index]=time;report();});
        int copied;
        if(copies.TryGetValue(index,out copied)&&!Intact(pictures[copied],pieces[copied].Frames,local)){
         File.Delete(pictures[copied]);Run(encoder,planner.Picture(job,pieces[copied],pictures[copied],toneMap,threads),local,length,delegate(long time){lock(done)done[index]=time;report();});
        }
        lock(done)done[index]=length;report();
        lock(gate){if(length>0)finished++;if(Stage!=null&&finished>0)Stage("Convertendo • "+finished+" de "+pieces.Count+(single?"":" trechos"));}
       }catch(Exception ex){lock(gate){if(failure==null)failure=ex;}local.Cancelled=true;return;}
       finally{if(inside)Processes.Leave(turn);}
      }
     }){IsBackground=true,Name="render-"+w};
     threadList.Add(thread);
    }
    if(Stage!=null)Stage("Convertendo • "+(single?"1 clipe":"0 de "+pieces.Count+" trechos • "+workers+" em paralelo"));
    foreach(Thread t in threadList)t.Start();
    while(true){
     bool alive=false;foreach(Thread t in threadList)if(t.IsAlive)alive=true;
     if(!alive)break;
     if(token.Cancelled)local.Cancelled=true;
     Thread.Sleep(50);
    }
    token.Check();
    if(failure!=null)throw failure;
    if(single)File.Move(pictures[0],output);
    else{
     if(Stage!=null)Stage("Juntando "+(plan.Count==1?"os trechos":plan.Count+" clipes")+" sem recompressão…");
     string first=Path.Combine(dir,"pictures.txt"),second=Path.Combine(dir,"sounds.txt");
     File.WriteAllText(first,JoinPlanner.List(pictures),new UTF8Encoding(false));File.WriteAllText(second,JoinPlanner.List(sounds),new UTF8Encoding(false));
     Run(encoder,planner.Join(first,second,output,job.Profile),token,total,delegate(long time){if(token.Progress!=null)token.Progress(total*93/100+time*5/100,total);});
     foreach(string f in pictures)File.Delete(f);foreach(string f in sounds)File.Delete(f);File.Delete(first);File.Delete(second);
    }
    if(token.Progress!=null)token.Progress(total*98/100,total);
    if(Stage!=null)Stage("Validando MXF com ffprobe…");
    Validate(output,job.Profile,token);
    if(token.Progress!=null)token.Progress(total,total);
    return output;
   }catch{if(Directory.Exists(dir))Directory.Delete(dir,true);throw;}
   finally{Processes.Close(turn);if(!Together)Slot.Release();}
  }
 }
}
