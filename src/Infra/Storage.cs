using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;
namespace AirSpeed {
 public class Profile {
  public string Id=Guid.NewGuid().ToString("N");public List<DownloadRule> Rules=new List<DownloadRule>();public List<AutomationRecord> AutomationHistory=new List<AutomationRecord>();public bool AutomationEnabled=false;public int PollSeconds=30;public int ParallelTransfers=1;public string ThumbnailDecoder="";public bool RefreshEnabled=true;public int RefreshSeconds=30;
  public string Name="Novo";public string Host="";public int Port=21;public string User="";public bool Passive=true;public int Timeout=30000;public string ProtectedPassword="";
  public string FtpPath="/active/clips";public int ApiPort=59451;public bool Gmt=false;public bool GetPaths=true;public bool AutoConnect=false;public bool ReadOnly=true;public string UploadFolder="";
  // FTP folder of this AirSpeed set to auto-ingest into Interplay, and what the app may ask for if the folder does not do it alone.
  public string InterplayFolder="";public bool InterplayProxy=true,InterplayTransfer=true;
  [XmlIgnore]public string ListFallbackEndpoint="";
  [XmlIgnore]public string Password {get{return String.IsNullOrEmpty(ProtectedPassword)?"":Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword),null,DataProtectionScope.CurrentUser));}set{ProtectedPassword=String.IsNullOrEmpty(value)?"":Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));}}
  public override string ToString(){return Name;}
 }
 public class Settings {
  public bool ReadOnly=true;public List<Profile> Profiles=new List<Profile>();
  public static string Location {get{return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirSpeedFTP","profiles.xml");}}
  static Settings Read(string path){using(Stream s=File.OpenRead(path))return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(s);}
  // A damaged profiles.xml no longer stops the app: it is kept aside and the previous good copy is used.
  public static Settings Load(){
   if(!File.Exists(Location))return File.Exists(Location+".bak")?Read(Location+".bak"):new Settings();
   try{return Read(Location);}
   catch(InvalidOperationException e){
    string aside=Location+"."+DateTime.Now.ToString("yyyyMMddHHmmss")+".ilegivel";File.Copy(Location,aside);
    Log.Write("profiles.xml ilegível ("+e.Message+"). Cópia em "+aside);
    if(!File.Exists(Location+".bak"))throw new InvalidDataException("O arquivo de perfis está ilegível e não há cópia anterior. Uma cópia foi guardada em "+aside,e);
    return Read(Location+".bak");
   }
  }
  public void Save(){System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Location));string tmp=Location+".tmp";using(Stream s=File.Create(tmp))new XmlSerializer(typeof(Settings)).Serialize(s,this);if(File.Exists(Location))File.Replace(tmp,Location,Location+".bak");else File.Move(tmp,Location);}
 }
 public static class Log {
  static readonly object Gate=new object();public static event Action<string> Written;
  public static void Write(string message){string line=DateTime.Now.ToString("s")+" "+message;lock(Gate){try{File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"airspeed-"+DateTime.Now.ToString("yyyy-MM-dd")+".log"),line+Environment.NewLine,Encoding.UTF8);}catch(IOException){line+=" [não foi possível gravar log]";}catch(UnauthorizedAccessException){line+=" [pasta sem permissão para log]";}}if(Written!=null)Written(line);}
 }
}
