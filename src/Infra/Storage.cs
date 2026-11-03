using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;
namespace AirSpeed {
 public class Profile {
  public string Name="Novo";public string Host="";public int Port=21;public string User="";public bool Passive=true;public int Timeout=30000;public string ProtectedPassword="";
  [XmlIgnore]public string Password {get{return String.IsNullOrEmpty(ProtectedPassword)?"":Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword),null,DataProtectionScope.CurrentUser));}set{ProtectedPassword=String.IsNullOrEmpty(value)?"":Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));}}
  public override string ToString(){return Name;}
 }
 public class Settings {
  public bool ReadOnly=true;public List<Profile> Profiles=new List<Profile>();
  public static string Location {get{return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirSpeedFTP","profiles.xml");}}
  public static Settings Load(){if(!File.Exists(Location))return new Settings();using(Stream s=File.OpenRead(Location))return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(s);}
  public void Save(){System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Location));string tmp=Location+".tmp";using(Stream s=File.Create(tmp))new XmlSerializer(typeof(Settings)).Serialize(s,this);if(File.Exists(Location))File.Replace(tmp,Location,null);else File.Move(tmp,Location);}
 }
 public static class Sources {
  public static List<FileEntry> Local(string path){List<FileEntry> list=new List<FileEntry>();foreach(string f in Directory.GetFiles(path)){FileInfo i=new FileInfo(f);list.Add(new FileEntry{Name=i.Name,Path=i.FullName,Size=i.Length,Modified=i.LastWriteTimeUtc});}return list;}
  public static List<FileEntry> Csv(string file){List<FileEntry> list=new List<FileEntry>();using(StreamReader reader=new StreamReader(file,Encoding.UTF8,true)){string line=reader.ReadLine();if(line!="Nome;Tamanho;DataUTC")throw new FormatException("Cabeçalho esperado: Nome;Tamanho;DataUTC");while((line=reader.ReadLine())!=null){List<string> fields=ReadRow(line);if(fields.Count!=3)throw new FormatException("CSV deve ter três colunas");long n;DateTime d;FileEntry e=new FileEntry{Name=fields[0]};if(fields[1]!=""){if(!long.TryParse(fields[1],out n)||n<0)throw new FormatException("Tamanho inválido");e.Size=n;}if(fields[2]!=""){if(!DateTime.TryParse(fields[2],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out d)||d.Kind!=DateTimeKind.Utc)throw new FormatException("Use data ISO 8601 UTC com Z");e.Modified=d;}list.Add(e);}}return list;}
  public static List<string> ReadRow(string line){List<string> fields=new List<string>();StringBuilder b=new StringBuilder();bool quoted=false;for(int i=0;i<line.Length;i++){char c=line[i];if(c=='"'){if(quoted&&i+1<line.Length&&line[i+1]=='"'){b.Append('"');i++;}else quoted=!quoted;}else if(c==';'&&!quoted){fields.Add(b.ToString());b.Length=0;}else b.Append(c);}if(quoted)throw new FormatException("CSV multilinha não suportado");fields.Add(b.ToString());return fields;}
  public static string Quote(string value){value=value??"";if(value.Length>0&&"=+-@".IndexOf(value[0])>=0)value="'"+value;return "\""+value.Replace("\"","\"\"")+"\"";}
  public static void Export(string path,IEnumerable<Comparison> rows){using(StreamWriter w=new StreamWriter(path,false,new UTF8Encoding(true))){w.WriteLine("Nome;Grupo;TamanhoAirSpeed;TamanhoOutraFonte;Detalhe");foreach(Comparison r in rows)w.WriteLine(Quote(r.Name)+";"+Quote(r.Group)+";"+r.AirSpeedSize+";"+r.OtherSize+";"+Quote(r.Detail));}}
 }
 public static class Log {
  static readonly object Gate=new object();public static event Action<string> Written;
  public static void Write(string message){string line=DateTime.Now.ToString("s")+" "+message;lock(Gate){try{File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"airspeed-"+DateTime.Now.ToString("yyyy-MM-dd")+".log"),line+Environment.NewLine,Encoding.UTF8);}catch(IOException){line+=" [não foi possível gravar log]";}catch(UnauthorizedAccessException){line+=" [pasta sem permissão para log]";}}if(Written!=null)Written(line);}
 }
}
