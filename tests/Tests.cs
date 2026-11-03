using System;
using System.Collections.Generic;
using System.IO;
using AirSpeed;
class Tests {
 static int count;
 static void Check(bool value,string message){count++;if(!value)throw new Exception(message);}
 static FileEntry E(string name,long? size){return new FileEntry{Name=name,Size=size,Modified=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc)};}
 static int Integration(string folder){
  Profile p=new Profile();p.Host="127.0.0.1";p.Port=21210;p.User="anonymous";FtpClient ftp=new FtpClient(p);
  string input=Path.Combine(folder,"source.bin"),download=Path.Combine(folder,"download.bin"),resume=Path.Combine(folder,"resume.bin");
  byte[] data=new byte[700000];new Random(42).NextBytes(data);File.WriteAllBytes(input,data);
  ftp.Upload(input,"/clip.bin",new TransferControl());Check(ftp.Size("/clip.bin")==data.Length,"FTP upload size");
  List<FileEntry> files=ftp.List("/");Check(files.Count==1&&files[0].Name=="clip.bin"&&files[0].Size==data.Length,"FTP LIST SIZE MDTM");Check(files[0].Modified.HasValue,"FTP MDTM");
  ftp.Download("/clip.bin",download,0,new TransferControl());Check(Convert.ToBase64String(File.ReadAllBytes(download))==Convert.ToBase64String(data),"FTP download bytes");
  byte[] partial=new byte[100000];Array.Copy(data,partial,partial.Length);File.WriteAllBytes(resume,partial);ftp.Download("/clip.bin",resume,partial.Length,new TransferControl());Check(Convert.ToBase64String(File.ReadAllBytes(resume))==Convert.ToBase64String(data),"FTP REST resume bytes");
  TransferControl c=new TransferControl();c.Cancelled=true;bool cancelled=false;try{ftp.Download("/clip.bin",Path.Combine(folder,"cancel.bin"),0,c);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"FTP cancellation");
  Console.WriteLine(count+" verificações FTP passaram");return 0;
 }
 static int Main(string[] args){try{
 if(args.Length>0)return Integration(args[0]);
  FileEntry m=ListingParser.Parse("type=file;size=123;modify=20260101120000; material com espaço.mxf");Check(m.Name=="material com espaço.mxf"&&m.Size==123,"MLSD nomes");Check(m.Modified.Value.Kind==DateTimeKind.Utc,"MLSD UTC");
  Check(ListingParser.Parse("type=cdir; .")==null,"MLSD cdir");
  FileEntry u=ListingParser.Parse("-rw-r--r-- 1 user group 987 Jan  2 12:30 meu clipe.mxf");Check(u.Name=="meu clipe.mxf"&&u.Size==987,"Unix");Check(!u.Modified.HasValue,"LIST timezone desconhecido");
  Check(ListingParser.Parse("drwxr-xr-x 2 user group 4096 Dec 31 2025 pasta").Directory,"Unix pasta");
  Check(ListingParser.Parse("01-02-26  01:30PM  123 clipe com espaço.mxf").Size==123,"DOS arquivo");
  Check(ListingParser.Parse("01-02-2026  01:30PM  <DIR> pasta").Directory,"DOS pasta");
  bool thrown=false;try{ListingParser.Parse("listagem desconhecida");}catch(FormatException){thrown=true;}Check(thrown,"Parser rejeita desconhecido");
  thrown=false;try{ListingParser.Parse("type=file;size=1; ../escape");}catch(FormatException){thrown=true;}Check(thrown,"Travessia rejeitada");
  List<FileEntry> a=new List<FileEntry>{E("igual.mxf",1),E("diferente.mxf",2),E("esquerda.mxf",3)};
  List<FileEntry> b=new List<FileEntry>{E("igual.mxf",1),E("diferente.mxf",8),E("direita.mxf",3)};
  List<Comparison> r=CrossCheck.Compare(a,b,MatchKey.ExactName);Check(r.Count==4,"Quatro resultados");Dictionary<string,Comparison> rows=new Dictionary<string,Comparison>();foreach(Comparison c in r)rows[c.Name]=c;
  Check(rows["igual.mxf"].Group=="Em ambos, iguais","Igualdade");Check(rows["diferente.mxf"].Group=="Em ambos, divergentes","Divergência");Check(rows["esquerda.mxf"].Group=="Só no AirSpeed","Só AirSpeed");Check(rows["direita.mxf"].Group=="Só na outra fonte","Só outra");
  r=CrossCheck.Compare(new FileEntry[]{E("clip.mxf",1)},new FileEntry[]{E("clip.mov",1)},MatchKey.WithoutExtension);Check(r.Count==1,"Sem extensão");
  r=CrossCheck.Compare(new FileEntry[]{E("clip.mxf",1)},new FileEntry[]{E("clip.mxf",2)},MatchKey.NameAndSize);Check(r.Count==2,"Nome + tamanho");
  r=CrossCheck.Compare(new FileEntry[]{E("clip.mxf",null)},new FileEntry[]{E("clip.mxf",null)},MatchKey.ExactName);Check(r[0].Group!="Em ambos, iguais","Desconhecido não é igual");
  r=CrossCheck.Compare(new FileEntry[]{E("clip.mxf",1),E("clip.mxf",1)},new FileEntry[]{E("clip.mxf",1)},MatchKey.ExactName);Check(r[0].Detail.IndexOf("ambígua")>=0,"Duplicidade");
  Check(Sources.ReadRow("\"a;b\";123;\"x\"\"y\"")[0]=="a;b","CSV separador");Check(Sources.ReadRow("\"a;b\";123;\"x\"\"y\"")[2]=="x\"y","CSV aspas");Check(Sources.Quote("=cmd").StartsWith("\"'"),"CSV fórmula");
  string folder=Path.Combine(Path.GetTempPath(),"airspeed-tests-"+Guid.NewGuid());Directory.CreateDirectory(folder);try{string local=Path.Combine(folder,"teste.mxf");File.WriteAllText(local,"abc");List<FileEntry> actual=Sources.Local(folder);Check(actual.Count==1&&actual[0].Size==3,"Fonte local real");r=CrossCheck.Compare(actual,Sources.Local(folder),MatchKey.ExactName);Check(r[0].Group=="Em ambos, iguais","Comparação pasta local");string csv=Path.Combine(folder,"result.csv");Sources.Export(csv,r);byte[] bytes=File.ReadAllBytes(csv);Check(bytes[0]==239&&bytes[1]==187&&bytes[2]==191,"CSV BOM");}finally{Directory.Delete(folder,true);}
  Console.WriteLine(count+" testes passaram");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
