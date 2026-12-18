using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace AirSpeed {
 public static class MediaTools {
  internal static void CheckMemory(System.Diagnostics.Process process,TransferControl token){
   long bytes;
   try{process.Refresh();bytes=process.WorkingSet64;}
   catch(InvalidOperationException){if(process.HasExited)return;throw;}
   if(token.Memory!=null)token.Memory(bytes);
   if(bytes>512L*1024*1024)throw new IOException("Processamento interrompido para proteger a memória. O processo de mídia ultrapassou 512 MiB.");
  }
  static readonly Assembly App=typeof(MediaTools).Assembly;
  static readonly object Gate=new object();
  public static bool Included {
   get{return App.GetManifestResourceInfo("AirSpeed.ffmpeg.exe")!=null;}
  }
  static string Digest(string path){
   using(SHA256 sha=SHA256.Create())
   using(Stream stream=File.OpenRead(path))
    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
  }
  static void Install(string directory,string name,string expected){
   string file=Path.Combine(directory,name);
   if(File.Exists(file)&&Digest(file)==expected)return;
   string temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
   try{
    using(Stream source=App.GetManifestResourceStream("AirSpeed."+name))
    using(Stream output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
     source.CopyTo(output);
    if(Digest(temp)!=expected)throw new InvalidDataException("Falha na verificação de "+name);
    if(File.Exists(file))File.Replace(temp,file,null);
    else {
     try{File.Move(temp,file);}
     catch(IOException){if(!File.Exists(file)||Digest(file)!=expected)throw;}
    }
   }finally{File.Delete(temp);}
  }
  public static string CheckPair(Profile profile){
   string selected=profile.ThumbnailDecoder;
   if(!String.IsNullOrEmpty(selected)&&!HasPair(selected))
    return "Seleção incompleta. Coloque ffprobe.exe ao lado de ffmpeg.exe em Decodificador…"+
     (Included?" ou escolha Usar integrados.":"");
   string path=Resolve(profile,true);
   return HasPair(path)?"FFmpeg e ffprobe disponíveis.":"Em Decodificador…, escolha ffmpeg.exe com ffprobe.exe na mesma pasta.";
  }
  public static bool HasPair(string encoder){
   return File.Exists(encoder)&&File.Exists(Path.Combine(Path.GetDirectoryName(encoder),"ffprobe"+Path.GetExtension(encoder)));
  }
  public static string Resolve(Profile profile,bool pair){
   string selected=profile.ThumbnailDecoder;
   if(File.Exists(selected)&&(!pair||HasPair(selected)))return selected;
   if(!Included){
    foreach(string relative in new string[]{"ffmpeg.exe",Path.Combine("tools","ffmpeg.exe")}){
     string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,relative);
     if(File.Exists(path))return path;
    }
    return null;
   }
   if(!Environment.Is64BitOperatingSystem)throw new PlatformNotSupportedException("As ferramentas integradas exigem Windows de 64 bits. Escolha uma versão externa compatível.");
   lock(Gate){
    using(StreamReader reader=new StreamReader(App.GetManifestResourceStream("AirSpeed.tools.sha256"))){
     string encoder=reader.ReadLine(),probe=reader.ReadLine();
     string folder=Path.Combine(PublishFiles.DirectoryPath,"tools",encoder.Substring(0,16)+"-"+probe.Substring(0,16));
     Directory.CreateDirectory(folder);
     Install(folder,"ffmpeg.exe",encoder);
     Install(folder,"ffprobe.exe",probe);
     return Path.Combine(folder,"ffmpeg.exe");
    }
   }
  }
 }
}
