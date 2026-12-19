using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
namespace AirSpeed {
 // FFmpeg and ffprobe travel inside AirSpeedFTP.exe as gzip resources, so the app stays one file.
 // On first use they are unpacked once to the user's local data folder and reused afterwards.
 public static class Bundled {
  public const string FfmpegResource="AirSpeed.tools.ffmpeg.exe.gz",ProbeResource="AirSpeed.tools.ffprobe.exe.gz";
  static readonly object gate=new object();
  static string ready;static bool tried;static string failure;
  public static string Failure {get{return failure;}}
  public static bool Present(Assembly assembly){return assembly.GetManifestResourceInfo(FfmpegResource)!=null&&assembly.GetManifestResourceInfo(ProbeResource)!=null;}
  // Starts unpacking in the background so the first preview or render does not wait.
  public static void Warm(){
   if(!Present(Assembly.GetExecutingAssembly()))return;
   Thread t=new Thread(delegate(){try{Ffmpeg();}catch(Exception){}});t.IsBackground=true;t.Priority=ThreadPriority.BelowNormal;t.Start();
  }
  // Path to the bundled ffmpeg.exe (ffprobe.exe sits beside it), or null when this build carries none.
  public static string Ffmpeg(){
   lock(gate){
    if(tried)return ready;tried=true;
    Assembly self=Assembly.GetExecutingAssembly();
    if(!Present(self))return null;
    foreach(string root in Roots()){
     try{ready=Extract(self,root);failure=null;return ready;}
     catch(Exception e){failure=e.Message;}
    }
    return null;
   }
  }
  static string[] Roots(){
   string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   return new string[]{
    String.IsNullOrEmpty(local)?null:Path.Combine(local,Path.Combine("AirSpeedFTP","tools")),
    Path.Combine(Path.GetTempPath(),Path.Combine("AirSpeedFTP","tools"))
   };
  }
  // Unpacks both tools under root\<size of ffmpeg>. Files already there with the right size are kept.
  public static string Extract(Assembly assembly,string root){
   if(root==null)throw new ArgumentNullException("root");
   long size=Length(assembly,FfmpegResource),probeSize=Length(assembly,ProbeResource);
   string folder=Path.Combine(root,size.ToString()+"-"+probeSize.ToString());
   Directory.CreateDirectory(folder);
   string ffmpeg=Path.Combine(folder,"ffmpeg.exe"),probe=Path.Combine(folder,"ffprobe.exe");
   Unpack(assembly,FfmpegResource,ffmpeg,size);
   Unpack(assembly,ProbeResource,probe,probeSize);
   return ffmpeg;
  }
  // gzip keeps the uncompressed size (mod 2^32) in its last four bytes.
  static long Length(Assembly assembly,string name){
   using(Stream s=assembly.GetManifestResourceStream(name)){
    if(s==null||s.Length<18)throw new InvalidDataException("Recurso "+name+" ausente ou vazio.");
    s.Seek(-4,SeekOrigin.End);byte[] b=new byte[4];
    if(s.Read(b,0,4)!=4)throw new InvalidDataException("Recurso "+name+" truncado.");
    return (long)(uint)(b[0]|b[1]<<8|b[2]<<16|b[3]<<24);
   }
  }
  static void Unpack(Assembly assembly,string name,string target,long size){
   if(File.Exists(target)&&new FileInfo(target).Length==size)return;
   string temp=target+"."+Guid.NewGuid().ToString("N").Substring(0,8)+".part";
   try{
    using(Stream s=assembly.GetManifestResourceStream(name))
    using(GZipStream gz=new GZipStream(s,CompressionMode.Decompress))
    using(FileStream f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,1<<16)){
     byte[] buffer=new byte[1<<16];int n;
     while((n=gz.Read(buffer,0,buffer.Length))>0)f.Write(buffer,0,n);
    }
    if(new FileInfo(temp).Length!=size)throw new InvalidDataException("Falha ao extrair "+Path.GetFileName(target)+".");
    // Another copy of the app may have finished first; then its file is used.
    if(File.Exists(target)){if(new FileInfo(target).Length==size)return;File.Delete(target);}
    File.Move(temp,target);
   }
   finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
 }
}
