using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using MmIe.Core.Ingest;
using MmIe.Core.Interplay;
using MmIe.Core.Modelo;
using MmIe.Core.Tempo;

namespace AirSpeed {
 // A video of this computer or of a verified card, and what the journalist wrote about it.
 public class CheckInClip {public string Path="",Name="",Mos="";public long Bytes;}

 // Turns any video into Avid media and registers it in the Interplay as one master clip:
 // station format, one MXF OP-Atom for each track, AAF, copy to the ISIS and CheckInAAF.
 // Everything that can fail is done on this computer before the first byte goes to the ISIS. The source is only read.
 public sealed class NativeCheckIn {
  // The station keeps eight sounds in every clip: the ones that the video does not have go as silence.
  public const int MaxSounds=16,Sounds=8;internal static int IndexerDelay=15;
  readonly FfmpegRenderer renderer;readonly OutputProfile profile;readonly TransferControl token;readonly Action<string> stage;readonly IsisTransfer transfer;
  public NativeCheckIn(FfmpegRenderer renderer,OutputProfile profile,TransferControl token,Action<string> stage){
   this.renderer=renderer;this.profile=profile;this.token=token;this.stage=stage??delegate{};transfer=new IsisTransfer(token,this.stage);renderer.Stage=this.stage;renderer.Together=true;
  }
  // Called when the clip is whole on the ISIS: what is left is short or only waiting, and another clip can start.
  public Action Copied;
  // Several clips at the same time: two copies to the ISIS, one message to the Interplay. The disk is counted for all of them.
  static readonly Semaphore Copies=new Semaphore(2,2);static readonly object Letter=new object(),Room=new object();static long promised;long held;
  void Reserve(long need){
   while(true){
    lock(Room){
     long free=Volumes.Free(Path.GetTempPath());if(free<0||free-promised>=need){promised+=need;held=need;return;}
     if(promised==0)throw new IOException("Espaço insuficiente neste computador para converter: precisa de "+Gb(need)+" livres em "+Path.GetTempPath()+" e há "+Gb(free)+".");
    }
    stage("Aguardando espaço em disco de outro clipe");token.Check();Thread.Sleep(300);
   }
  }
  void Release(){lock(Room){promised-=held;held=0;}}
  // The AAF describes this format, and no other.
  public static void Suitable(OutputProfile p){
   if(p.Width!=1920||p.Height!=1080||p.Frames!=30000||p.Scale!=1001||p.FieldOrder!="tt"||p.Video!="mpeg2video"||p.Pixel!="yuv422p"||p.Bitrate!=50000000)throw new InvalidOperationException("O check-in usa XDCAM HD422 50 Mb/s 1080i59,94. O xdcam.xml deste computador está com outro formato.");
  }
  // ---- Names and times ---------------------------------------------------------------------------
  public static string CleanName(string name){
   StringBuilder b=new StringBuilder();foreach(char c in name??"")b.Append(Char.IsControl(c)?' ':c);string s=Regex.Replace(b.ToString()," +"," ").Trim();return s.Length>120?s.Substring(0,120).Trim():s;
  }
  // Media files travel through many systems: plain letters only.
  public static string Stem(string name,string id){
   StringBuilder b=new StringBuilder();foreach(char c in (name??"").Normalize(NormalizationForm.FormD)){if(CharUnicodeInfo.GetUnicodeCategory(c)==UnicodeCategory.NonSpacingMark)continue;b.Append(c<128&&Char.IsLetterOrDigit(c)||c=='-'?c:'_');}
   string s=Regex.Replace(b.ToString(),"_+","_").Trim('_','-');if(s.Length>48)s=s.Substring(0,48).TrimEnd('_','-');return (s==""?"CLIPE":s)+"_"+id.Substring(0,12).ToUpperInvariant();
  }
  // The camera's start time in the station's rate. Rates that count to 60 are halved; others keep hour, minute and second.
  public static string Start(SourceMedia m,out long frame,out bool drop){
   frame=0;drop=false;Match t=Regex.Match(m.Timecode??"",@"\A([0-9]{2}):([0-9]{2}):([0-9]{2})([:;.,])([0-9]{2})\z");
   if(t.Success){
    int f=Int32.Parse(t.Groups[5].Value),nominal=Math.Max(1,(int)Math.Round(m.Rate));f=f*30/Math.Max(nominal,f+1);
    drop=t.Groups[4].Value!=":"&&(Math.Abs(m.Rate-29.97)<0.02||Math.Abs(m.Rate-59.94)<0.03);
    string text=(Int32.Parse(t.Groups[1].Value)%24).ToString("00")+":"+t.Groups[2].Value+":"+t.Groups[3].Value+(drop?";":":")+f.ToString("00");MmIe.Core.Tempo.Timecode at;
    if(MmIe.Core.Tempo.Timecode.TentarAnalisar(text,new TaxaDeQuadros(30000,1001,30),false,out at)){frame=at.Quadros;return text;}
   }
   drop=true;return "00:00:00;00";
  }
  // Panasonic P2 keeps each sound of a clip in its own file, in the folder beside the picture.
  public static List<string> P2Sounds(string path){
   List<string> list=new List<string>();string folder=Path.GetDirectoryName(Path.GetFullPath(path)),name=Path.GetFileNameWithoutExtension(path);
   if(!String.Equals(Path.GetFileName(folder),"VIDEO",StringComparison.OrdinalIgnoreCase)||!String.Equals(Path.GetFileName(Path.GetDirectoryName(folder)??""),"CONTENTS",StringComparison.OrdinalIgnoreCase))return list;
   string audio=Path.Combine(Path.GetDirectoryName(folder),"AUDIO");if(!Directory.Exists(audio))return list;
   foreach(string f in Directory.GetFiles(audio)){string n=Path.GetFileName(f);if(Regex.IsMatch(n,"\\A"+Regex.Escape(name)+"[0-9]{2}\\.mxf\\z",RegexOptions.IgnoreCase))list.Add(f);}
   list.Sort(StringComparer.OrdinalIgnoreCase);return list;
  }
  [DllImport("mpr.dll",CharSet=CharSet.Unicode)]static extern int WNetGetConnection(string local,StringBuilder remote,ref int length);
  // A drive letter only means something on this computer: the AAF carries the network path.
  public static string Network(string path){
   if(path.Length>2&&path[1]==':')try{StringBuilder b=new StringBuilder(1024);int n=b.Capacity;if(WNetGetConnection(path.Substring(0,2),b,ref n)==0&&b.Length>0)return b.ToString().TrimEnd('\\')+path.Substring(2);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   return path;
  }
  public static string Locator(string path){return new Uri(Network(path)).AbsoluteUri;}

  // ---- Before anything is made -------------------------------------------------------------------
  public static IsisRecord Record(CheckInClip clip,string target,string server,string bin){
   string name=CleanName(clip.Name);if(name=="")throw new ArgumentException("Dê um nome ao clipe "+Path.GetFileName(clip.Path)+".");
   return new IsisRecord{Name=name,Mos=CleanName(clip.Mos),SourceUri=clip.Path,Target=target,TargetServer=server,Bin=bin,Mob=Guid.NewGuid().ToString("N")};
  }
  // The Interplay folder is asked for again, so a folder that was removed or a lost permission shows before the conversion.
  public void Preflight(IsisRecord r,InterplayClient client){
   Suitable(profile);if(!File.Exists(r.SourceUri))throw new FileNotFoundException("O vídeo não está mais em "+r.SourceUri+".");
   stage("Conferindo a pasta do Interplay");client.CriarCheckIn().ValidarDestino(r.Bin);client.ListarPasta(r.Bin);token.Check();
  }
  // ---- Conversion --------------------------------------------------------------------------------
  SourceMedia Read(string path){
   SourceMedia m=renderer.Source(path,token);List<SoundFile> sounds=new List<SoundFile>();
   if(m.Channels==0)foreach(string f in P2Sounds(path))sounds.Add(new SoundFile{Path=f,Tracks=renderer.SoundTracks(f,token)});
   InterplayMedia.Attach(m,sounds);return m;
  }
  static List<int> Readable(SourceMedia m){
   List<int> list=new List<int>();int channel=1;for(int t=0;t<m.Tracks.Count;t++)for(int c=0;c<m.Tracks[t];c++,channel++)if(!m.Unreadable.Contains(t)&&list.Count<MaxSounds)list.Add(channel);
   if(list.Count==0&&m.Channels>0)throw new InvalidDataException("O áudio de "+m.Name+" está em um formato que o FFmpeg não lê.");return list;
  }
  void Range(int from,int to,Action work){
   Action<long,long> all=token.Progress;token.Progress=delegate(long d,long t){if(all!=null&&t>0)all(from*1000L+Math.Min(t,Math.Max(0,d))*(to-from)*1000L/t,100000);};
   try{work();}finally{token.Progress=all;}
  }
  static void Silence(string path,long samples){using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] zero=new byte[1<<16];for(long left=samples*3;left>0;left-=zero.Length)f.Write(zero,0,(int)Math.Min(left,zero.Length));}}
  // Leaves in `folder` one MXF for each track, fills the record and writes the AAF beside the transfer records.
  public void Prepare(IsisRecord r,string folder){
   stage("Lendo "+Path.GetFileName(r.SourceUri));SourceMedia m=Read(r.SourceUri);List<int> channels=Readable(m);int total=Math.Max(Sounds,channels.Count);
   long frames=JoinPlanner.FramesOf(m.Duration),samples=JoinPlanner.SamplesAt(frames);if(frames<1)throw new InvalidDataException("O vídeo não tem imagem.");double seconds=JoinPlanner.SecondsAt(frames);
   long need=(long)(seconds*(profile.Bitrate/8*2.2+total*300000))+(1L<<29);Reserve(need);
   long first;bool drop;Start(m,out first,out drop);string stem=Stem(r.Name,r.Id),picture=Path.Combine(folder,"v.m2v"),made=null;
   List<string> plain=new List<string>();for(int i=1;i<=channels.Count;i++)plain.Add(Path.Combine(folder,"a"+i+".pcm"));
   try{
    Range(0,70,delegate{made=renderer.Render(new RenderJob{Profile=profile,VideoId="CHECKIN",Left=channels.Count==0?1:channels[0],Right=channels.Count==0?1:channels[Math.Min(1,channels.Count-1)],Inputs=new List<SourceMedia>{m}},token);});
    stage("Separando o vídeo");Range(70,74,delegate{renderer.Convert(JoinPlanner.Plain(made,picture),seconds,token,delegate(long t){token.Progress(t,(long)(seconds*1000000));});});
   }finally{if(made!=null)try{Directory.Delete(Path.GetDirectoryName(made),true);}catch(IOException){}catch(UnauthorizedAccessException){}}
   if(plain.Count>0){stage("Separando "+(plain.Count==1?"1 áudio":plain.Count+" áudios"));Range(74,78,delegate{renderer.Convert(JoinPlanner.Mono(m,channels,samples,plain),seconds,token,delegate(long t){token.Progress(t,(long)(seconds*1000000));});});}
   for(int i=channels.Count+1;i<=total;i++){token.Check();string quiet=Path.Combine(folder,"a"+i+".pcm");Silence(quiet,samples);plain.Add(quiet);}
   // The identifiers are chosen here: the media and the AAF say the same master clip, files and tape.
   plain.Insert(0,picture);r.Files.Clear();AafClip clip=new AafClip{Name=r.Name,Mob=new Guid(r.Mob),Start=first,Drop=drop};
   for(int i=0;i<plain.Count;i++){
    string name=stem+(i==0?"_V01.mxf":"_A"+i.ToString("00")+".mxf");r.Files.Add(new IsisFile{Track=i==0?"V1":"A"+i,Source=Path.Combine(folder,name),Name=name});
    clip.Tracks.Add(new AafTrack{Video=i==0,Umid=AafWriter.MobId(Guid.NewGuid()),Length=i==0?frames:samples,Locator=Locator(Path.Combine(r.Target,name))});
   }
   stage("Gravando a mídia Avid");
   for(int i=0;i<plain.Count;i++){
    int from=i==0?78:81+4*(i-1)/plain.Count,to=i==0?81:81+4*i/plain.Count;Range(from,to,delegate{AvidMxf.Write(clip,i,plain[i],r.Files[i].Source,token);});
    // The plain copy is not needed any more: a long clip would fill the disk with it.
    File.Delete(plain[i]);r.Files[i].Bytes=new FileInfo(r.Files[i].Source).Length;Verify(r.Files[i].Source,i==0,clip.Tracks[i].Umid,frames,samples);
   }
   // Only a picture for the lists: without it the check-in goes on.
   string still=Path.Combine(IsisTransfer.DirectoryPath,r.Id+".jpg");Directory.CreateDirectory(IsisTransfer.DirectoryPath);
   try{Action<long,long> bar=token.Progress;token.Progress=null;try{renderer.Convert(JoinPlanner.Headframe(r.Files[0].Source,Math.Min(1,seconds/2),still),1,token,delegate{});}finally{token.Progress=bar;}}
   catch(OperationCanceledException){throw;}catch(Exception e){r.Headframe="sem headframe: "+e.Message;}
   stage("Montando o AAF");token.Check();Directory.CreateDirectory(IsisTransfer.DirectoryPath);string path=Path.Combine(IsisTransfer.DirectoryPath,r.Id+".aaf");
   AafWriter.Save(clip,path);r.Aaf=path;r.AafHash=CheckInAaf.Preparar(path);r.Form=AafWriter.Form;
   r.Sound=channels.Count==0?"sem áudio: "+total+" trilhas em silêncio":(m.Unreadable.Count>0?"uma trilha de áudio do original não é legível e ficou de fora":"")+(total==channels.Count?"":(m.Unreadable.Count>0?" • ":"")+(total-channels.Count==1?"A"+total:"A"+(channels.Count+1)+" a A"+total)+" em silêncio");IsisTransfer.Save(r);
  }
  static string Gb(long bytes){return (bytes/1073741824.0).ToString("0.#")+" GB";}
  // Read back by ffprobe, which shows the other tracks of the clip as data: format, length and identifier must be what the AAF says.
  void Verify(string path,bool video,byte[] id,long frames,long samples){
   XmlDocument d=renderer.Inspect(path,token);XmlNodeList streams=d.SelectNodes("//stream[@codec_type='video' or @codec_type='audio']");XmlElement s=streams.Count==1?(XmlElement)streams[0]:null;string name=Path.GetFileName(path);
   if(s==null||s.GetAttribute("codec_name")!=(video?"mpeg2video":"pcm_s24le"))throw new InvalidDataException(name+": formato inesperado depois da conversão.");
   XmlElement tag=(XmlElement)s.SelectSingleNode(".//tag[@key='file_package_umid']");
   if(tag==null||!String.Equals(tag.GetAttribute("value"),"0x"+BitConverter.ToString(id).Replace("-",""),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(name+": identificador diferente do gravado.");
   double seconds;if(!Double.TryParse(s.GetAttribute("duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out seconds))throw new InvalidDataException(name+": sem duração.");
   long length=video?JoinPlanner.FramesOf(seconds):(long)Math.Round(seconds*48000);
   if(video){if(length!=frames||s.GetAttribute("width")!="1920"||s.GetAttribute("height")!="1080"||s.GetAttribute("field_order")!="tt"||s.GetAttribute("pix_fmt")!="yuv422p"||s.GetAttribute("bit_rate")!="50000000")throw new InvalidDataException(name+": vídeo fora do esperado ("+length+" de "+frames+" quadros).");}
   else if(Math.Abs(length-samples)>1||s.GetAttribute("sample_rate")!="48000"||s.GetAttribute("channels")!="1")throw new InvalidDataException(name+": áudio fora do esperado ("+length+" de "+samples+" amostras).");
  }
  // ---- The whole way -----------------------------------------------------------------------------
  public void Run(IsisRecord r,InterplayClient client,int seconds){
   Preflight(r,client);string folder=Path.Combine(Path.GetTempPath(),"airspeed-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
   try{Prepare(r,folder);token.Check();while(!Copies.WaitOne(200)){stage("Aguardando a cópia de outro clipe");token.Check();}try{Range(86,98,delegate{transfer.Copy(r);});}finally{Copies.Release();}}
   finally{try{Directory.Delete(folder,true);}catch(IOException){}catch(UnauthorizedAccessException){}Release();}
   if(Copied!=null)Copied();
   // The media is on the ISIS: from here on cancelling would only leave it without an owner.
   // Avid considers normal a delay of ten seconds until the indexer is told about a new file. The clip comes after the media.
   stage("Dando tempo ao Media Indexer");Thread.Sleep(IndexerDelay*1000);
   Register(r,client,seconds);
  }
  // Media of an older form would be registered and stay offline: that video needs a new check-in.
  public static bool Old(IsisRecord r){return r.Native&&r.AafHash!=""&&r.Form<AafWriter.Form;}
  public static bool CanRepeat(IsisRecord r){return r.Native&&r.AafHash!=""&&!Old(r)&&(r.Stage==IsisTransfer.Refused||r.Stage==IsisTransfer.NotSent||r.Stage=="Mídia no destino")&&File.Exists(r.Aaf);}
  public static bool CanVerify(IsisRecord r){return r.Native&&(r.RemoteUri!=""||r.Stage==IsisTransfer.Uncertain||r.Stage=="Enviando check-in");}
  public void Register(IsisRecord r,InterplayClient client,int seconds){
   foreach(IsisFile f in r.Files){FileInfo i=new FileInfo(Path.Combine(r.Target,f.Name));if(!i.Exists||i.Length!=f.Bytes)throw new IOException("A mídia não está mais completa em "+r.Target+" ("+f.Name+").");}
   // The refusal is certain, and it says that the server could not read the AAF: the next attempt goes the other way.
   bool unread=r.Stage==IsisTransfer.Refused&&r.Detail.Contains(IsisRecord.Unread);if(unread)r.Inline=!r.Inline;
   r.Detail="";stage("Aguardando a vez de falar com o Interplay");lock(Letter){transfer.Send(r,client.CriarCheckIn(),r.AafHash,r.Mos);Picture(r,client);}
   try{transfer.Online(r,client,seconds);}catch(OperationCanceledException){r.Stage="Check-in feito, mídia ainda não confirmada";}
   IsisTransfer.Save(r);
  }
  // After the check-in, and only when it was confirmed. The clip is already there, so a refusal here changes nothing else.
  void Picture(IsisRecord r,InterplayClient client){
   string still=Path.Combine(IsisTransfer.DirectoryPath,r.Id+".jpg");if(!File.Exists(still))return;stage("Enviando o headframe");
   try{client.DefinirHeadframe(r.RemoteUri,File.ReadAllBytes(still));r.Headframe="";}
   catch(InterplayException e){r.Headframe="sem headframe: "+e.Message;}catch(ConexaoException e){r.Headframe="sem headframe: "+e.Message;}catch(IOException e){r.Headframe="sem headframe: "+e.Message;}
   IsisTransfer.Save(r);
  }
  // Read-only. When the answer was lost, looks for the clip in the folder instead of sending it again.
  public bool Check(IsisRecord r,InterplayClient client,int seconds){
   if(r.RemoteUri==""){
    stage("Procurando o clipe na pasta do Interplay");Asset same=null;
    foreach(Asset a in client.ListarPasta(r.Bin)){if(a.Tipo==TipoAsset.Pasta||String.IsNullOrEmpty(a.Uri))continue;if(SameMob(a.MobId,r.Mob)||SameMob(a.Uri,r.Mob)){r.RemoteUri=a.Uri;break;}if(a.Nome==r.Name)same=a;}
    if(r.RemoteUri==""){r.Detail=same!=null?"Há um clipe com este nome na pasta, mas não deu para confirmar que é o mesmo. Confira no Interplay.":"O clipe ainda não aparece na pasta "+r.Bin+".";IsisTransfer.Save(r);return false;}
   }
   return transfer.Online(r,client,seconds);
  }
  // Avid shows the last sixteen bytes of the identifier with the halves exchanged; other tools do not.
  public static bool SameMob(string text,string guid){
   string hex=Regex.Replace(text??"","[^0-9a-fA-F]","").ToLowerInvariant();if(hex.Length<32||String.IsNullOrEmpty(guid))return false;
   byte[] g=new Guid(guid).ToByteArray();Func<int,int,string> part=delegate(int at,int n){return BitConverter.ToString(g,at,n).Replace("-","").ToLowerInvariant();};
   string head=guid.Substring(0,16).ToLowerInvariant(),tail=part(8,8),raw=part(0,8);return hex.EndsWith(head+tail)||hex.EndsWith(tail+head)||hex.EndsWith(raw+tail)||hex.EndsWith(tail+raw);
  }
 }
}
