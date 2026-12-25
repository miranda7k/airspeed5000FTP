using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace AirSpeed {
 // One file of the clip: Umid is the file package identifier read from the MXF, in the order of the bytes in the file.
 public class AafTrack {public bool Video;public byte[] Umid;public long Length;public string Locator;}
 public class AafClip {
  // Origin is the locator of the original video; Import identifies it inside the AAF.
  public string Name="",Origin="";public Guid Mob=Guid.NewGuid(),Import=Guid.NewGuid();public long Start;public bool Drop;public DateTime When=DateTime.UtcNow;
  public List<AafTrack> Tracks=new List<AafTrack>();
 }
 // Writes the AAF that describes one master clip in the station's format: XDCAM HD422 50 Mb/s 1080i59.94 and mono 24-bit sounds.
 // The chain is the one found in the files that Media Composer writes: master clip, one file for each track, and the
 // imported original, which holds the timecode. A file that points to no origin does not appear in any of them.
 // The dictionaries that every AAF carries come ready in assets/aaf-base.gz; only the clip is built here.
 public static class AafWriter {
  public const string Base="AirSpeed.aaf-base.gz";
  // Changes with the content of the AAF, so a clip refused with an older one gets a new AAF before it is sent again.
  public const int Form=2;
  const int Rate=30000,Scale=1001;
  sealed class Entry {
   public string Name;public byte[] Class,Data;public List<Entry> Children=new List<Entry>();
   public int Id,Left=-1,Right=-1,Child=-1,First=-2;public bool Red;
   public Entry Add(Entry e){Children.Add(e);return e;}
   public Entry Find(string name){foreach(Entry e in Children)if(e.Name==name)return e;throw new InvalidDataException("Base do AAF incompleta: "+name);}
  }
  // ---- Properties ------------------------------------------------------------------------------
  sealed class Props {
   readonly List<byte[]> values=new List<byte[]>();readonly List<int> ids=new List<int>(),forms=new List<int>();
   public Props Add(int id,int form,byte[] value){ids.Add(id);forms.Add(form);values.Add(value);return this;}
   public Props Raw(int id,byte[] value){return Add(id,0x82,value);}
   public Props Byte(int id,int v){return Raw(id,new byte[]{(byte)v});}
   public Props Short(int id,int v){return Raw(id,BitConverter.GetBytes((ushort)v));}
   public Props Int(int id,params int[] v){return Raw(id,Join(Array.ConvertAll<int,byte[]>(v,BitConverter.GetBytes)));}
   public Props Long(int id,long v){return Raw(id,BitConverter.GetBytes(v));}
   public Props Text(int id,string v){return Raw(id,Wide(v));}
   public Props Object(int id,string name){return Add(id,0x22,Wide(name));}
   public Props Vector(int id,string name){return Add(id,0x32,Wide(name));}
   public Props Weak(int id,string hex){return Add(id,0x02,Hex(hex));}
   public Entry Stream(){
    MemoryStream m=new MemoryStream();BinaryWriter w=new BinaryWriter(m);w.Write((byte)0x4c);w.Write((byte)0x20);w.Write((ushort)ids.Count);
    for(int i=0;i<ids.Count;i++){w.Write((ushort)ids[i]);w.Write((ushort)forms[i]);w.Write((ushort)values[i].Length);}
    foreach(byte[] v in values)w.Write(v);w.Flush();return new Entry{Name="properties",Data=m.ToArray()};
   }
  }
  static byte[] Wide(string s){return Encoding.Unicode.GetBytes(s+"\0");}
  static byte[] Join(params byte[][] parts){MemoryStream m=new MemoryStream();foreach(byte[] p in parts)m.Write(p,0,p.Length);return m.ToArray();}
  public static byte[] Hex(string s){byte[] b=new byte[s.Length/2];for(int i=0;i<b.Length;i++)b[i]=Convert.ToByte(s.Substring(i*2,2),16);return b;}
  // Class identifiers differ only in one byte.
  static byte[] Class(int kind){return Hex("0101010d010100"+kind.ToString("x2")+"060e2b3402060101");}
  const string Picture="0200011b100202030100010000060e2b3404010101",Sound="0200011b100202030100020000060e2b3404010101",Clock="0200011b100102030100010000060e2b3404010101",Container="0300011b104141464b0d004f4d060e2b34010101ff";
  static byte[] Stamp(DateTime t){return Join(BitConverter.GetBytes((ushort)t.Year),new byte[]{(byte)t.Month,(byte)t.Day,(byte)t.Hour,(byte)t.Minute,(byte)t.Second,(byte)(t.Millisecond/4)});}
  static Entry Index(string name,int count){MemoryStream m=new MemoryStream();BinaryWriter w=new BinaryWriter(m);w.Write(count);w.Write(count);w.Write(-1);for(int i=0;i<count;i++)w.Write(i);w.Flush();return new Entry{Name=name+" index",Data=m.ToArray()};}
  // The AAF keeps the last sixteen bytes as a Windows GUID: the first three groups are reversed.
  static byte[] Stored(byte[] umid){byte[] b=(byte[])umid.Clone();Array.Reverse(b,16,4);Array.Reverse(b,20,2);Array.Reverse(b,22,2);return b;}
  static byte[] MasterId(Guid g){return Join(Hex("060a2b340101010501010f2013000000"),g.ToByteArray());}
  // ---- The clip ----------------------------------------------------------------------------------
  static Entry Source(string name,string kind,long length,byte[] mob,int slot){
   Entry e=new Entry{Name=name,Class=Class(0x11)};
   e.Add(new Props().Weak(0x0201,kind).Long(0x0202,length).Long(0x1201,0).Raw(0x1101,mob??new byte[32]).Int(0x1102,slot).Stream());return e;
  }
  static Entry Timecode(AafClip c,long frames){
   Entry e=new Entry{Name="Segment-4803",Class=Class(0x14)};
   e.Add(new Props().Weak(0x0201,Clock).Long(0x0202,frames).Long(0x1501,c.Start).Short(0x1502,30).Byte(0x1503,c.Drop?1:0).Stream());return e;
  }
  static void Slot(Entry mob,int index,int id,string name,int track,Entry segment){
   Entry e=mob.Add(new Entry{Name="Slots-4403{"+index.ToString("x")+"}",Class=Class(0x3b)});
   e.Add(new Props().Int(0x4801,id).Text(0x4802,name).Int(0x4804,track).Long(0x4b02,0).Int(0x4b01,Rate,Scale).Object(0x4803,"Segment-4803").Stream());e.Add(segment);
  }
  static Props Mob(string name,byte[] id,byte[] stamp){return new Props().Text(0x4402,name).Raw(0x4401,id).Raw(0x4405,stamp).Raw(0x4404,stamp).Vector(0x4403,"Slots-4403");}
  // The original: one slot for each track, which ends there, and the timecode.
  static Entry ImportMob(string name,AafClip c,byte[] id,long frames){
   Entry m=new Entry{Name=name,Class=Class(0x37)};int n=c.Tracks.Count,sounds=0;
   m.Add(Mob(c.Name,id,Stamp(c.When)).Object(0x4701,"EssenceDescription-4701").Stream());m.Add(Index("Slots-4403",n+1));
   for(int i=0;i<n;i++){bool v=c.Tracks[i].Video;Slot(m,i,i+1,"",v?1:++sounds,Source("Segment-4803",v?Picture:Sound,frames,null,0));}
   Slot(m,n,n+1,"",1,Timecode(c,frames));
   Entry d=m.Add(new Entry{Name="EssenceDescription-4701",Class=Class(0x4a)});d.Add(new Props().Vector(0x2f01,"Locator-2f01").Stream());Locate(d,c.Origin);return m;
  }
  static void Locate(Entry d,string url){
   d.Add(Index("Locator-2f01",1));d.Add(new Entry{Name="Locator-2f01{0}",Class=Class(0x32)}).Add(new Props().Text(0x4001,url).Stream());
  }
  // Slot 2 is the number of the track inside the MXF.
  static Entry FileMob(string name,AafClip c,AafTrack t,int track,byte[] id,byte[] origin,int slot,long frames){
   Entry m=new Entry{Name=name,Class=Class(0x37)};
   m.Add(Mob(c.Name,id,Stamp(c.When)).Object(0x4701,"EssenceDescription-4701").Stream());m.Add(Index("Slots-4403",1));
   Slot(m,0,2,"",track,Source("Segment-4803",t.Video?Picture:Sound,frames,origin,slot));
   Entry d=m.Add(new Entry{Name="EssenceDescription-4701",Class=Class(t.Video?0x28:0x48)});Props p=new Props();
   if(t.Video)p.Int(0x3301,8).Int(0x3302,2).Int(0x320e,16,9).Int(0x3203,1920).Int(0x320d,21,584).Int(0x3202,544).Int(0x3001,Rate,Scale).Byte(0x320c,1).Long(0x3002,t.Length)
    // ResolutionID of XDCAM HD422 50 Mb/s in the Avid systems, and its compression label.
    .Int(0xffa5,4076).Raw(0x3201,Hex("0202010404010003060e2b3404010103")).Int(0x3308,1).Int(0x3205,1920).Int(0x3204,540).Int(0x3206,0).Int(0x3207,0).Int(0x3209,1920).Int(0x3208,540).Int(0x320a,0).Int(0x320b,0).Int(0x3304,16).Int(0x3305,235).Int(0x3306,225).Int(0x3006,2).Weak(0x3004,Container);
   else p.Short(0x3d0a,3).Int(0x3d09,144000).Int(0x3d07,1).Int(0x3d01,24).Int(0x3d03,48000,1).Int(0x3001,48000,1).Long(0x3002,t.Length).Int(0x3006,2).Weak(0x3004,Container);
   d.Add(p.Vector(0x2f01,"Locator-2f01").Stream());Locate(d,t.Locator);return m;
  }
  static void Check(AafClip c){
   if(String.IsNullOrEmpty(c.Name)||c.Name.IndexOf('\0')>=0)throw new ArgumentException("O clipe precisa de um nome.");
   if(c.Tracks.Count<1||c.Tracks.Count>17||!c.Tracks[0].Video||c.Tracks.FindAll(delegate(AafTrack t){return t.Video;}).Count!=1)throw new ArgumentException("O clipe precisa de um vídeo e de até 16 áudios.");
   if(String.IsNullOrEmpty(c.Origin)||c.Origin.Length>4000)throw new ArgumentException("Localização do original inválida.");
   Dictionary<string,bool> seen=new Dictionary<string,bool>();double seconds=c.Tracks[0].Length*(double)Scale/Rate;
   foreach(AafTrack t in c.Tracks){
    if(t.Umid==null||t.Umid.Length!=32||seen.ContainsKey(Convert.ToBase64String(t.Umid)))throw new ArgumentException("Identificador de mídia ausente ou repetido.");seen[Convert.ToBase64String(t.Umid)]=true;
    if(t.Length<1||Math.Abs((t.Video?t.Length*(double)Scale/Rate:t.Length/48000.0)-seconds)>1.5/48000)throw new ArgumentException("As trilhas têm durações diferentes.");
    // A text property holds at most 64 KB.
    if(String.IsNullOrEmpty(t.Locator)||t.Locator.Length>4000)throw new ArgumentException("Localização de mídia inválida.");
   }
  }
  public static byte[] Write(AafClip c,Stream gz){
   Check(c);Entry root=Load(gz),header=root.Find("Header-2");byte[] stamp=Stamp(c.When);
   header.Add(new Props().Object(0x3b04,"Dictionary-3b04").Object(0x3b03,"Content-3b03").Raw(0x3b09,Hex("0112010d00010000060e2b3404010105")).Int(0x3b07,1).Raw(0x3b05,new byte[]{1,1}).Vector(0x3b06,"Identifi-ionList-3b06").Raw(0x3b02,stamp).Raw(0x3b01,new byte[]{0x49,0x49}).Stream());
   header.Add(Index("Identifi-ionList-3b06",1));
   header.Add(new Entry{Name="Identifi-ionList-3b06{0}",Class=Class(0x30)}).Add(new Props().Text(0x3c02,"MM Central").Text(0x3c01,"MM Central").Text(0x3c04,Release.Version).Raw(0x3c05,new Guid("b1f3b9d8-51f0-4b0e-9a55-6d1c64f0c2a7").ToByteArray()).Raw(0x3c06,stamp).Text(0x3c08,"Windows").Raw(0x3c09,Guid.NewGuid().ToByteArray()).Stream());
   Entry content=header.Add(new Entry{Name="Content-3b03",Class=Class(0x18)});content.Add(new Props().Add(0x1901,0x3a,Wide("Mobs-1901")).Stream());
   long frames=c.Tracks[0].Length;byte[] master=MasterId(c.Mob);List<byte[]> ids=new List<byte[]>();ids.Add(master);
   byte[] origin=MasterId(c.Import);Entry m=content.Add(new Entry{Name="Mobs-1901{0}",Class=Class(0x36)});
   // ConvertFrameRate and the attribute of the position, as every clip of the editor has.
   m.Add(Mob(c.Name,master,stamp).Byte(0xff94,0).Vector(0xff92,"MobAttributeList-ff92").Stream());m.Add(Index("MobAttributeList-ff92",1));
   m.Add(new Entry{Name="MobAttributeList-ff92{0}",Class=Class(0x3f)}).Add(new Props().Text(0x5001,"_USER_POS").Raw(0x5003,Hex("4c0007010100000000060e2b340104010100000000")).Stream());
   m.Add(Index("Slots-4403",c.Tracks.Count));int sounds=0;
   for(int i=0;i<c.Tracks.Count;i++){
    AafTrack t=c.Tracks[i];byte[] id=Stored(t.Umid);ids.Add(id);int number=t.Video?1:++sounds;
    // Each kind has its own count, as in the editor: V1, A1, A2.
    Slot(m,i,i+1,(t.Video?"V":"A")+number,number,Source("Segment-4803",t.Video?Picture:Sound,frames,id,2));
    content.Add(FileMob("Mobs-1901{"+(i+1).ToString("x")+"}",c,t,number,id,origin,i+1,frames));
   }
   ids.Add(origin);content.Add(ImportMob("Mobs-1901{"+(c.Tracks.Count+1).ToString("x")+"}",c,origin,frames));
   MemoryStream x=new MemoryStream();BinaryWriter w=new BinaryWriter(x);w.Write(ids.Count);w.Write(ids.Count);w.Write(-1);w.Write((ushort)0x4401);w.Write((byte)32);
   for(int i=0;i<ids.Count;i++){w.Write(i);w.Write(1);w.Write(ids[i]);}w.Flush();content.Add(new Entry{Name="Mobs-1901 index",Data=x.ToArray()});
   return Compound(root);
  }
  // Creates a new file; an existing one is never replaced.
  public static void Save(AafClip c,string path){
   byte[] data;using(Stream s=Resource())data=Write(c,s);
   using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(data,0,data.Length);f.Flush(true);}
  }
  static Stream Resource(){
   Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream(Base);if(s==null)throw new InvalidOperationException("Este executável foi gerado sem a base do AAF.");return s;
  }
  static Entry Load(Stream gz){
   byte[] all;using(GZipStream z=new GZipStream(gz,CompressionMode.Decompress)){MemoryStream m=new MemoryStream();z.CopyTo(m);all=m.ToArray();}
   Entry root=new Entry{Name="Root Entry",Class=Hex("a598b3b3901cd4118053080036210804")};Dictionary<string,Entry> folders=new Dictionary<string,Entry>();folders[""]=root;
   using(BinaryReader r=new BinaryReader(new MemoryStream(all)))while(r.BaseStream.Position<all.Length){
    bool stream=r.ReadByte()==1;int name=r.ReadUInt16(),size=r.ReadInt32();string path=Encoding.UTF8.GetString(r.ReadBytes(name));byte[] body=r.ReadBytes(size);int cut=path.LastIndexOf('/');
    Entry e=folders[cut<0?"":path.Substring(0,cut)].Add(new Entry{Name=path.Substring(cut+1)});if(stream)e.Data=body;else{e.Class=body;folders[path]=e;}
   }
   return root;
  }
  // ---- Container: Microsoft compound file, version 4 (4096-byte sectors) -------------------------
  const int Sector=4096,Mini=64,End=-2,Free=-1;
  static int Compare(Entry a,Entry b){
   if(a.Name.Length!=b.Name.Length)return a.Name.Length-b.Name.Length;return String.CompareOrdinal(a.Name.ToUpperInvariant(),b.Name.ToUpperInvariant());
  }
  // Balanced tree; only the incomplete last level is red, which keeps the rules that Windows expects.
  static int Tree(List<Entry> list,int from,int to,int level,int full){
   if(from>=to)return -1;int mid=(from+to)/2;Entry e=list[mid];e.Red=level>=full;
   e.Left=Tree(list,from,mid,level+1,full);e.Right=Tree(list,mid+1,to,level+1,full);return e.Id;
  }
  static void Number(Entry e,List<Entry> all){e.Id=all.Count;all.Add(e);foreach(Entry c in e.Children)Number(c,all);}
  static byte[] Pad(byte[] data,int size){byte[] b=new byte[(data.Length+size-1)/size*size];Buffer.BlockCopy(data,0,b,0,data.Length);return b;}
  static byte[] Compound(Entry root){
   List<Entry> all=new List<Entry>();Number(root,all);
   foreach(Entry e in all)if(e.Children.Count>0){
    List<Entry> sorted=new List<Entry>(e.Children);sorted.Sort(Compare);int full=0;while((1<<(full+1))-1<=sorted.Count)full++;
    e.Child=Tree(sorted,0,sorted.Count,0,full);
   }
   List<int> fat=new List<int>(),small=new List<int>();MemoryStream body=new MemoryStream(),mini=new MemoryStream();
   Func<List<int>,MemoryStream,byte[],int,int> put=delegate(List<int> table,MemoryStream where,byte[] data,int unit){
    if(data.Length==0)return End;byte[] b=Pad(data,unit);int first=table.Count,n=b.Length/unit;for(int i=1;i<n;i++)table.Add(first+i);table.Add(End);where.Write(b,0,b.Length);return first;
   };
   foreach(Entry e in all)if(e.Data!=null)e.First=e.Data.Length<Sector?put(small,mini,e.Data,Mini):put(fat,body,e.Data,Sector);
   byte[] minis=mini.ToArray();root.First=put(fat,body,minis,Sector);
   while(small.Count%(Sector/4)!=0)small.Add(Free);
   int miniTable=put(fat,body,Table(small),Sector);
   MemoryStream d=new MemoryStream();BinaryWriter w=new BinaryWriter(d);
   foreach(Entry e in all){
    byte[] name=Wide(e.Name);if(name.Length>64)throw new InvalidDataException("Nome longo no AAF: "+e.Name);
    w.Write(name);w.Write(new byte[64-name.Length]);w.Write((ushort)name.Length);w.Write((byte)(e==root?5:e.Data!=null?2:1));w.Write((byte)(e.Red?0:1));w.Write(e.Left);w.Write(e.Right);w.Write(e.Child);
    w.Write(e.Class??new byte[16]);w.Write(new byte[20]);w.Write(e==root||e.Data!=null?e.First:0);w.Write(e==root?(long)minis.Length:e.Data!=null?(long)e.Data.Length:0L);
   }
   while(d.Length%Sector!=0){w.Write(new byte[68]);w.Write(-1);w.Write(-1);w.Write(-1);w.Write(new byte[48]);w.Flush();}
   int directory=put(fat,body,d.ToArray(),Sector),directorySectors=(int)(d.Length/Sector),tables=1;
   while((fat.Count+tables+Sector/4-1)/(Sector/4)>tables)tables++;
   if(tables>109)throw new InvalidDataException("AAF grande demais.");
   int fatFirst=fat.Count;for(int i=0;i<tables;i++)fat.Add(-3);while(fat.Count%(Sector/4)!=0)fat.Add(Free);
   MemoryStream o=new MemoryStream();w=new BinaryWriter(o);
   // Signature, then the class that marks an AAF with 4 KB sectors.
   w.Write(Hex("d0cf11e0a1b11ae10102010d00020000060e2b3403020101"));w.Write((ushort)0x3e);w.Write((ushort)4);w.Write((ushort)0xfffe);w.Write((ushort)12);w.Write((ushort)6);w.Write(new byte[6]);
   w.Write(directorySectors);w.Write(tables);w.Write(directory);w.Write(0);w.Write(Sector);w.Write(miniTable);w.Write(small.Count/(Sector/4));w.Write(End);w.Write(0);
   for(int i=0;i<109;i++)w.Write(i<tables?fatFirst+i:Free);w.Write(new byte[Sector-512]);
   w.Write(body.ToArray());w.Write(Table(fat));w.Flush();return o.ToArray();
  }
  static byte[] Table(List<int> t){byte[] b=new byte[t.Count*4];Buffer.BlockCopy(t.ToArray(),0,b,0,b.Length);return b;}
 }
}
