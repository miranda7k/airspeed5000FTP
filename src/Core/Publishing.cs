using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace AirSpeed {
 public interface IXdcamRenderer { string Render(RenderJob job, TransferControl control); }
 public interface IJoinPlanner { string Arguments(RenderJob job, string output); }
 public interface ITemplateCatalog { List<Backdrop> Load(); void Save(List<Backdrop> items); }
 // Reserved until the station supplies service contracts.
 public interface IProxySource {}
 public interface IHiResResolver {}
 public interface IMosIdSource {}
 public interface IPlaybackPublisher {}
 public interface IAssetCheckIn {}

 public class OutputProfile {
  public string Timecode="00:00:00;00";
  public void ValidateTimecode(){
   string tc=Timecode??"";
   if(!Regex.IsMatch(tc,@"\A(?:[01][0-9]|2[0-3]):[0-5][0-9]:[0-5][0-9][:;][0-2][0-9]\z")||
      (tc[8]==';'&&tc[4]!='0'&&tc.Substring(6,2)=="00"&&Int32.Parse(tc.Substring(9))<2))
    throw new InvalidDataException("Timecode inválido. Use HH:MM:SS;FF (DF) ou HH:MM:SS:FF (NDF).");
  }
  public int Width,Height,Frames,Scale,Bitrate,Buffer,Gop,BFrames,Rate,Channels,TimeoutSeconds,RetrySeconds;
  public string Container,Video,Pixel,FieldOrder,Audio,Pattern,TestPrefix;
  public void Validate(){
   ValidateTimecode();
   if(Container!="mxf" || Video!="mpeg2video" || Pixel!="yuv422p" || FieldOrder!="tt" ||
      Audio!="pcm_s24le" || Channels!=2 || Rate!=48000 || Width!=1920 || Height!=1080 ||
      Frames!=30000 || Scale!=1001 || Bitrate!=50000000 || Buffer<=0 || Gop<1 || Gop>60 ||
      BFrames<0 || BFrames>3 || RetrySeconds<10 || TimeoutSeconds<RetrySeconds || TimeoutSeconds>3600 ||
      String.IsNullOrEmpty(Pattern) || !Pattern.Contains("{id}") || String.IsNullOrEmpty(TestPrefix))
     throw new InvalidDataException("Perfil inválido ou fora do padrão XDCAM HD422 1080i59.94.");
  }
  public string FileName(string id,bool test){
   Validate();
   string name=(test?TestPrefix:"")+Pattern.Replace("{id}",id);
   const string safe=@"\A[A-Za-z0-9_-]{1,32}\z";
   if(!Regex.IsMatch(id??"",safe))
    throw new ArgumentException("Video ID inválido. Use de 1 a 32 letras ASCII, números, _ ou -.");
   if(name.Length>32)throw new ArgumentException("Nome final maior que 32 com o prefixo ou padrão do perfil ("+name.Length+" caracteres). Encurte o Video ID.");
   if(!Regex.IsMatch(name,safe)||
      Regex.IsMatch(name,"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$",RegexOptions.IgnoreCase))
    throw new ArgumentException("Nome final inválido ou reservado. Confira o padrão e o prefixo do perfil.");
   return name+".mxf";
  }
 }
 public class Backdrop {
  public string Name,ImagePath;
  public int X,Y,W,H;
  public override string ToString(){return Name;}
  public void Validate(OutputProfile p){
   if(String.IsNullOrWhiteSpace(Name)||W<2||H<2||X<0||Y<0||X>p.Width-W||Y>p.Height-H||
      (X|Y|W|H)%2!=0)throw new ArgumentException("Use nome e retângulo dentro da imagem com valores pares.");
   using(System.Drawing.Image image=System.Drawing.Image.FromFile(ImagePath))
    if(image.Width!=p.Width||image.Height!=p.Height)throw new ArgumentException("Imagem deve ter 1920 × 1080.");
  }
 }
 public class SourceMedia {
  public string Path;
  public double Seconds;
  public long FramesAt(OutputProfile p){
   return Math.Max(1L,(long)Math.Round(Seconds*p.Frames/p.Scale,MidpointRounding.AwayFromZero));
  }
  public int Width,Height,Channels;
  public string Codec,PixelFormat,FieldOrder;
  public List<int> Tracks=new List<int>();
 }
 public class RenderJob {
  public OutputProfile Profile;
  public Backdrop Template;
  public string VideoId,WorkPath;
  public bool Test;
  public int Left,Right;
  public List<SourceMedia> Inputs=new List<SourceMedia>();
 }
}
