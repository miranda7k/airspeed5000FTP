using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
namespace AirSpeed {
 // FTP names may alias internal clip IDs. Serialize opposite directions per host.
 public static class FtpDirections {
  static readonly Dictionary<string,int> counts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  public static bool Enter(string host,bool upload){
   lock(counts){
    int n;counts.TryGetValue(host,out n);
    if(upload?n<0:n>0)return false;
    counts[host]=n+(upload?1:-1);return true;
   }
  }
  public static void Leave(string host,bool upload){
   lock(counts){counts[host]+=upload?-1:1;}
  }
 }
 public class FtpClient:IFtpClient,IMetadataProvider {
  readonly Profile profile;
  public FtpClient(Profile p){profile=p;}
  FtpWebRequest Request(string path,string method){
   UriBuilder u=new UriBuilder("ftp",profile.Host,profile.Port);u.Path=path;
   FtpWebRequest r=(FtpWebRequest)WebRequest.Create(u.Uri);r.Proxy=null;r.Method=method;r.ConnectionGroupName="AirSpeed-"+Guid.NewGuid().ToString("N");r.Credentials=new NetworkCredential(String.IsNullOrEmpty(profile.User)?"anonymous":profile.User,profile.Password);r.UsePassive=profile.Passive;r.UseBinary=true;r.KeepAlive=false;r.Timeout=profile.Timeout;r.ReadWriteTimeout=profile.Timeout;return r;
  }
  T Run<T>(string path,string method,Func<FtpWebRequest,T> action){FtpWebRequest request=Request(path,method);try{return action(request);}finally{request.ServicePoint.CloseConnectionGroup(request.ConnectionGroupName);}}
  T Read<T>(string path,string method,Func<FtpWebRequest,T> action){try{return Run(path,method,action);}catch(Exception ex){if(!FtpDiagnostics.Protocol(ex))throw;Log.Write("["+profile.Name+"] FTP "+method+": resposta de protocolo inválida; repetindo apenas a consulta em uma conexão nova.");return Run(path,method,action);}}
  List<FileEntry> RawList(string path){return Read(path,WebRequestMethods.Ftp.ListDirectoryDetails,delegate(FtpWebRequest request){List<FileEntry> result=new List<FileEntry>();
   using(FtpWebResponse response=(FtpWebResponse)request.GetResponse())using(StreamReader reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
    string line;while((line=reader.ReadLine())!=null){FileEntry e=ListingParser.Parse(line);if(e==null)continue;e.Path=path.TrimEnd('/')+"/"+e.Name;result.Add(e);}
   }return result;});
  }
  public List<FileEntry> List(string path){
   string endpoint=profile.Host.ToLowerInvariant()+"|"+profile.Port+"|"+profile.User+"|"+profile.Passive;
   if(profile.ListFallbackEndpoint==endpoint)return RawList(path);
   try{List<FileEntry> result=MlsdClient.TryList(profile,path);if(result!=null)return result;Log.Write("["+profile.Name+"] MLSD indisponível; usando LIST nesta sessão.");}
   catch(FtpWireException ex){Log.Write("["+profile.Name+"] "+ex.Message+"; tentando LIST em conexão nova, sem reaproveitar lista parcial.");}
   profile.ListFallbackEndpoint=endpoint;return RawList(path);
  }
  public void Enrich(FileEntry e){bool size=true,modified=true;Enrich(e,ref size,ref modified);}
  void Enrich(FileEntry e,ref bool size,ref bool modified){
   if(size&&!e.Size.HasValue)try{e.Size=Size(e.Path);}catch(WebException ex){if(!Unsupported(ex))throw;size=false;}
   if(modified&&!e.Modified.HasValue)try{e.Modified=Read(e.Path,WebRequestMethods.Ftp.GetDateTimestamp,delegate(FtpWebRequest request){using(FtpWebResponse r=(FtpWebResponse)request.GetResponse())return r.LastModified.ToUniversalTime();});}catch(WebException ex){if(!Unsupported(ex))throw;modified=false;}
  }
  static bool Unsupported(WebException ex){FtpWebResponse r=ex.Response as FtpWebResponse;if(r==null)return false;int code=(int)r.StatusCode;r.Close();return code==500||code==501||code==502||code==504||code==550;}
  public long Size(string path){try{return Read(path,WebRequestMethods.Ftp.GetFileSize,delegate(FtpWebRequest request){using(FtpWebResponse r=(FtpWebResponse)request.GetResponse())return r.ContentLength;});}catch(WebException ex){if(!Unsupported(ex))throw;int split=path.LastIndexOf('/');string parent=split<=0?"/":path.Substring(0,split);string name=path.Substring(split+1);foreach(FileEntry e in RawList(parent))if(e.Name==name&&e.Size.HasValue)return e.Size.Value;throw new IOException("SIZE indisponível e tamanho ausente em LIST");}}
  static void Copy(Stream input,Stream output,long offset,long total,TransferControl c){byte[] buffer=new byte[256*1024];long done=offset;if(c.Progress!=null)c.Progress(done,total);int n;while(true){c.Check();n=input.Read(buffer,0,buffer.Length);if(n==0)break;output.Write(buffer,0,n);done+=n;if(c.Progress!=null)c.Progress(done,total);}c.Check();if(c.Progress!=null)c.Progress(done,total);}
  public void Download(string remote,string local,long offset,TransferControl c){
   c.Check();if(offset<0)throw new ArgumentOutOfRangeException("offset");
   if(offset>0&&(!File.Exists(local)||new FileInfo(local).Length!=offset))throw new IOException("Tamanho parcial mudou");
   Run(remote,WebRequestMethods.Ftp.DownloadFile,delegate(FtpWebRequest request){request.ContentOffset=offset;
   c.WithAbort(request.Abort,delegate{
   using(FtpWebResponse response=(FtpWebResponse)request.GetResponse())using(Stream input=response.GetResponseStream())using(FileStream output=new FileStream(local,offset==0?FileMode.CreateNew:FileMode.Open,FileAccess.Write)){
    if(output.Length!=offset)throw new IOException("Tamanho parcial mudou");output.Position=offset;Copy(input,output,offset,response.ContentLength<0?-1:offset+response.ContentLength,c);
   }
   });return 0;});
  }
  // A preview intentionally ends RETR at the byte cap. It never publishes a full download.
  public long Preview(string remote,string local,long limit,TransferControl c){
   if(limit<1||limit>16*1024*1024)throw new ArgumentOutOfRangeException("limit");long copied=0;bool capped=false;
   Run(remote,WebRequestMethods.Ftp.DownloadFile,delegate(FtpWebRequest request){
    try{c.WithAbort(request.Abort,delegate{
     using(FileStream output=new FileStream(local,FileMode.CreateNew,FileAccess.Write))using(FtpWebResponse response=(FtpWebResponse)request.GetResponse())using(Stream input=response.GetResponseStream()){
      byte[] buffer=new byte[64*1024];while(copied<limit){c.Check();int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,limit-copied));if(n==0)break;output.Write(buffer,0,n);copied+=n;}c.Check();capped=copied==limit;if(capped)request.Abort();
     }
    });}catch(WebException){c.Check();if(!capped)throw;}catch(IOException){c.Check();if(!capped)throw;}return 0;
   });c.Check();return copied;
  }
  public void Upload(string local,string remote,TransferControl c){
   c.Check();Run(remote,WebRequestMethods.Ftp.UploadFile,delegate(FtpWebRequest request){FileInfo file=new FileInfo(local);request.ContentLength=file.Length;
   c.WithAbort(request.Abort,delegate{
   using(Stream input=File.OpenRead(local))using(Stream output=request.GetRequestStream())Copy(input,output,0,file.Length,c);
   using(FtpWebResponse response=(FtpWebResponse)request.GetResponse()){}
   });return 0;});
  }
 }
}
