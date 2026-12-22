using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace AirSpeed {
 public static class Thumbnails {
  public const int MaxBytes=8*1024*1024;
  public const string PortableUrl="https://github.com/GyanD/codexffmpeg/releases/download/4.4.1/ffmpeg-4.4.1-essentials_build.zip";
  static readonly Semaphore DecoderSlots=new Semaphore(1,1);
  public static string CacheDirectory {get{return Path.Combine(Path.GetDirectoryName(Settings.Location),"thumbnails");}}
  // A chosen or side-by-side FFmpeg wins only when its ffprobe is there too; otherwise the copy inside the exe is used.
  public static string Decoder(Profile profile){
   string loose=null;
   if(!String.IsNullOrEmpty(profile.ThumbnailDecoder)&&File.Exists(profile.ThumbnailDecoder))loose=profile.ThumbnailDecoder;
   if(loose==null)foreach(string relative in new string[]{"ffmpeg.exe",Path.Combine("tools","ffmpeg.exe")}){string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,relative);if(File.Exists(path)){loose=path;break;}}
   if(loose!=null&&File.Exists(Path.Combine(Path.GetDirectoryName(loose),"ffprobe"+Path.GetExtension(loose))))return loose;
   string inside=Bundled.Ffmpeg();
   return inside??loose;
  }
  public static string Key(Profile profile,ClipRow row){string value=profile.Id+"\n"+profile.Host+":"+profile.Port+"\n"+row.File.Path+"\n"+row.File.Size+"\n"+(row.File.Modified.HasValue?row.File.Modified.Value.Ticks.ToString():"")+"\n"+(row.Clip==null?"":row.Clip.Id+"\n"+row.Clip.Get("CreationDate")+"\n"+row.Clip.Get("ModificationDate"));using(SHA256 hash=SHA256.Create()){StringBuilder result=new StringBuilder();foreach(byte b in hash.ComputeHash(Encoding.UTF8.GetBytes(value)))result.Append(b.ToString("x2"));return result.ToString();}}
  public static string Cached(string key){string path=Path.Combine(CacheDirectory,key+".jpg");return File.Exists(path)?path:null;}
  static string Quote(string value){StringBuilder text=new StringBuilder("\"");int slashes=0;foreach(char c in value){if(c=='\\'){slashes++;continue;}if(c=='\"'){text.Append('\\',slashes*2+1);text.Append(c);}else{text.Append('\\',slashes);text.Append(c);}slashes=0;}text.Append('\\',slashes*2);text.Append('\"');return text.ToString();}
  public static void Extract(string decoder,string source,string target,TransferControl control){
   control.Check();if(!File.Exists(decoder))throw new FileNotFoundException("Selecione o FFmpeg portátil para gerar prévias.");
   using(Process process=new Process()){
    process.StartInfo=new ProcessStartInfo(decoder,"-nostdin -hide_banner -loglevel error -protocol_whitelist file,pipe -threads 1 -i "+Quote(source)+" -frames:v 1 -vf "+Quote("scale=320:180:force_original_aspect_ratio=decrease,pad=320:180:(ow-iw)/2:(oh-ih)/2")+" -threads 1 -c:v mjpeg -f image2 -y "+Quote(target)){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
    process.ErrorDataReceived+=delegate{};process.OutputDataReceived+=delegate{};
    try{process.Start();process.BeginErrorReadLine();process.BeginOutputReadLine();Stopwatch clock=Stopwatch.StartNew();while(!process.WaitForExit(100)){control.Check();if(clock.ElapsedMilliseconds>15000)throw new IOException("Tempo limite ao decodificar a prévia.");}control.Check();}
    finally{try{if(!process.HasExited){process.Kill();process.WaitForExit(1000);}}catch(InvalidOperationException){}}
   }
   if(!File.Exists(target)||new FileInfo(target).Length==0)throw new IOException("Este clipe não forneceu um quadro no trecho inicial. O download completo não foi iniciado.");
   using(Image image=Image.FromFile(target)){if(image.Width!=320||image.Height!=180)throw new IOException("Imagem de prévia inválida.");}
  }
  public static string Generate(Profile profile,ClipRow row,TransferControl control){
   string decoder=Decoder(profile);if(decoder==null)throw new FileNotFoundException("Selecione o FFmpeg portátil para gerar prévias.");string key=Key(profile,row),cached=Cached(key);if(cached!=null)return cached;
   while(!DecoderSlots.WaitOne(100))control.Check();string prefix=null,picture=null;
   try{
    control.Check();cached=Cached(key);if(cached!=null)return cached;Directory.CreateDirectory(CacheDirectory);string id=Guid.NewGuid().ToString("N");prefix=Path.Combine(CacheDirectory,id+".part");picture=Path.Combine(CacheDirectory,id+".jpg");
    TransferSlots.Run(control,delegate{if(!FtpDirections.Enter(profile.Host,false))throw new IOException("Upload em andamento, tente depois.");try{Profile preview=new Profile{Host=profile.Host,Port=profile.Port,User=profile.User,ProtectedPassword=profile.ProtectedPassword,Passive=profile.Passive,Timeout=Math.Min(profile.Timeout,10000)};using(Timer deadline=new Timer(delegate{control.Cancelled=true;},null,20000,Timeout.Infinite)){new FtpClient(preview).Preview(row.File.Path,prefix,MaxBytes,control);}}finally{FtpDirections.Leave(profile.Host,false);}});
    control.Check();Extract(decoder,prefix,picture,control);control.Check();string destination=Path.Combine(CacheDirectory,key+".jpg");File.Move(picture,destination);picture=null;Trim();return destination;
   }finally{if(prefix!=null)try{File.Delete(prefix);}catch(IOException){}if(picture!=null)try{File.Delete(picture);}catch(IOException){}DecoderSlots.Release();}
  }
  static void Trim(){try{FileInfo[] files=new DirectoryInfo(CacheDirectory).GetFiles("*.jpg");Array.Sort(files,delegate(FileInfo a,FileInfo b){return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);});for(int i=500;i<files.Length;i++)try{files[i].Delete();}catch(IOException){}}catch(IOException){}}
 }
}
