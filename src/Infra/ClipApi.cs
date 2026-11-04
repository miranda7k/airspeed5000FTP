using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
namespace AirSpeed {
 public class ClipPage { public int Count; public List<string> Ids=new List<string>(); }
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
  public static ClipPage Page(XmlDocument doc){ClipPage page=new ClipPage();XmlElement list=doc.SelectSingleNode("//*[local-name()='ClipList']") as XmlElement;if(list==null)list=doc.SelectSingleNode("//*[local-name()='GetClipList']") as XmlElement;if(list==null)throw new FormatException("Resposta sem ClipList/GetClipList; estrutura recebida (sem valores): "+Shape(doc));
   foreach(XmlNode node in list.SelectNodes(".//*[@ID]")){string id=((XmlElement)node).GetAttribute("ID");if(String.IsNullOrWhiteSpace(id)||page.Ids.Contains(id))throw new FormatException("ID vazio ou repetido na página API");page.Ids.Add(id);}
   int count;if(!int.TryParse(list.GetAttribute("NumClips"),out count))count=page.Ids.Count;if(count<0||count!=page.Ids.Count)throw new FormatException("NumClips diverge dos IDs recebidos; estrutura (sem valores): "+Shape(doc));page.Count=count;return page;
  }
  public static ClipData Data(XmlDocument doc,string requested){XmlElement node=doc.SelectSingleNode("//*[local-name()='ClipData']") as XmlElement;if(node==null)throw new FormatException("Resposta sem ClipData");ClipData clip=new ClipData();clip.Id=requested;foreach(XmlAttribute a in node.Attributes)clip.Fields[a.Name]=a.Value;
   foreach(XmlNode child in node.ChildNodes){if(child.NodeType!=XmlNodeType.Element)continue;clip.Fields[child.Name]=child.InnerText;foreach(XmlAttribute a in child.Attributes)clip.Fields[child.Name+"."+a.Name]=a.Value;}
   XmlElement paths=doc.SelectSingleNode("//*[local-name()='Paths']") as XmlElement;if(paths!=null)foreach(XmlAttribute a in paths.Attributes)clip.Fields["Paths."+a.Name]=a.Value;return clip;
  }
  public static List<string> CollectIds(Func<bool,int,ClipPage> fetch){List<string> ids=new List<string>();Walk(fetch,ids.Add);return ids;}
  public static void Walk(Func<bool,int,ClipPage> fetch,Action<string> visit){bool reset=true;HashSet<string> seen=new HashSet<string>();for(int page=0;page<10000;page++){ClipPage p=fetch(reset,50);if(p.Count!=p.Ids.Count||p.Count>50||p.Count<0)throw new FormatException("Página API inconsistente");reset=false;foreach(string id in p.Ids){if(!seen.Add(id))throw new FormatException("API repetiu ID entre páginas; paginação interrompida");visit(id);}if(p.Count<50)return;}throw new IOException("Limite de paginação excedido");}
 }
 public static class ClipLoader {
  public static void Load(IEnumerable<FileEntry> files,Func<string,ClipData> get,Func<List<string>> list,Action<ClipData> loaded,Action<string> warning,Action check){
   HashSet<string> visited=new HashSet<string>(StringComparer.Ordinal);
   Action<string> read=delegate(string id){check();if(!visited.Add(id))return;try{loaded(get(id));}catch(ApiException ex){warning("GetClipData "+id+": "+ex.Message);}};
   // FTP supplies the internal ID directly (for example 0_162.mxf).
   // Successful direct lookups must survive missing or incompatible GetClipList.
   foreach(string id in ClipLookup.DirectIds(files))read(id);
   List<string> remaining;
   try{check();remaining=list();}catch(OperationCanceledException){throw;}catch(Exception ex){warning("GetClipList indisponível: "+ex.Message+". Nomes consultados diretamente foram preservados; visão Só na API pode estar incompleta.");return;}
   foreach(string id in remaining)read(id);
  }
 }
 public sealed class ClipApi:IDisposable {
  TcpClient client;NetworkStream stream;readonly Profile profile;
  public ClipApi(Profile p){profile=p;}
  public int Connect(){List<int> ports=new List<int>();ports.Add(profile.ApiPort);for(int p=59451;p<=59456;p++)if(!ports.Contains(p))ports.Add(p);Exception last=null;
   foreach(int port in ports){try{Close();client=new TcpClient();IAsyncResult pending=client.BeginConnect(profile.Host,port,null,null);try{if(!pending.AsyncWaitHandle.WaitOne(Math.Min(profile.Timeout,3000)))throw new IOException("Timeout da API");client.EndConnect(pending);}finally{pending.AsyncWaitHandle.Close();}stream=client.GetStream();stream.ReadTimeout=profile.Timeout;stream.WriteTimeout=profile.Timeout;Command("<Configuration><Initialize /></Configuration>");return port;}catch(Exception ex){if(!(ex is IOException)&&!(ex is SocketException))throw;last=ex;}}
   Close();throw new IOException("API indisponível nas portas configuradas e 59451–59456",last);
  }
  XmlDocument Command(string inner){for(int retry=0;;retry++){try{
   byte[] bytes=Encoding.UTF8.GetBytes(ClipXml.Envelope(inner));stream.Write(bytes,0,bytes.Length);stream.Flush();
   using(MemoryStream buffer=new MemoryStream()){byte[] block=new byte[8192];while(buffer.Length<4*1024*1024){int n=stream.Read(block,0,block.Length);if(n==0)throw new IOException("API fechou a conexão");buffer.Write(block,0,n);string text=Encoding.UTF8.GetString(buffer.ToArray());if(text.IndexOf("</AMS>",StringComparison.Ordinal)>=0)return ClipXml.Parse(text);}throw new IOException("Resposta API excede 4 MiB");}
  }catch(ApiException ex){if(ex.Number!=4||retry>=3)throw;Thread.Sleep(200*(retry+1));}}}
  public ClipPage List(bool reset,int count){return ClipXml.Page(Command("<DatabaseControl><GetClipList ResetList=\""+(reset?"true":"false")+"\" NumClips=\""+count+"\" /></DatabaseControl>"));}
  ClipData GetOnce(string id){return ClipXml.Data(Command(ClipXml.DataCommand(id,profile.GetPaths,profile.Gmt)),id);}
  public ClipData Get(string id){try{return GetOnce(id);}catch(ApiException){throw;}catch(IOException){Connect();return GetOnce(id);}}
  void Close(){if(stream!=null)stream.Dispose();if(client!=null)client.Close();stream=null;client=null;}
  public void Dispose(){Close();}
 }
 public static class TransferSlots {
  static readonly Semaphore Slots=new Semaphore(4,4);
  public static void Run(TransferControl control,Action action){while(!Slots.WaitOne(100))control.Check();try{control.Check();action();}finally{Slots.Release();}}
 }
}
