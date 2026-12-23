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
  public int Width,Height,Frames,Scale,Bitrate,Buffer,Gop,BFrames,Rate,Channels,TimeoutSeconds,RetrySeconds;
  // Conversions running at the same time. 0 = automatic from CPU cores and free RAM.
  public int Workers;
  // Material already in this exact format goes in as it is when the whole clip is used.
  public bool CopyNative=true;
  public string Container,Video,Pixel,FieldOrder,Audio,Pattern,TestPrefix;
  public void Validate(){
   if(Container!="mxf" || Video!="mpeg2video" || Pixel!="yuv422p" || FieldOrder!="tt" ||
      Audio!="pcm_s24le" || Channels!=2 || Rate!=48000 || Width!=1920 || Height!=1080 ||
      Frames!=30000 || Scale!=1001 || Bitrate!=50000000 || Buffer<=0 || Gop<1 || Gop>60 ||
      BFrames<0 || BFrames>3 || Workers<0 || Workers>8 || RetrySeconds<1 || TimeoutSeconds<RetrySeconds || TimeoutSeconds>3600 ||
      String.IsNullOrEmpty(Pattern) || !Pattern.Contains("{id}") || String.IsNullOrEmpty(TestPrefix))
     throw new InvalidDataException("Perfil inválido ou fora do padrão XDCAM HD422 1080i59.94.");
  }
  // What the AirSpeed can show as MOS: the code typed, or the file name when a prefix is used.
  public string[] Codes(string id,bool test){string stem=Path.GetFileNameWithoutExtension(FileName(id,test));return stem==id?new string[]{id}:new string[]{stem,id};}
  public string FileName(string id,bool test){
   Validate();
   string name=(test?TestPrefix:"")+Pattern.Replace("{id}",id);
   const string safe=@"\A[A-Za-z0-9_-]{1,32}\z";
   if(!Regex.IsMatch(id??"",safe)||!Regex.IsMatch(name,safe)||
      Regex.IsMatch(name,"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$",RegexOptions.IgnoreCase))
    throw new ArgumentException("MOS e nome final obrigatórios, até 32 letras ASCII, números, _ ou - . Evite nomes reservados.");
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
 // Audio kept in its own file, as Avid stores it: one MXF for the picture and one for each track.
 public class SoundFile {
  // No file: an empty stretch of this track.
  public bool Silent {get{return String.IsNullOrEmpty(Path);}}
  public string Path;
  // Seconds to add to the picture's time to find the same moment in this file.
  public double Shift;
  public List<int> Tracks=new List<int>();
  public int Channels {get{int n=0;foreach(int t in Tracks)n+=t;return n;}}
 }
 public enum Framing {Fit,Fill,Stretch,Blur}
 public class SourceMedia {
  public string Path;
  // Name shown to the user; empty means the file name.
  public string Title="";
  // Empty stretch of a sequence: there is no picture file, black goes in its place.
  public bool Black;
  // Where it came from, shown to the user, as the name of an Interplay.
  public string Origin="";
  public string Name {get{return String.IsNullOrEmpty(Title)?System.IO.Path.GetFileName(Path):Title;}}
  // Empty when the audio is inside Path.
  public List<SoundFile> Sounds=new List<SoundFile>();
  // Position of the picture in the frame. Zoom multiplies the size given by Mode; Pan goes from -1 to 1.
  public Framing Mode=Framing.Fit;
  public double Zoom=1,PanX,PanY;
  public bool Reframed {get{return Mode!=Framing.Fit||Math.Abs(Zoom-1)>0.0005||Math.Abs(PanX)>0.0005||Math.Abs(PanY)>0.0005;}}
  public double Seconds;
  public int Width,Height,Channels;
  public List<int> Tracks=new List<int>();
  // Probe details used to decide how the clip must be conformed to 1080i59.94.
  public double Rate,AverageRate,AudioDelay;
  public int Rotation;
  public bool Variable,Interlaced,TopFirst,Hdr;
  public string Codec="",Transfer="",Pixel="",CodecProfile="";public long Bitrate;
  // Timecode written by the camera, as text, and audio tracks that FFmpeg cannot decode.
  public string Timecode="";public List<int> Unreadable=new List<int>();
  // Trim chosen on the timeline, in seconds of the source.
  public double In;
  public double Out=-1;
  public double End {get{return Out<0||Out>Seconds?Seconds:Out;}}
  public double Duration {get{return Math.Max(0,End-In);}}
  public SourceMedia Copy(){SourceMedia copy=(SourceMedia)MemberwiseClone();copy.Tracks=new List<int>(Tracks);copy.Sounds=new List<SoundFile>(Sounds);return copy;}
  public bool Portrait {get{return Math.Abs(Rotation)%180==90;}}
  public string RateLabel {get{
   if(!(Rate>0))return "?";
   string value=Math.Abs(Rate-29.97)<0.02?"29,97":Math.Abs(Rate-59.94)<0.03?"59,94":Math.Abs(Rate-23.976)<0.01?"23,976":
    Rate.ToString(Math.Abs(Rate-Math.Round(Rate))<0.005?"0":"0.##",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
   return value+(Interlaced?"i":"p")+(Variable?" VFR":"");
  }}
  // True when timing differs from the 29.97 output and must be conformed.
  public bool NeedsConform {get{return Variable||Interlaced&&!TopFirst||Math.Abs(Rate-29.97)>0.02;}}
  public bool DoubleRate {get{return Interlaced||Rate>31;}}
  public List<string> Diagnosis(){
   List<string> notes=new List<string>();
   if(Black){notes.Add("Espaço vazio da sequence: imagem preta"+(Sounds.Exists(delegate(SoundFile s){return !s.Silent;})?", com o áudio das trilhas.":" e silêncio."));return notes;}
   if(Variable)notes.Add("Cadência variável (VFR, típico de celular). Convertida para 29,97 quadros/s constantes, com áudio travado ao relógio do vídeo.");
   else if(Rate>31&&!Interlaced)notes.Add(RateLabel+": movimento preservado como campos reais 1080i.");
   else if(Math.Abs(Rate-30)<0.01)notes.Add("30 quadros/s exatos (iPhone): 1 quadro a cada 33 s é descartado para 29,97, sem deslocar o áudio.");
   else if(Math.Abs(Rate-25)<0.01||Math.Abs(Rate-50)<0.01)notes.Add("Cadência PAL: há repetição de quadros e o movimento pode trepidar.");
   else if(Rate>0&&Rate<29)notes.Add(RateLabel+": quadros repetidos para chegar a 29,97.");
   if(Interlaced)notes.Add(TopFirst&&Math.Abs(Rate-29.97)<0.02?"Entrelaçado superior primeiro: compatível.":"Entrelaçado fora do padrão: desentrelaçado e recomposto.");
   if(Portrait)notes.Add("Gravado em retrato: girado e centralizado.");
   if(Hdr)notes.Add("HDR ("+(Transfer=="arib-std-b67"?"HLG":"PQ")+"): convertido para SDR Rec.709.");
   if(Math.Abs(AudioDelay)>=0.010)notes.Add("Áudio começa "+Math.Round(Math.Abs(AudioDelay)*1000)+" ms "+(AudioDelay>0?"depois":"antes")+" do vídeo: offset preservado.");
   if(Width>0&&Math.Max(Width,Height)<1920&&Math.Min(Width,Height)<1080)notes.Add("Resolução abaixo de Full HD ("+Width+" × "+Height+").");
   if(Sounds.Count>0)notes.Add("Vídeo e áudio em arquivos separados ("+(Sounds.Count+1)+" MXF), lidos direto da rede.");
   if(Channels==0)notes.Add("Sem áudio: será usado silêncio.");
   return notes;
  }
 }
 public class RenderJob {
  public OutputProfile Profile;
  public Backdrop Template;
  public string VideoId;
  public bool Test;
  public int Left,Right;
  public const int MaxInputs=240;
  public List<SourceMedia> Inputs=new List<SourceMedia>();
 }
}
