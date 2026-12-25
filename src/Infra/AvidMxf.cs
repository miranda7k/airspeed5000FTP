using System;
using System.Collections.Generic;
using System.IO;
using MmIe.Core.Ingest;

namespace AirSpeed {
 // Writes one track as the Avid systems write their own media: MXF OP-Atom with the Avid dictionaries, descriptor, keys and index.
 // The files that FFmpeg calls OP-Atom follow only the SMPTE standard: the Interplay registers the clip, but the Media Indexer
 // does not bring that media online. Layout and values follow the Avid files described by bmx (BBC, BSD licence), and the
 // definitions are the same ones of the AAF. The compressed picture and the samples are copied as they are.
 public static class AvidMxf {
  // The picture starts at a fixed place, so the header can be written after the length of the file is known.
  const int Body=0x40020,Grid=256;const byte Key=0x88;
  static readonly byte[] Filler=AafWriter.Hex("060e2b34010101010301021001000000");
  const string Atom="060e2b34040101020d01020110030000",Pictures="060e2b34040101010e04030102030000",Sounds="060e2b34040101010d01030102060200";

  // ---- Places in the file ------------------------------------------------------------------------
  static byte[] Head(byte[] key,long size){return AafWriter.Join(key,new byte[]{Key},AafWriter.Big(size,8));}
  // Next multiple of the grid, counted from the start of the partition; a filling needs at least 25 bytes.
  static long Next(long at,long start,long grid){long to=start+(at-start+grid-1)/grid*grid;return to!=at&&to-at<25?to+grid:to;}
  static void Fill(Stream s,long to){long size=to-s.Position;if(size==0)return;if(size<25)throw new InvalidOperationException("Espaço de preenchimento inválido.");Put(s,Head(Filler,size-25));byte[] zero=new byte[65536];for(size-=25;size>0;size-=zero.Length)s.Write(zero,0,(int)Math.Min(size,zero.Length));}
  static void Put(Stream s,byte[] b){s.Write(b,0,b.Length);}
  static byte[] Partition(int kind,int grid,long at,long before,long footer,long header,long index,int indexId,int bodyId,string container){
   return AafWriter.Packet(AafWriter.Hex("060e2b34020501010d010201010"+kind+"0400"),AafWriter.Join(AafWriter.Hex("00010002"),AafWriter.Big(grid,4),AafWriter.Big(at,8),AafWriter.Big(before,8),AafWriter.Big(footer,8),AafWriter.Big(header,8),AafWriter.Big(index,8),AafWriter.Big(indexId,4),new byte[8],AafWriter.Big(bodyId,4),AafWriter.Hex(Atom),AafWriter.Hex("0000000100000010"+container)));
  }
  // ---- The picture, frame by frame ---------------------------------------------------------------
  // What the index needs to know about each frame of an MPEG-2 stream, in the order in which it is stored.
  public sealed class PictureIndex {
   public readonly List<long> At=new List<long>();readonly List<byte> marks=new List<byte>();readonly List<short> turn=new List<short>();
   const byte Sequence=1,Group=2,Closed=4;
   uint last=0xffffffff;long position,start=-1;byte pending;bool picture;int code=-1,left;uint value;long found;
   public int Count {get{return At.Count;}}
   void Begin(long at){start=at;pending=0;picture=false;}
   void Shown(){
    if(code==0xb8){if((value&0x40)!=0)pending|=Closed;return;}
    int reference=(int)(value>>6&1023);byte type=(byte)(value>>3&7);
    if(picture){
     // The second field of the same frame repeats its number.
     if(reference==turn[turn.Count-1])return;
     Begin(found);
    }
    At.Add(start);marks.Add((byte)(pending|type<<4));turn.Add((short)reference);picture=true;
   }
   public void Add(byte[] b,int n){
    for(int i=0;i<n;i++){
     last=last<<8|b[i];position++;
     if(left>0){value=value<<8|b[i];if(--left==0)Shown();}
     if((last&0xffffff00)!=0x100)continue;
     int now=b[i];if(now!=0&&now!=0xb3&&now!=0xb8)continue;
     found=position-4;code=now;value=0;
     if(now==0){if(start<0)Begin(found);left=2;continue;}
     if(start<0||picture)Begin(found);
     if(now==0xb3){pending|=Sequence;left=0;}else{pending|=Group;left=4;}
    }
   }
   static byte Two(int offset){if(offset<-64||offset>63)throw new InvalidDataException("O vídeo tem grupos de quadros longos demais para o MXF Avid.");return (byte)(sbyte)(offset*2);}
   // Two entries for each frame, one for each field, and a last one with the end of the picture.
   public byte[] Entries(long total){
    MemoryStream m=new MemoryStream();int key=0,previous=0,first=0,shown=0;bool closed=true;int[] place=null;
    for(int i=0;i<At.Count;i++){
     int type=marks[i]>>4;bool sequence=(marks[i]&Sequence)!=0;
     if(place==null||(marks[i]&Group)!=0){
      if((marks[i]&Group)!=0)closed=(marks[i]&Closed)!=0;first=i;int end=i+1;while(end<At.Count&&(marks[end]&Group)==0)end++;
      place=new int[end-i];for(int k=i;k<end;k++)if(turn[k]<place.Length)place[turn[k]]=k-i-turn[k];
     }
     int back=type==1?0:(!closed&&key+shown>=i?previous:key)-i,flags=type==1?(sequence?0xc0:0):(type==2?0x20:0x30)|(sequence?0x40:0);
     if(type==1){previous=key;key=i;shown=turn[i];}
     byte[] entry=AafWriter.Join(new byte[]{Two(place[i-first]),Two(back),(byte)flags},AafWriter.Big(At[i],8));Put(m,entry);Put(m,entry);
    }
    Put(m,AafWriter.Join(new byte[]{0,0,0xc0},AafWriter.Big(total,8)));return m.ToArray();
   }
  }
  // ---- Header ------------------------------------------------------------------------------------
  static AafWriter.Item Descriptor(AafTrack t,long bytes){
   if(!t.Video)return new AafWriter.Item(0x48).Int(0x3006,1).Int(0x3d09,144000).Short(0x3d0a,3).Int(0x3d01,24).Int(0x3d03,48000,1).Int(0x3d07,1).Raw(0x3004,"060e2b34010101ff4b464141000d4d4f").Long(0x3002,t.Length).Int(0x3001,48000,1);
   return AafWriter.Station(new AafWriter.Item(0x28).Int(0x3006,1)).Int(0xfff3,0).Int(0xfff4,unchecked((int)bytes)).Raw(0x3004,"060e2b34010101ff4b464141000d4d4f").Long(0x3002,t.Length).Int(0x3001,AafWriter.Rate,AafWriter.Scale);
  }
  static AafWriter.Item Line(int id,int number,string name,AafTrack t,byte[] source,int slot){
   return new AafWriter.Item(0x3b).Long(0x4b02,0).Raw(0x4b01,t.Video?AafWriter.Join(AafWriter.Big(AafWriter.Rate,4),AafWriter.Big(AafWriter.Scale,4)):AafWriter.Join(AafWriter.Big(48000,4),AafWriter.Big(1,4)))
    .Object(0x4803,AafWriter.Source(t.Video,t.Length,source,slot)).Int(0x4804,number).Int(0x4801,id).Text(0x4802,name);
  }
  static byte[] Header(AafClip c,int track,long bytes,string container){
   AafTrack mine=c.Tracks[track];byte[] stamp=AafWriter.Stamp(c.When),tape=AafWriter.MobId(c.Tape),master=AafWriter.MobId(c.Mob);
   List<AafWriter.Item> lines=new List<AafWriter.Item>();int sounds=0;
   for(int i=0;i<c.Tracks.Count;i++){AafTrack t=c.Tracks[i];int number=t.Video?1:++sounds;lines.Add(Line(i+1,number,(t.Video?"V":"A")+number,t,t.Umid,1));}
   // The tags of the properties that only the media uses; the others are already in the definitions.
   const int project=0xffbc,mob=0xffbb,file=0xffba,convert=0xffb9;
   AafWriter.Item clip=AafWriter.Dates(new AafWriter.Item(0x36).Int(0xffff,7).Byte(convert,0).Vector(0x4403,lines.ToArray()),stamp).Text(0x4402,c.Name).Raw(0x4401,master);
   AafWriter.Item own=AafWriter.Dates(new AafWriter.Item(0x37).Object(0x4701,Descriptor(mine,bytes)).Vector(0x4403,Line(1,mine.Video?AafWriter.PictureTrack:AafWriter.SoundTrack,mine.Video?"V1":"A1",mine,tape,track+2)),stamp).Raw(0x4401,mine.Umid);
   AafWriter.Item content=new AafWriter.Item(0x18).Vector(0x1901,clip,own,AafWriter.Tape(c,tape,stamp,true)).Vector(0x1902,new AafWriter.Item(0x23).Raw(0x2701,mine.Umid).Int(0x3f06,2).Int(0x3f07,1));
   AafWriter.Output o=new AafWriter.Output();o.Write(new byte[Grid]);
   AafWriter.Extra[] extra=new AafWriter.Extra[]{
    new AafWriter.Extra(0x2f,project,"ProjectEditRate","8c70a718467ae486f36546b1387c4ee9","060e2b34010401010301010000000000"),new AafWriter.Extra(0x2f,mob,"MasterMobID","ae5878e041454179ffdd41e1ae2c49c6","060e2b34010401010103020000000000"),
    new AafWriter.Extra(0x2f,file,"EssenceFileMobID","8b2f680dff611381abf1b7718efd4802","060e2b34010401010103020000000000"),new AafWriter.Extra(0x34,convert,"ConvertFrameRate","a8f3f2eba54244ded4243bd401424595","060e2b34010401010104010000000000")};
   AafWriter.Compose(o,content,AafWriter.Maker(stamp),stamp,Atom,extra,delegate(AafWriter.Item h){
    h.Raw(0x3b0a,"0000000100000010"+container).Raw(0x3b0b,"0000000100000010"+"060e2b34040101010d01040101010100").Int(project,AafWriter.Rate,AafWriter.Scale).Raw(mob,master).Raw(file,mine.Umid);});
   if(o.File.Length>Body-25)throw new InvalidDataException("Cabeçalho grande demais no MXF.");
   o.File.Position=o.File.Length;Fill(o.File,Body);return o.File.ToArray();
  }
  // ---- The file ----------------------------------------------------------------------------------
  // `essence` is a plain MPEG-2 stream, or 24-bit samples of one channel. Creates a new file; an existing one is never replaced.
  public static void Write(AafClip clip,int track,string essence,string path,TransferControl token){
   AafWriter.Check(clip);AafTrack t=clip.Tracks[track];string container=t.Video?Pictures:Sounds;int grid=t.Video?0x20000:0x1000;byte[] element=AafWriter.Hex(t.Video?"060e2b34010201010e04030115010301":"060e2b34010201010d01030116010201");
   using(FileStream input=new FileStream(essence,FileMode.Open,FileAccess.Read,FileShare.Read,1<<16,FileOptions.SequentialScan))
   using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1<<16)){
    long start=Body+grid-0x20,done=0,total=input.Length;f.Write(new byte[Body],0,Body);f.Write(new byte[start-Body],0,(int)(start-Body));
    byte[] block=new byte[1<<20];PictureIndex frames=t.Video?new PictureIndex():null;int n;
    while((n=input.Read(block,0,block.Length))>0){token.Check();if(frames!=null)frames.Add(block,n);f.Write(block,0,n);done+=n;if(token.Progress!=null)token.Progress(done,Math.Max(1,total));}
    if(t.Video?frames.Count!=t.Length||frames.Count==0||frames.At[0]!=0:done!=t.Length*3)throw new InvalidDataException(Path.GetFileName(path)+": a mídia tem "+(t.Video?frames.Count+" quadros":done/3+" amostras")+" e deveria ter "+t.Length+".");
    long end=Next(f.Position,Body,grid);Fill(f,end);long index=end+Grid-57;
    // Avid keeps the whole index in one segment; when it does not fit in 16 bits, the count before the entries gives the size.
    byte[] entries=frames==null?null:frames.Entries(done),segment=AafWriter.Join(AafWriter.Hex("3c0a0010"+Guid.NewGuid().ToString("N")+"3f0b0008"),t.Video?AafWriter.Hex("00007530000003e9"):AafWriter.Hex("0000bb8000000001"),AafWriter.Hex("3f0c0008"),new byte[8],
     AafWriter.Hex("3f0d0008"),AafWriter.Big(t.Length,8),AafWriter.Hex("3f050004"),AafWriter.Big(t.Video?0:3,4),AafWriter.Hex("3f060004"+"00000002"+"3f070004"+"00000001"));
    if(entries!=null)segment=AafWriter.Join(segment,AafWriter.Hex("3f08000100"+"3f0e000100"+"3f0a"),AafWriter.Big(Math.Min(65535,entries.Length+8),2),AafWriter.Big(entries.Length/11,4),AafWriter.Big(11,4),entries);
    f.Position=index;Put(f,AafWriter.Packet(AafWriter.Hex("060e2b34025301010d01020101100100"),segment));long tail=Next(f.Position,end,Grid);Fill(f,tail);
    Put(f,AafWriter.Packet(AafWriter.Hex("060e2b34020501010d01020101110100"),AafWriter.Join(new byte[12],AafWriter.Big(1,4),AafWriter.Big(Body,8),new byte[4],AafWriter.Big(end,8),AafWriter.Big(65,4))));
    f.Position=end;Put(f,Partition(4,Grid,end,Body,end,0,tail-index,2,0,container));Fill(f,index);
    f.Position=Body;Put(f,Partition(3,grid,Body,0,end,0,0,0,1,container));Fill(f,start-25);Put(f,Head(element,done));
    byte[] header=Header(clip,track,done,container);f.Position=0;Put(f,header);f.Position=0;Put(f,Partition(1+1,Grid,0,0,end,Body-Grid,0,0,0,container));Fill(f,Grid);f.Flush(true);
   }
  }
 }
}
