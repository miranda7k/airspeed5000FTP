using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
namespace AirSpeed {
 public class FtpClient:IFtpClient,IMetadataProvider {
  readonly Profile profile;
  public FtpClient(Profile p){profile=p;}
  FtpWebRequest Request(string path,string method){
   UriBuilder u=new UriBuilder("ftp",profile.Host,profile.Port);u.Path=path;
   FtpWebRequest r=(FtpWebRequest)WebRequest.Create(u.Uri);r.Proxy=null;r.Method=method;r.Credentials=new NetworkCredential(profile.User,profile.Password);r.UsePassive=profile.Passive;r.UseBinary=true;r.KeepAlive=false;r.Timeout=profile.Timeout;r.ReadWriteTimeout=profile.Timeout;return r;
  }
  List<FileEntry> RawList(string path){List<FileEntry> result=new List<FileEntry>();
   using(FtpWebResponse response=(FtpWebResponse)Request(path,WebRequestMethods.Ftp.ListDirectoryDetails).GetResponse())
   using(StreamReader reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
    string line;while((line=reader.ReadLine())!=null){FileEntry e=ListingParser.Parse(line);if(e==null)continue;e.Path=path.TrimEnd('/')+"/"+e.Name;result.Add(e);}
   }
   return result;
  }
  public List<FileEntry> List(string path){List<FileEntry> result=RawList(path);foreach(FileEntry e in result)if(!e.Directory)Enrich(e);return result;}
  public void Enrich(FileEntry e){
   try{e.Size=Size(e.Path);}catch(WebException ex){if(!Unsupported(ex))throw;}
   try{using(FtpWebResponse r=(FtpWebResponse)Request(e.Path,WebRequestMethods.Ftp.GetDateTimestamp).GetResponse())e.Modified=r.LastModified.ToUniversalTime();}catch(WebException ex){if(!Unsupported(ex))throw;}
  }
  static bool Unsupported(WebException ex){FtpWebResponse r=ex.Response as FtpWebResponse;if(r==null)return false;int code=(int)r.StatusCode;r.Close();return code==500||code==501||code==502||code==504||code==550;}
  public long Size(string path){try{using(FtpWebResponse r=(FtpWebResponse)Request(path,WebRequestMethods.Ftp.GetFileSize).GetResponse())return r.ContentLength;}catch(WebException ex){if(!Unsupported(ex))throw;int split=path.LastIndexOf('/');string parent=split<=0?"/":path.Substring(0,split);string name=path.Substring(split+1);foreach(FileEntry e in RawList(parent))if(e.Name==name&&e.Size.HasValue)return e.Size.Value;throw new IOException("SIZE indisponível e tamanho ausente em LIST");}}
  static void Copy(Stream input,Stream output,long offset,long total,TransferControl c){byte[] buffer=new byte[256*1024];long done=offset;int n;while(true){c.Check();n=input.Read(buffer,0,buffer.Length);if(n==0)break;output.Write(buffer,0,n);done+=n;if(c.Progress!=null)c.Progress(done,total);}c.Check();}
  public void Download(string remote,string local,long offset,TransferControl c){
   FtpWebRequest request=Request(remote,WebRequestMethods.Ftp.DownloadFile);request.ContentOffset=offset;
   using(FtpWebResponse response=(FtpWebResponse)request.GetResponse())using(Stream input=response.GetResponseStream())using(FileStream output=new FileStream(local,offset==0?FileMode.CreateNew:FileMode.Open,FileAccess.Write)){
    if(output.Length!=offset)throw new IOException("Tamanho parcial mudou");output.Position=offset;Copy(input,output,offset,response.ContentLength<0?-1:offset+response.ContentLength,c);
   }
  }
  public void Upload(string local,string remote,TransferControl c){
   FtpWebRequest request=Request(remote,WebRequestMethods.Ftp.UploadFile);FileInfo file=new FileInfo(local);request.ContentLength=file.Length;
   using(Stream input=File.OpenRead(local))using(Stream output=request.GetRequestStream())Copy(input,output,0,file.Length,c);
   using(FtpWebResponse response=(FtpWebResponse)request.GetResponse()){}
  }
 }
 public class SimulatedClient:IFtpClient {
  public List<FileEntry> List(string path){List<FileEntry> list=new List<FileEntry>();for(int i=1;i<=3;i++)list.Add(new FileEntry{Name="DEMO_"+i+".mxf",Path=path+"/DEMO_"+i+".mxf",Size=1024*i,Modified=new DateTime(2026,1,i,12,0,0,DateTimeKind.Utc)});return list;}
  public long Size(string path){throw new NotSupportedException("Simulação não transfere mídia real");}
  public void Download(string a,string b,long o,TransferControl c){throw new NotSupportedException("Simulação apenas de inventário");}
  public void Upload(string a,string b,TransferControl c){throw new NotSupportedException("Simulação apenas de inventário");}
 }
}
