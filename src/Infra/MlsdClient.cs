using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
namespace AirSpeed {
 // MLSD is unavailable through FtpWebRequest's public API. Only this listing
 // uses the BCL control/data sockets; transfers continue through FtpWebRequest.
 public static class MlsdClient {
  static TcpClient Connect(string host,int port,int timeout){TcpClient c=new TcpClient();try{IAsyncResult r=c.BeginConnect(host,port,null,null);try{if(!r.AsyncWaitHandle.WaitOne(timeout))throw new IOException("Timeout FTP");c.EndConnect(r);}finally{r.AsyncWaitHandle.Close();}c.ReceiveTimeout=timeout;c.SendTimeout=timeout;return c;}catch{c.Close();throw;}}
  static string Reply(StreamReader reader){string first=reader.ReadLine();if(first==null||first.Length<3)throw new IOException("Resposta FTP incompleta");int code;if(!int.TryParse(first.Substring(0,3),out code))throw new IOException("Resposta FTP inválida");if(first.Length>3&&first[3]=='-'){for(int i=0;i<1000;i++){string next=reader.ReadLine();if(next==null)throw new IOException("FTP desconectou");if(next.StartsWith(first.Substring(0,3)+" ",StringComparison.Ordinal))return next;}throw new IOException("Resposta FTP longa demais");}return first;}
  static int Code(string reply){return int.Parse(reply.Substring(0,3));}
  static string Command(StreamWriter writer,StreamReader reader,string text){writer.WriteLine(text);writer.Flush();return Reply(reader);}
  static void Expect(string reply,int code,string stage){if(Code(reply)!=code)throw new FtpReplyException(stage,Code(reply));}
  public static List<FileEntry> TryList(Profile profile,string path){
   string password=profile.Password;foreach(string value in new string[]{profile.User,password,path})if(value.IndexOfAny(new char[]{'\r','\n','\0'})>=0)throw new ArgumentException("Comando FTP com caracteres inválidos");
   using(TcpClient control=Connect(profile.Host,profile.Port,profile.Timeout))using(NetworkStream stream=control.GetStream())using(StreamReader reader=new StreamReader(stream,Encoding.UTF8))using(StreamWriter writer=new StreamWriter(stream,new UTF8Encoding(false))){writer.NewLine="\r\n";string welcome=Reply(reader);if(Code(welcome)==120)welcome=Reply(reader);Expect(welcome,220,"boas-vindas");string reply=Command(writer,reader,"USER "+(String.IsNullOrEmpty(profile.User)?"anonymous":profile.User));if(Code(reply)==331)reply=Command(writer,reader,"PASS "+password);Expect(reply,230,"login USER/PASS");
    TcpClient data=null;TcpListener listener=null;
    try{if(profile.Passive){reply=Command(writer,reader,"EPSV");int port;if(Code(reply)==229){Match m=Regex.Match(reply,@"\(([!-~])\1\1([0-9]+)\1\)");if(!m.Success)throw new IOException("EPSV inválido");port=int.Parse(m.Groups[2].Value);}else{if(Code(reply)!=500&&Code(reply)!=501&&Code(reply)!=502&&Code(reply)!=504&&Code(reply)!=522)throw new FtpReplyException("EPSV",Code(reply));reply=Command(writer,reader,"PASV");Expect(reply,227,"PASV");Match m=Regex.Match(reply,@"\((\d+),(\d+),(\d+),(\d+),(\d+),(\d+)\)");if(!m.Success)throw new IOException("PASV inválido");port=int.Parse(m.Groups[5].Value)*256+int.Parse(m.Groups[6].Value);}if(port<1||port>65535)throw new IOException("Porta de dados inválida");data=Connect(profile.Host,port,profile.Timeout);
     }else{IPAddress address=((IPEndPoint)control.Client.LocalEndPoint).Address;if(address.AddressFamily!=AddressFamily.InterNetwork)return null;listener=new TcpListener(address,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;reply=Command(writer,reader,"PORT "+address.ToString().Replace('.',',')+","+(port/256)+","+(port%256));Expect(reply,200,"PORT");}
     reply=Command(writer,reader,"MLSD "+path);int code=Code(reply);if(code==500||code==501||code==502||code==504)return null;if(code!=125&&code!=150)throw new FtpReplyException("MLSD",code);
     if(listener!=null){IAsyncResult pending=listener.BeginAcceptTcpClient(null,null);try{if(!pending.AsyncWaitHandle.WaitOne(profile.Timeout))throw new IOException("Timeout FTP ativo");data=listener.EndAcceptTcpClient(pending);}finally{pending.AsyncWaitHandle.Close();}data.ReceiveTimeout=profile.Timeout;}
     List<FileEntry> result=new List<FileEntry>();using(StreamReader list=new StreamReader(data.GetStream(),Encoding.UTF8)){string line;while((line=list.ReadLine())!=null){FileEntry entry=ListingParser.Parse(line);if(entry!=null){entry.Path=path.TrimEnd('/')+"/"+entry.Name;result.Add(entry);}}}string completion=Reply(reader);if(Code(completion)!=226&&Code(completion)!=250)throw new FtpReplyException("fim MLSD",Code(completion));return result;
    }finally{if(data!=null)data.Close();if(listener!=null)listener.Stop();}
   }
  }
 }
}
