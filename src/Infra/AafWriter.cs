using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace AirSpeed {
 // One file of the clip: Umid is the file package identifier read from the MXF, in the order of the bytes in the file.
 // Index is where the index of the picture starts, counted from its first byte; it is known only after the media is written.
 public class AafTrack {public bool Video;public byte[] Umid;public long Length,Index;public string Locator;}
 public class AafClip {
  // Tape identifies, inside the AAF, the source that holds the timecode.
  public string Name="";public Guid Mob=Guid.NewGuid(),Tape=Guid.NewGuid();public long Start;public bool Drop;public DateTime When=DateTime.UtcNow;
  public List<AafTrack> Tracks=new List<AafTrack>();
 }
 // Writes the AAF that describes one master clip in the station's format: XDCAM HD422 50 Mb/s 1080i59.94 and mono 24-bit sounds.
 // Container and structure are those of the files that a commercial ingest system checks into the same Interplay: the AAF
 // is not a compound file, it is written in KLV, like the header of an MXF, and the chain is master clip, one file for
 // each track and a tape, which holds the timecode.
 // The definitions that every AAF carries come ready in assets/aaf-base.gz; only the clip is built here.
 public static class AafWriter {
  public const string Base="AirSpeed.aaf-base.gz";
  // Changes with the content of the AAF, so a clip refused with an older one gets a new AAF before it is sent again.
  // The media changed with form 5, made after files that a real Media Indexer brought online: files made before stay offline.
  public const int Form=6;
  internal const int Rate=30000,Scale=1001,PictureTrack=0x15010601,SoundTrack=0x16010201;
  // The tape is longer than any clip: 120 hours.
  const long Reel=12960000;
  // ---- Values: everything is big-endian ----------------------------------------------------------
  internal static byte[] Join(params byte[][] parts){MemoryStream m=new MemoryStream();foreach(byte[] p in parts)m.Write(p,0,p.Length);return m.ToArray();}
  public static byte[] Hex(string s){byte[] b=new byte[s.Length/2];for(int i=0;i<b.Length;i++)b[i]=Convert.ToByte(s.Substring(i*2,2),16);return b;}
  internal static byte[] Big(long v,int size){byte[] b=new byte[size];for(int i=size-1;i>=0;i--,v>>=8)b[i]=(byte)v;return b;}
  static long Number(byte[] b,int at,int size){long v=0;for(int i=0;i<size;i++)v=v<<8|b[at+i];return v;}
  internal static byte[] Wide(string s){return Encoding.BigEndianUnicode.GetBytes(s+"\0");}
  internal static byte[] Stamp(DateTime t){return Join(Big(t.Year,2),new byte[]{(byte)t.Month,(byte)t.Day,(byte)t.Hour,(byte)t.Minute,(byte)t.Second,(byte)(t.Millisecond/4)});}
  internal static byte[] MobId(Guid g){return Join(Hex("060a2b340101010101010f0013000000"),Hex(g.ToString("N")));}
  // ---- Objects -----------------------------------------------------------------------------------
  // An object is a list of properties: number, size and value. Another object is pointed to by its identifier.
  internal sealed class Item {
   public readonly byte[] Id=Hex(Guid.NewGuid().ToString("N")),Key;readonly MemoryStream body=new MemoryStream();public readonly List<Item> Children=new List<Item>();
   public Item(int kind):this("01"+"01"+kind.ToString("x2")+"00"){}
   public Item(string kind){Key=Hex("060e2b34025301010d010101"+kind);Raw(0x3c0a,Id);}
   public Item Raw(int id,byte[] v){
    if(v.Length>65535)throw new InvalidDataException("Valor grande demais no AAF.");byte[] head=Join(Big(id,2),Big(v.Length,2));body.Write(head,0,4);body.Write(v,0,v.Length);return this;
   }
   public Item Raw(int id,string hex){return Raw(id,Hex(hex));}
   public Item Byte(int id,int v){return Raw(id,Big(v,1));}
   public Item Short(int id,int v){return Raw(id,Big(v,2));}
   public Item Int(int id,params int[] v){return Raw(id,Join(Array.ConvertAll<int,byte[]>(v,delegate(int x){return Big(x,4);})));}
   public Item Long(int id,long v){return Raw(id,Big(v,8));}
   public Item Text(int id,string v){return Raw(id,Wide(v));}
   public Item Object(int id,Item one){Children.Add(one);return Raw(id,one.Id);}
   public Item Vector(int id,params Item[] all){
    MemoryStream m=new MemoryStream();m.Write(Big(all.Length,4),0,4);m.Write(Big(16,4),0,4);foreach(Item x in all){m.Write(x.Id,0,16);Children.Add(x);}return Raw(id,m.ToArray());
   }
   public byte[] Body {get{return body.ToArray();}}
  }
  internal static byte[] Packet(byte[] key,byte[] value){return Join(key,new byte[]{0x88},Big(value.Length,8),value);}
  // ---- The clip ----------------------------------------------------------------------------------
  const string Picture="807d006008143e6f6f3c8ce16cef11d2",Sound="807d006008143e6f78e1ebe16cef11d2",Clock="060e2b34040101010103020101000000";
  internal static Item Source(bool video,long length,byte[] mob,int slot){
   string kind=video?Picture:Sound;
   return new Item(0x0f).Vector(0x1001,new Item(0x11).Long(0x1201,0).Int(0x1102,slot).Raw(0x1101,mob??new byte[32]).Long(0x0202,length).Raw(0x0201,kind)).Long(0x0202,length).Raw(0x0201,kind);
  }
  // Track -1: the master clip does not number its tracks; the order counts.
  internal static Item Slot(int id,int track,Item segment){return Slot(id,track,segment,Rate,Scale);}
  internal static Item Slot(int id,int track,Item segment,int rate,int scale){
   Item e=new Item(0x3b).Long(0x4b02,0).Int(0x4b01,rate,scale).Object(0x4803,segment);if(track>=0)e.Int(0x4804,track);return e.Int(0x4801,id).Text(0x4802,"");
  }
  internal static Item Dates(Item mob,byte[] stamp){return mob.Raw(0x4404,stamp).Raw(0x4405,stamp);}
  // Slot 1 is the timecode; the tracks come after it. The source is an import (0x4a), as Avid recommends for files: media said to come from
  // a tape (0x2e) shows as offline when its timecode starts after 26 seconds (Telestream, Avid Integration Guide 2025.1, page 73).
  internal static Item Tape(AafClip c,byte[] id,byte[] stamp){
   List<Item> slots=new List<Item>();int sounds=0;
   for(int i=0;i<c.Tracks.Count;i++){bool v=c.Tracks[i].Video;slots.Add(Slot(i+2,v?1:++sounds,Source(v,Reel,null,0)));}
   Item clock=new Item(0x14).Byte(0x1503,c.Drop?1:0).Short(0x1502,30).Long(0x1501,c.Start).Long(0x0202,Reel).Raw(0x0201,Clock);
   slots.Add(Slot(1,1,clock));
   return Dates(new Item(0x37).Object(0x4701,new Item(0x4a)).Vector(0x4403,slots.ToArray()),stamp).Text(0x4402,c.Name).Raw(0x4401,id);
  }
  // The picture and the sound, as said in the AAF and inside the MXF. ResolutionID 4073 is XDCAM HD422 50 Mb/s 1080i59.94 in the Avid systems.
  // Two labels are written with the halves exchanged in the AAF, and in the usual order inside the media.
  static string Label(string v,bool media){return media?v:v.Substring(16)+v.Substring(0,16);}
  static Item Descriptor(AafTrack t,bool media){
   Item d=new Item(t.Video?0x28:0x48);
   if(t.Video)d.Int(0xffde,0).Int(0xffdf,50000000).Byte(0xffda,1).Int(0xffd7,unchecked((int)t.Index)).Byte(0xffd9,0).Int(0xffe1,2).Int(0xffdd,1).Long(0xffd6,t.Index).Byte(0xffd8,0).Short(0xffe0,0x82).Int(0xffdb,0)
    .Int(0xfff1,AvidMxf.Start).Int(0xfff6,4073).Int(0xffee,-800,1,-1370,3,1600,1,2720,3).Int(0xfff0,-800,1,-450,1,1600,1,900,1).Int(0xffef,-800,1,-450,1,1600,1,900,1)
    .Int(0x3306,225).Int(0x3305,235).Int(0x3304,16).Byte(0x3303,0).Int(0x3308,1).Int(0x3302,2).Int(0x3301,8)
    // Colours of ITU-R BT.709.
    .Raw(0x321a,Label("060e2b34040101010401010102020000",media)).Raw(0x3219,Label("060e2b34040101060401010103030000",media)).Raw(0x3210,"060e2b34040101010401010101020000")
    .Int(0x320e,16,9).Int(0x320d,2,4,21,584).Byte(0x320c,1).Int(0x320b,0).Int(0x320a,0).Int(0x3209,1920).Int(0x3208,540).Int(0x3207,0).Int(0x3206,0).Int(0x3205,1920).Int(0x3204,540).Int(0x3203,1920).Int(0x3202,544).Raw(0x3201,"060e2b34040101030401020201040300")
    .Raw(0x3004,"060e2b34010101ff4b464141000d4d4f").Raw(0x3005,"b3b70006294303faad7212bb21f411d5").Long(0x3002,t.Length).Int(0x3001,Rate,Scale);
   else d.Int(0xffec,AvidMxf.Start).Int(0x3d09,144000).Short(0x3d0a,3).Int(0x3d01,24).Int(0x3d03,48000,1).Int(0x3d07,1).Raw(0x3004,"060e2b34040101010d01030102060200").Raw(0x3005,"9e9ea6dd1c70c89290ac17c8e3e24596").Long(0x3002,t.Length).Int(0x3001,48000,1);
   return d.Vector(0x2f01,new Item(0x32).Text(0x4001,t.Locator));
  }
  // The track of the file has the number that it has in the clip, and its source is the next one of the tape: the first is the timecode.
  // The AAF counts in frames; the media, in samples.
  internal static Item FileMob(AafTrack t,byte[] tape,int slot,long length,byte[] stamp,bool media){
   bool samples=media&&!t.Video;
   return Dates(new Item(0x37).Object(0x4701,Descriptor(t,media)).Vector(0x4403,Slot(slot,t.Video?PictureTrack:SoundTrack,Source(t.Video,length,tape,slot+1),samples?48000:Rate,samples?1:Scale)),stamp).Raw(0x4401,t.Umid);
  }
  // ---- Attributes of the master clip -------------------------------------------------------------
  // The value of an attribute says its own type and is the only thing written in the order of the PC.
  static readonly byte[] TextType=Hex("4c0002100100000000060e2b3401040101"),NumberType=Hex("4c0007010100000000060e2b3401040101");
  static Item Tag(string name,string value,params Item[] inside){
   Item e=new Item(0x3f);if(inside.Length>0)e.Vector(0xfff8,inside);return e.Raw(0x5003,Join(TextType,Encoding.Unicode.GetBytes(value+"\0"))).Text(0x5001,name);
  }
  static Item Tag(string name,int value){return new Item(0x3f).Raw(0x5003,Join(NumberType,BitConverter.GetBytes(value))).Text(0x5001,name);}
  internal static Item[] Attributes(AafClip c,long frames,bool media){
   const string list="__AttributeList";DateTime t=c.When;string mark=c.Drop?";":":";
   string[] p=MmIe.Core.Tempo.Timecode.DeQuadros(frames,new MmIe.Core.Tempo.TaxaDeQuadros(Rate,Scale,30),c.Drop).ToString().Split(':',';');string length=Int32.Parse(p[0])+mark+p[1]+mark+p[2]+mark+p[3];
   List<Item> all=new List<Item>();if(!media)all.Add(Tag("_EXPORT",list,Tag("Duration",length)));
   all.Add(Tag("_OMM_BUNDLE",list,Tag("_AUXILIARY_FILE_MOB_IDS","")));all.Add(Tag("_AAF_CREATE_DATE",list,Tag("_DATE_DAY",t.Day),Tag("_DATE_MONTH",t.Month),Tag("_DATE_YEAR",t.Year),Tag("_TIME_FRACTION",0),Tag("_TIME_HOUR",t.Hour),Tag("_TIME_MINUTE",t.Minute),Tag("_TIME_SECOND",t.Second)));return all.ToArray();
  }
  internal static void Check(AafClip c){
   if(String.IsNullOrEmpty(c.Name)||c.Name.IndexOf('\0')>=0)throw new ArgumentException("O clipe precisa de um nome.");
   if(c.Tracks.Count<1||c.Tracks.Count>17||!c.Tracks[0].Video||c.Tracks.FindAll(delegate(AafTrack t){return t.Video;}).Count!=1)throw new ArgumentException("O clipe precisa de um vídeo e de até 16 áudios.");
   Dictionary<string,bool> seen=new Dictionary<string,bool>();double seconds=c.Tracks[0].Length*(double)Scale/Rate;
   foreach(AafTrack t in c.Tracks){
    if(t.Umid==null||t.Umid.Length!=32||seen.ContainsKey(Convert.ToBase64String(t.Umid)))throw new ArgumentException("Identificador de mídia ausente ou repetido.");seen[Convert.ToBase64String(t.Umid)]=true;
    if(t.Length<1||Math.Abs((t.Video?t.Length*(double)Scale/Rate:t.Length/48000.0)-seconds)>1.5/48000)throw new ArgumentException("As trilhas têm durações diferentes.");
    // A text property holds at most 64 KB.
    if(String.IsNullOrEmpty(t.Locator)||t.Locator.Length>4000)throw new ArgumentException("Localização de mídia inválida.");
   }
  }
  // ---- The file ----------------------------------------------------------------------------------
  static byte[] Partition(bool footer,long at,long end,long header){
   return Packet(Hex(footer?"060e2b34020501010d01020101040400":"060e2b34020501010d01020101020400"),
    Join(Hex("0001000200000100"),Big(at,8),Big(0,8),Big(end,8),Big(header,8),new byte[24],Hex("060e2b34040101030e040201100000000000000000000010")));
  }
  // Position of each object, for the directory at the end.
  internal sealed class Output {
   public readonly MemoryStream File=new MemoryStream();public readonly List<byte[]> Ids=new List<byte[]>();public readonly List<long> At=new List<long>();
   public void Write(byte[] b){File.Write(b,0,b.Length);}
   public void Add(byte[] id,byte[] packet){Ids.Add(id);At.Add(File.Length);Write(packet);}
   public void Add(Item e){Add(e.Id,Packet(e.Key,e.Body));foreach(Item c in e.Children)Add(c);}
  }
  // A property that the ready definitions do not have, and the class that it belongs to.
  internal sealed class Extra {
   public readonly int Kind,Tag;public readonly byte[] Id;public readonly Item Definition;
   public Extra(int kind,int tag,string name,string id,string type){Kind=kind;Tag=tag;Id=Hex(id);Definition=new Item("02020000").Short(0x000d,tag).Byte(0x000c,1).Raw(0x000b,type).Raw(0x0005,id).Text(0x0006,name);}
  }
  internal static Item Maker(byte[] stamp){
   // Version in four numbers, then "released".
   Version v=new Version(Release.Version);byte[] version=Join(Big(v.Major,2),Big(v.Minor,2),Big(v.Build,2),Big(0,2),Big(1,1));
   return new Item(0x30).Raw(0x3c09,Hex(Guid.NewGuid().ToString("N"))).Text(0x3c08,"Windows").Raw(0x3c07,version).Raw(0x3c06,stamp)
    .Raw(0x3c05,"9a556d1c64f0c2a7b1f3b9d851f04b0e").Text(0x3c04,Release.Version).Raw(0x3c03,version).Text(0x3c02,"MM Central").Text(0x3c01,"MM Central");
  }
  static byte[] ready;
  static byte[] Definitions(){
   if(ready==null)using(Stream s=Resource())using(GZipStream z=new GZipStream(s,CompressionMode.Decompress)){MemoryStream m=new MemoryStream();z.CopyTo(m);ready=m.ToArray();}return ready;
  }
  // The class lists the new properties, and each one is declared after it.
  static byte[] Declare(byte[] packet,List<Extra> mine){
   MemoryStream m=new MemoryStream();
   for(int q=25;q<packet.Length;){
    int tag=(int)Number(packet,q,2),size=(int)Number(packet,q+2,2);byte[] v=new byte[size];Buffer.BlockCopy(packet,q+4,v,0,size);q+=4+size;
    if(tag==0x0009){Buffer.BlockCopy(Big(Number(v,0,4)+mine.Count,4),0,v,0,4);foreach(Extra e in mine)v=Join(v,e.Definition.Id);}
    byte[] item=Join(Big(tag,2),Big(v.Length,2),v);m.Write(item,0,item.Length);
   }
   byte[] key=new byte[16];Buffer.BlockCopy(packet,0,key,0,16);return Packet(key,m.ToArray());
  }
  // Definitions of the format, root, header, dictionaries, content and directory, from the byte 256 of the file on.
  // Inside the media the root is an ordinary object and there is no directory.
  internal static void Compose(Output o,Item content,Item maker,byte[] stamp,string pattern,Extra[] extra,Action<Item> more,bool media){
   byte[] all=Definitions();byte[] header=null;long root=-1;bool written=false;
   for(int at=0;at<all.Length;){
    int size=25+(int)Number(all,at+17,8);byte[] packet=new byte[size];Buffer.BlockCopy(all,at,packet,0,size);at+=size;
    if(packet[5]==0x05){
     // The primer: number and identifier of every property. What fills the space up to the next multiple of 256 comes after it.
     if(extra.Length>0){Buffer.BlockCopy(Big(size-25+18*extra.Length,8),0,packet,17,8);Buffer.BlockCopy(Big(Number(packet,25,4)+extra.Length,4),0,packet,25,4);foreach(Extra e in extra)packet=Join(packet,Big(e.Tag,2),e.Id);}
     o.Write(packet);long gap=(256-o.File.Length%256)%256;if(gap>0&&gap<25)gap+=256;if(gap>0)o.Write(Packet(Hex("060e2b34010101010301021001000000"),new byte[gap-25]));continue;
    }
    if(packet[0]==0x80){
     // The root points to the directory, to the definitions and to the header.
     root=o.File.Length;header=new byte[16];Buffer.BlockCopy(packet,size-16,header,0,16);
     if(media){byte[] terms=new byte[16];Buffer.BlockCopy(packet,size-36,terms,0,16);o.Add(new Item("03000000").Int(0x0022,8).Raw(0x0001,terms).Raw(0x0002,header));continue;}
    }else if(packet[5]!=0x53)continue;
    byte[] id=new byte[16];Buffer.BlockCopy(packet,29,id,0,16);
    if(packet[0]!=0x80&&packet[13]==1&&packet[14]==0x22){
     Item h=new Item(0x2f);if(more!=null)more(h);h.Raw(0x3b09,pattern).Int(0x3b07,1).Raw(0x3b05,"0101").Raw(0x3b04,id).Raw(0x3b03,content.Id).Vector(0x3b06,maker).Raw(0x3b02,stamp).Raw(0x3b01,"4949");
     // The identifier of the header is the one the root already points to.
     byte[] body=h.Body;Buffer.BlockCopy(header,0,body,4,16);o.Add(header,Packet(h.Key,body));written=true;
    }
    if(packet[0]!=0x80&&packet[12]==2&&packet[13]==1){
     List<Extra> mine=new List<Extra>(Array.FindAll(extra,delegate(Extra e){return Contains(packet,Hex("00050010060e2b34025301010d0101010101"+e.Kind.ToString("x2")+"00"));}));
     if(mine.Count>0){o.Add(id,Declare(packet,mine));foreach(Extra e in mine)o.Add(e.Definition);continue;}
    }
    o.Add(id,packet);
   }
   if(root<0||!written)throw new InvalidDataException("Base do AAF incompleta.");
   o.Add(content);o.Add(maker);if(media)return;
   long directory=o.File.Length;MemoryStream d=new MemoryStream();d.Write(Big(o.Ids.Count,8),0,8);d.WriteByte(25);
   for(int i=0;i<o.Ids.Count;i++){d.Write(o.Ids[i],0,16);d.Write(Big(o.At[i],8),0,8);d.WriteByte(0);}
   o.Write(Packet(Hex("9613b38a87348746f10296f056e04d2a"),d.ToArray()));
   o.File.Position=root+65;o.File.Write(Big(directory,8),0,8);o.File.Position=o.File.Length;
  }
  static bool Contains(byte[] all,byte[] what){for(int i=25;i+what.Length<=all.Length;i++){int k=0;while(k<what.Length&&all[i+k]==what[k])k++;if(k==what.Length)return true;}return false;}
  public static byte[] Write(AafClip c){
   Check(c);byte[] stamp=Stamp(c.When),tape=MobId(c.Tape);long frames=c.Tracks[0].Length;
   List<Item> mobs=new List<Item>(),slots=new List<Item>();
   for(int i=0;i<c.Tracks.Count;i++)slots.Add(Slot(i+1,-1,Source(c.Tracks[i].Video,frames,c.Tracks[i].Umid,i+1)));
   mobs.Add(Tape(c,tape,stamp));mobs.Add(Dates(new Item(0x36).Vector(0xfffc,Attributes(c,frames,false)).Vector(0x4403,slots.ToArray()),stamp).Text(0x4402,c.Name).Raw(0x4401,MobId(c.Mob)));
   for(int i=0;i<c.Tracks.Count;i++)mobs.Add(FileMob(c.Tracks[i],tape,i+1,frames,stamp,false));
   Output o=new Output();o.Write(Partition(false,0,0,0));o.Write(Packet(Hex("060e2b34010101010301021001000000"),new byte[Primer-25-o.File.Length]));
   Compose(o,new Item(0x18).Vector(0x1901,mobs.ToArray()),Maker(stamp),stamp,"060e2b34040101030e04020110000000",new Extra[0],null,false);
   long end=o.File.Length;o.Write(Partition(true,end,end,0));
   o.Write(Packet(Hex("060e2b34020501010d01020101110100"),Join(new byte[16],Big(end,8),Big(53,4))));
   byte[] file=o.File.ToArray();byte[] first=Partition(false,0,end,end-Primer);Buffer.BlockCopy(first,0,file,0,first.Length);return file;
  }
  // The definitions of the format start here, after the partition and its filling.
  const int Primer=256;
  // Creates a new file; an existing one is never replaced.
  public static void Save(AafClip c,string path){
   byte[] data=Write(c);
   using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(data,0,data.Length);f.Flush(true);}
  }
  static Stream Resource(){
   Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream(Base);if(s==null)throw new InvalidOperationException("Este executável foi gerado sem a base do AAF.");return s;
  }
 }
}
