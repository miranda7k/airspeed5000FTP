using System;
using System.Collections.Generic;
using System.IO;
using MmIe.Core.Ingest;

namespace AirSpeed {
 // Writes one track as the Avid systems write their own media: MXF OP-Atom with the Avid dictionaries, descriptor, keys and index.
 // The files that FFmpeg calls OP-Atom follow only the SMPTE standard: the Interplay registers the clip, but the Media Indexer
 // does not bring that media online. Structure and values are those of the files that a commercial ingest system writes with the
 // libraries of Avid and that stay online at the station; the definitions are the same ones of the AAF. The index of the picture
 // follows bmx (BBC, BSD licence). The compressed picture and the samples are copied as they are.
 public static class AvidMxf {
  // The picture starts at a fixed place, so the header can be written after the length of the file is known.
  const int Body=0x40020,Grid=256,Block=0x20000;public const int Start=0x60000;const byte Key=0x88;
  static readonly byte[] Filler=AafWriter.Hex("060e2b34010101010301021001000000");
  const string Atom="060e2b34040101020d01020110020000",Pictures="060e2b34040101010e04030102030000",Sounds="060e2b34040101010d01030102060200";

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
    Put(m,AafWriter.Join(new byte[]{0,0,0x80},AafWriter.Big(total,8)));return m.ToArray();
   }
  }
  // ---- Header ------------------------------------------------------------------------------------
  static byte[] Header(AafClip c,int track,string container){
   AafTrack mine=c.Tracks[track];byte[] stamp=AafWriter.Stamp(c.When),tape=AafWriter.MobId(c.Tape);List<AafWriter.Item> lines=new List<AafWriter.Item>();
   for(int i=0;i<c.Tracks.Count;i++){AafTrack t=c.Tracks[i];lines.Add(AafWriter.Slot(i+1,-1,AafWriter.Source(t.Video,t.Length,t.Umid,i+1),t.Video?AafWriter.Rate:48000,t.Video?AafWriter.Scale:1));}
   AafWriter.Item clip=AafWriter.Dates(new AafWriter.Item(0x36).Vector(0xfffc,AafWriter.Attributes(c,c.Tracks[0].Length,true)).Vector(0x4403,lines.ToArray()),stamp).Text(0x4402,c.Name).Raw(0x4401,AafWriter.MobId(c.Mob));
   AafWriter.Item content=new AafWriter.Item(0x18).Vector(0x1902,new AafWriter.Item(0x23).Int(0x3f06,2).Int(0x3f07,1).Raw(0x2701,mine.Umid)).Vector(0x1901,AafWriter.Tape(c,tape,stamp),clip,AafWriter.FileMob(mine,tape,track+1,mine.Length,stamp,true));
   AafWriter.Output o=new AafWriter.Output();o.Write(new byte[Grid]);
   // The tags of the properties that only the media uses; the others are already in the definitions. The first belongs to the root.
   const int project=0xffbc;
   AafWriter.Extra[] extra=new AafWriter.Extra[]{new AafWriter.Extra(0,0x0022,"","060e2b340101010a0601010719000000",""),
    new AafWriter.Extra(0x2f,project,"ProjectEditRate","8c70a718467ae486f36546b1387c4ee9","060e2b34010401010301010000000000"),new AafWriter.Extra(0x2f,0xffbb,"AudioRateAdjustmentFactor","859699b579e177a6b7d51ad5650b4d3a","060e2b34010401010101020000000000")};
   AafWriter.Compose(o,content,AafWriter.Maker(stamp),stamp,Atom,extra,delegate(AafWriter.Item h){h.Int(project,AafWriter.Rate,AafWriter.Scale).Raw(0x3b0a,"0000000100000010"+container);},true);
   if(o.File.Length>Body-25)throw new InvalidDataException("Cabeçalho grande demais no MXF.");
   o.File.Position=o.File.Length;Fill(o.File,Body);return o.File.ToArray();
  }
  // ---- The file ----------------------------------------------------------------------------------
  // `essence` is a plain MPEG-2 stream, or 24-bit samples of one channel. Creates a new file; an existing one is never replaced.
  public static void Write(AafClip clip,int track,string essence,string path,TransferControl token){
   AafWriter.Check(clip);AafTrack t=clip.Tracks[track];string container=t.Video?Pictures:Sounds;byte[] element=AafWriter.Hex(t.Video?"060e2b34010201010d01030115010601":"060e2b34010201010d01030116010201");
   using(FileStream input=new FileStream(essence,FileMode.Open,FileAccess.Read,FileShare.Read,1<<16,FileOptions.SequentialScan))
   using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1<<16)){
    long start=Start,done=0,total=input.Length;f.Write(new byte[Body],0,Body);f.Write(new byte[start-Body],0,(int)(start-Body));
    byte[] block=new byte[1<<20];PictureIndex frames=t.Video?new PictureIndex():null;int n;
    while((n=input.Read(block,0,block.Length))>0){token.Check();if(frames!=null)frames.Add(block,n);f.Write(block,0,n);done+=n;if(token.Progress!=null)token.Progress(done,Math.Max(1,total));}
    if(t.Video?frames.Count!=t.Length||frames.Count==0||frames.At[0]!=0:done!=t.Length*3)throw new InvalidDataException(Path.GetFileName(path)+": a mídia tem "+(t.Video?frames.Count+" quadros":done/3+" amostras")+" e deveria ter "+t.Length+".");
    long end=Next(f.Position,Body,Block);Fill(f,end);long index=end+Block-57;t.Index=t.Video?index-start:0;
    // Avid keeps the whole index in one segment; when it does not fit in 16 bits, the count before the entries gives the size.
    byte[] entries=frames==null?new byte[0]:frames.Entries(done),segment=AafWriter.Join(AafWriter.Hex("3c0a0010"+Guid.NewGuid().ToString("N")+"3f0b0008"),t.Video?AafWriter.Hex("00007530000003e9"):AafWriter.Hex("0000bb8000000001"),AafWriter.Hex("3f0c0008"),new byte[8],
     AafWriter.Hex("3f0d0008"),AafWriter.Big(t.Video?t.Length:0,8),AafWriter.Hex("3f050004"),AafWriter.Big(t.Video?0:3,4),AafWriter.Hex("3f060004"+"00000002"+"3f070004"+"00000001"));
    segment=AafWriter.Join(segment,AafWriter.Hex("3f08000100"+"3f0a"),AafWriter.Big(Math.Min(65535,entries.Length+8),2),AafWriter.Big(entries.Length/11,4),AafWriter.Big(11,4),entries);
    f.Position=index;Put(f,AafWriter.Packet(AafWriter.Hex("060e2b34025301010d01020101100100"),segment));long tail=Next(f.Position,end,Block);Fill(f,tail);
    Put(f,AafWriter.Packet(AafWriter.Hex("060e2b34020501010d01020101110100"),AafWriter.Join(new byte[12],AafWriter.Big(1,4),AafWriter.Big(Body,8),new byte[4],AafWriter.Big(end,8),AafWriter.Big(65,4))));
    f.Position=end;Put(f,Partition(4,Block,end,Body,end,0,tail-index,2,0,container));Fill(f,index);
    f.Position=Body;Put(f,Partition(3,Block,Body,0,end,0,0,0,1,container));Fill(f,start-25);Put(f,Head(element,done));
    byte[] header=Header(clip,track,container);f.Position=0;Put(f,header);f.Position=0;Put(f,Partition(1+1,Grid,0,0,end,Body-Grid,0,0,0,container));Fill(f,Grid);f.Flush(true);
   }
  }
 }
}
