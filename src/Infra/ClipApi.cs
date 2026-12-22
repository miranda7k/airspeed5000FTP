using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
namespace AirSpeed {
 public static class PublicationCheck {
  public static HashSet<string> Find(Profile server,string videoId,TransferControl token,DateTime deadline){
   HashSet<string> matches=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   using(ClipApi api=new ClipApi(server)){
    api.Deadline=deadline;
    token.Check();api.Connect();
    List<string> ids=ClipXml.CollectIds(delegate(bool reset,int count){token.Check();return api.List(reset,count);});
    foreach(string id in ids){
     token.Check();
     ClipData data=api.Get(id);
     if(String.Equals(data.Get("ID"),videoId,StringComparison.OrdinalIgnoreCase))matches.Add(id);
    }
   }
   return matches;
  }
  public static string Wait(Profile server,RenderJob job,HashSet<string> before,TransferControl token){
   DateTime end=DateTime.UtcNow.AddSeconds(job.Profile.TimeoutSeconds);
   string detail="";
   while(DateTime.UtcNow<end){
    try{
     HashSet<string> ids=Find(server,job.VideoId,token,end);
     ids.ExceptWith(before);
     if(ids.Count>0)return "Novo Video ID localizado: "+job.VideoId+" • "+String.Join(", ",ids);
     detail="";
    }catch(OperationCanceledException){throw;}
    catch(Exception ex){detail=ex.Message;}
    DateTime retry=DateTime.UtcNow.AddSeconds(job.Profile.RetrySeconds);
    while(DateTime.UtcNow<retry&&DateTime.UtcNow<end){token.Check();System.Threading.Thread.Sleep(100);}
   }
   throw new TimeoutException("FTP concluído. Novo clipe com Video ID "+job.VideoId+" não confirmado. Confira no AirSpeed antes de repetir. "+detail);
  }
 }
 public class ClipPage { public int Count; public int? Total; public List<string> Ids=new List<string>(); }
 public class ClipListReadException:IOException {public readonly List<string> Ids;public ClipListReadException(List<string> ids,Exception cause):base(cause.Message,cause){Ids=new List<string>(ids);}}
 public class ApiException:IOException {public int Number;public ApiException(string message,int number):base(message){Number=number;}}
 public static class ClipXml {
  public static string Envelope(string command){return "<?xml version=\"1.0\" encoding=\"utf-8\"?><AMS>"+command+"</AMS>";}
  public static string DataCommand(string id,bool paths,bool gmt){return "<DatabaseControl><GetClipData ID=\""+System.Security.SecurityElement.Escape(id)+"\" GetPaths=\""+(paths?"true":"false")+"\" GMT=\""+(gmt?"true":"false")+"\" /></DatabaseControl>";}
  public static XmlDocument Parse(string xml){
   xml=Regex.Replace(xml,"<\\?xml[^>]*\\?>","").Trim('\0',' ','\r','\n');XmlReaderSettings settings=new XmlReaderSettings();settings.DtdProcessing=DtdProcessing.Prohibit;settings.XmlResolver=null;
   XmlDocument doc=new XmlDocument();doc.XmlResolver=null;using(XmlReader reader=XmlReader.Create(new StringReader("<Envelope>"+xml+"</Envelope>"),settings))doc.Load(reader);
   XmlElement reply=doc.SelectSingleNode("//*[local-name()='Reply']") as XmlElement;
   if(reply!=null&&reply.GetAttribute("Status")!="OK"){int n;int.TryParse(reply.GetAttribute("ErrNum"),out n);throw new ApiException(reply.GetAttribute("Status")+": "+reply.GetAttribute("Msg"),n);}return doc;
  }
  public static string Shape(XmlDocument doc){StringBuilder text=new StringBuilder();int count=0;foreach(XmlNode node in doc.SelectNodes("//*")){if(node.Name=="Envelope")continue;if(count++==10||text.Length>=500){text.Append(" …");break;}if(text.Length>0)text.Append(" > ");text.Append(node.Name.Length>64?node.Name.Substring(0,64):node.Name);int attributes=0;foreach(XmlAttribute attribute in node.Attributes){if(attributes++==6){text.Append(" @…");break;}text.Append(" @");text.Append(attribute.Name.Length>64?attribute.Name.Substring(0,64):attribute.Name);}}return text.ToString();}
  static int? Number(XmlElement scope,string name){
   string value=null;if(scope.HasAttribute(name))value=scope.GetAttribute(name);else{XmlNode node=scope.SelectSingleNode("./*[local-name()='"+name+"']");if(node!=null)value=node.InnerText;}
   if(value==null)return null;int count;if(!int.TryParse(value.Trim(),out count)||count<0)throw new FormatException(name+" inválido na resposta API");return count;
  }
  public static ClipPage Page(XmlDocument doc){
   ClipPage page=new ClipPage();XmlElement list=doc.SelectSingleNode("//*[local-name()='ClipList']") as XmlElement;
   if(list==null)list=doc.SelectSingleNode("//*[local-name()='GetClipList']") as XmlElement;
   if(list==null)list=doc.SelectSingleNode("//*[local-name()='ClipInfo']") as XmlElement;
   if(list==null)throw new FormatException("Resposta sem ClipList/GetClipList/ClipInfo; estrutura recebida (sem valores): "+Shape(doc));
   HashSet<string> ids=new HashSet<string>(StringComparer.Ordinal);
   foreach(XmlNode node in list.SelectNodes(".//*[local-name()='Clip']")){string id=((XmlElement)node).GetAttribute("ID");if(String.IsNullOrWhiteSpace(id)||!ids.Add(id))throw new FormatException("ID vazio ou repetido na página API");page.Ids.Add(id);}
   XmlElement parent=list.ParentNode as XmlElement;int? count=Number(list,"NumClips"),total=Number(list,"TotalClips");
   if(parent!=null){if(!count.HasValue)count=Number(parent,"NumClips");if(!total.HasValue)total=Number(parent,"TotalClips");}
   if(count.HasValue&&count.Value!=page.Ids.Count)throw new FormatException("NumClips="+count.Value+" diverge dos "+page.Ids.Count+" IDs recebidos; estrutura (sem valores): "+Shape(doc));
   if(total.HasValue&&total.Value<page.Ids.Count)throw new FormatException("TotalClips="+total.Value+" menor que os "+page.Ids.Count+" IDs da página");page.Count=page.Ids.Count;page.Total=total;return page;
  }
  public static ClipData Data(XmlDocument doc,string requested){XmlElement node=doc.SelectSingleNode("//*[local-name()='ClipData']") as XmlElement;if(node==null)throw new FormatException("Resposta sem ClipData");ClipData clip=new ClipData();clip.Id=requested;foreach(XmlAttribute a in node.Attributes)clip.Fields[a.Name]=a.Value;
   foreach(XmlNode child in node.ChildNodes){if(child.NodeType!=XmlNodeType.Element)continue;clip.Fields[child.Name]=child.InnerText;foreach(XmlAttribute a in child.Attributes)clip.Fields[child.Name+"."+a.Name]=a.Value;}
   XmlElement paths=doc.SelectSingleNode("//*[local-name()='Paths']") as XmlElement;if(paths!=null)foreach(XmlAttribute a in paths.Attributes)clip.Fields["Paths."+a.Name]=a.Value;return clip;
  }
  public static List<string> CollectIds(Func<bool,int,ClipPage> fetch){List<string> ids=new List<string>();try{Walk(fetch,ids.Add);}catch(OperationCanceledException){throw;}catch(Exception ex){if(!(ex is IOException)&&!(ex is FormatException)&&!(ex is XmlException)&&!(ex is SocketException))throw;throw new ClipListReadException(ids,ex);}return ids;}
  public static void Walk(Func<bool,int,ClipPage> fetch,Action<string> visit){
   bool reset=true;int? total=null;HashSet<string> seen=new HashSet<string>();
   for(int index=0;index<10000;index++){
    ClipPage page=fetch(reset,50);reset=false;if(page.Count!=page.Ids.Count||page.Count>10000||page.Count<0)throw new FormatException("Página API inconsistente");
    if(page.Total.HasValue){if(page.Total.Value<page.Count)throw new FormatException("TotalClips inválido");total=Math.Max(total??0,page.Total.Value);}
    foreach(string id in page.Ids){if(String.IsNullOrWhiteSpace(id)||!seen.Add(id))throw new FormatException("API repetiu ID entre páginas; paginação interrompida");visit(id);}
    if(total.HasValue){if(seen.Count>total.Value)throw new FormatException("IDs recebidos excedem TotalClips");if(seen.Count==total.Value)return;if(page.Count==0)throw new FormatException("API encerrou a lista antes de TotalClips: "+seen.Count+" de "+total.Value);}
    else if(page.Count<50)return;
   }throw new IOException("Limite de paginação excedido");
  }

 }
 public static class ClipLoader {
  public static void Load(IEnumerable<FileEntry> files,Func<string,ClipData> get,Func<List<string>> list,Action<ClipData> loaded,Action<string> warning,Action check){
   HashSet<string> visited=new HashSet<string>(StringComparer.Ordinal);
   Action<string> read=delegate(string id){check();if(!visited.Add(id))return;try{loaded(get(id));}catch(ApiException ex){warning("GetClipData "+id+": "+ex.Message);}catch(FormatException ex){warning("GetClipData "+id+": "+ex.Message);}catch(XmlException){warning("GetClipData "+id+": XML inválido; demais clipes continuam sendo consultados.");}};
   // FTP supplies the internal ID directly (for example 0_162.mxf).
   // Successful direct lookups must survive missing or incompatible GetClipList.
   foreach(string id in ClipLookup.DirectIds(files))read(id);
   List<string> remaining;
   try{check();remaining=list();}catch(OperationCanceledException){throw;}catch(Exception ex){ClipListReadException partial=ex as ClipListReadException;warning("GetClipList indisponível: "+ex.Message+". Nomes consultados diretamente foram preservados; inventário da API pode estar incompleto."+(partial!=null&&partial.Ids.Count>0?" "+partial.Ids.Count+" IDs das páginas recebidas serão consultados.":""));if(partial==null||partial.Ids.Count==0)return;remaining=partial.Ids;}
   foreach(string id in remaining)read(id);
  }
 }
 public sealed class ClipApi:IDisposable {
  TcpClient client;NetworkStream stream;readonly Profile profile;
  public DateTime Deadline=DateTime.MaxValue;
  int Remaining(){
   if(Deadline==DateTime.MaxValue)return profile.Timeout;
   double ms=(Deadline-DateTime.UtcNow).TotalMilliseconds;
   if(ms<=0)throw new TimeoutException("Tempo limite da conferência API.");
   return (int)Math.Max(1,Math.Min(profile.Timeout,ms));
  }
  public ClipApi(Profile p){profile=p;}
  public int Connect(){List<int> ports=new List<int>();ports.Add(profile.ApiPort);for(int p=59451;p<=59456;p++)if(!ports.Contains(p))ports.Add(p);Exception last=null;
   foreach(int port in ports){try{Close();client=new TcpClient();IAsyncResult pending=client.BeginConnect(profile.Host,port,null,null);try{if(!pending.AsyncWaitHandle.WaitOne(Math.Min(Remaining(),3000)))throw new IOException("Timeout da API");client.EndConnect(pending);}finally{pending.AsyncWaitHandle.Close();}stream=client.GetStream();stream.ReadTimeout=profile.Timeout;stream.WriteTimeout=profile.Timeout;Command("<Configuration><Initialize /></Configuration>");return port;}catch(Exception ex){if(!(ex is IOException)&&!(ex is SocketException))throw;last=ex;}}
   Close();throw new IOException("API indisponível nas portas configuradas e 59451–59456",last);
  }
  XmlDocument Command(string inner){for(int retry=0;;retry++){try{
   byte[] bytes=Encoding.UTF8.GetBytes(ClipXml.Envelope(inner));stream.WriteTimeout=Remaining();stream.Write(bytes,0,bytes.Length);stream.Flush();
   using(MemoryStream buffer=new MemoryStream()){byte[] block=new byte[8192];while(buffer.Length<4*1024*1024){stream.ReadTimeout=Remaining();int n=stream.Read(block,0,block.Length);if(n==0)throw new IOException("API fechou a conexão");buffer.Write(block,0,n);string text=Encoding.UTF8.GetString(buffer.ToArray());if(text.IndexOf("</AMS>",StringComparison.Ordinal)>=0)return ClipXml.Parse(text);}throw new IOException("Resposta API excede 4 MiB");}
  }catch(ApiException ex){if(ex.Number!=4||retry>=3)throw;Thread.Sleep(200*(retry+1));}}}
  public ClipPage List(bool reset,int count){return ClipXml.Page(Command("<DatabaseControl><GetClipList ResetList=\""+(reset?"true":"false")+"\" NumClips=\""+count+"\" /></DatabaseControl>"));}
  ClipData GetOnce(string id){return ClipXml.Data(Command(ClipXml.DataCommand(id,profile.GetPaths,profile.Gmt)),id);}
  public ClipData Get(string id){try{return GetOnce(id);}catch(ApiException){throw;}catch(IOException){Connect();return GetOnce(id);}}
  // Status queries: unlike GetClipData, these do not clear the server's change list.
  static string Id(string id){return System.Security.SecurityElement.Escape(id);}
  static string Text(XmlDocument doc,string name){XmlNode n=doc.SelectSingleNode("//*[local-name()='"+name+"']");return n==null?"":n.InnerText.Trim();}
  T Retry<T>(Func<T> ask){try{return ask();}catch(ApiException){throw;}catch(IOException){Connect();return ask();}}
  public InterplayStatus Status(string id){return Retry(delegate{
   InterplayStatus s=new InterplayStatus();
   XmlDocument proxy=Command("<DatabaseControl><GetProxyStatus ID=\""+Id(id)+"\" /></DatabaseControl>");
   s.Proxy=Text(proxy,"ProxyStatus");s.ProxyPercent=Text(proxy,"PercentComplete");
   XmlDocument transfer=Command("<DatabaseControl><GetTransferStatus ID=\""+Id(id)+"\" /></DatabaseControl>");
   s.Transfer=Text(transfer,"TransferStatus");
   XmlElement info=transfer.SelectSingleNode("//*[local-name()='TransferInfo']") as XmlElement;
   // A playback transfer (Interplay to AirSpeed) says nothing about the check-in.
   if(info!=null&&!info.GetAttribute("TransferType").Equals("Playback",StringComparison.OrdinalIgnoreCase)){int n;s.State=info.GetAttribute("State");s.Error=info.GetAttribute("ErrorMessage");if(int.TryParse(info.GetAttribute("PercentDone").Trim().TrimEnd('%'),out n))s.Percent=n;}
   return s;
  });}
  // Both commands change the server, so they are never repeated after a dropped connection.
  public void CreateProxy(string id){Command("<DatabaseControl><CreateProxy ID=\""+Id(id)+"\" /></DatabaseControl>");}
  public void TransferToInterplay(string id){Command("<DatabaseControl><Transfer ID=\""+Id(id)+"\" /></DatabaseControl>");}
  // "Standalone", "Team" or "Interplay"; empty when the server does not say.
  public string SystemMode(){return Retry(delegate{return Text(Command("<Configuration><GetConfigInfo/></Configuration>"),"SystemMode");});}
  void Close(){if(stream!=null)stream.Dispose();if(client!=null)client.Close();stream=null;client=null;}
  public void Dispose(){Close();}
 }
 public static class TransferSlots {
  static readonly Semaphore Slots=new Semaphore(4,4);
  public static bool TryAcquire(){return Slots.WaitOne(0);}
  public static void Release(){Slots.Release();}
  public static void Run(TransferControl control,Action action){while(!Slots.WaitOne(100))control.Check();try{control.Check();action();}finally{Slots.Release();}}
 }
}
