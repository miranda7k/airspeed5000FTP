using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
using MmIe.Core.Interplay;

namespace MmIe.Core.Ingest
{
    public sealed class GetLatestClient
    {
        readonly string host;readonly Credenciais credentials;
        public GetLatestClient(string host,Credenciais credentials){this.host=host;this.credentials=credentials;}
        public byte[] Download(string uri,CancellationToken ct)
        {
            InterplayUri.Parse(uri);XNamespace n=EnvelopeSoap.NsAssets;byte[] soap=Encoding.UTF8.GetBytes(EnvelopeSoap.Montar(EnvelopeSoap.NsAssets,credentials,new XElement(n+"GetLatest",new XElement(n+"InterplayURI",uri))));
            var request=(HttpWebRequest)WebRequest.Create("http://"+host+"/services/Assets");request.Method="POST";request.ContentType="text/xml; charset=utf-8";request.Headers.Add("SOAPAction","\"\"");request.Accept="multipart/related, text/xml";request.ContentLength=soap.Length;request.Proxy=null;request.AllowAutoRedirect=false;request.Timeout=120000;request.ReadWriteTimeout=120000;
            using(ct.Register(()=>request.Abort()))
            {using(var output=request.GetRequestStream())output.Write(soap,0,soap.Length);using(var response=(HttpWebResponse)request.GetResponse())using(var input=response.GetResponseStream())using(var bytes=new MemoryStream()){var b=new byte[65536];int count;while((count=input.Read(b,0,b.Length))>0){ct.ThrowIfCancellationRequested();if(bytes.Length+count>64*1024*1024)throw new InvalidOperationException("GetLatest excede o teto local de 64 MiB para modelo/recuperação.");bytes.Write(b,0,count);}return Extract(response.ContentType,bytes.ToArray());}}
        }
        public static byte[] Extract(string contentType,byte[] data)
        {
            if(data.Length>64*1024*1024)throw new InvalidOperationException("GetLatest excede 64 MiB.");
            byte[] root=data;var parts=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            if((contentType??"").StartsWith("multipart/",StringComparison.OrdinalIgnoreCase))
            {
                var match=Regex.Match(contentType,"boundary=\"?([^\";]+)",RegexOptions.IgnoreCase);if(!match.Success||match.Groups[1].Value.Length>200)throw new FormatException("Boundary MIME inválido.");
                byte[] boundary=Encoding.ASCII.GetBytes("--"+match.Groups[1].Value.Trim()),separator=Encoding.ASCII.GetBytes("\r\n\r\n");int position=Index(data,boundary,0);root=null;
                while(position>=0)
                {
                    int begin=position+boundary.Length;if(begin+1>=data.Length||data[begin]=='-')break;
                    int headersEnd=Index(data,separator,begin);if(headersEnd<0||headersEnd-begin>32768)throw new FormatException("Cabeçalho MIME inválido.");
                    int body=headersEnd+4,next=Delimiter(data,Encoding.ASCII.GetBytes("\r\n"+Encoding.ASCII.GetString(boundary)),body);if(next<0)throw new FormatException("Parte MIME incompleta.");
                    string headers=Encoding.ASCII.GetString(data,begin,headersEnd-begin);var bytes=new byte[next-body];Buffer.BlockCopy(data,body,bytes,0,bytes.Length);
                    if(headers.IndexOf("Content-Transfer-Encoding: base64",StringComparison.OrdinalIgnoreCase)>=0)bytes=Convert.FromBase64String(Encoding.ASCII.GetString(bytes));
                    if(headers.IndexOf("application/xop+xml",StringComparison.OrdinalIgnoreCase)>=0||headers.IndexOf("text/xml",StringComparison.OrdinalIgnoreCase)>=0)root=bytes;
                    var id=Regex.Match(headers,"Content-ID:\\s*<([^>]+)>",RegexOptions.IgnoreCase);if(id.Success)parts[id.Groups[1].Value]=bytes;
                    position=next+2;
                }
                if(root==null)throw new FormatException("Raiz XML MTOM ausente.");
            }
            if(root.Length>4*1024*1024)throw new FormatException("XML de GetLatest excede 4 MiB.");
            XDocument xml;using(var reader=XmlReader.Create(new MemoryStream(root),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024}))xml=XDocument.Load(reader);
            var response=RespostaSoap.Ler(xml.ToString());if(response.Erros.Count>0)throw new InterplayException(response.Erros[0].Codigo,"O Interplay não entregou o AAF ("+response.Erros[0].Codigo+").");
            if(response.Corpo.Name.LocalName!="GetLatestResponse")throw new FormatException("Resposta inesperada.");
            var file=response.Corpo.Elements().SingleOrDefault(x=>x.Name.LocalName=="File");if(file==null)throw new FormatException("Arquivo ausente em GetLatest.");
            var include=file.Elements().SingleOrDefault(x=>x.Name.LocalName=="Include");if(include==null)return Convert.FromBase64String(file.Value);
            string cid=(string)include.Attribute("href");byte[] result;if(cid==null||!cid.StartsWith("cid:")||!parts.TryGetValue(cid.Substring(4),out result))throw new FormatException("Anexo MTOM não encontrado.");return result;
        }
        static int Delimiter(byte[] bytes,byte[] pattern,int start)
        {
            int at=start;
            while((at=Index(bytes,pattern,at))>=0)
            {int next=at+pattern.Length;if(next+1<bytes.Length&&((bytes[next]=='-'&&bytes[next+1]=='-')||(bytes[next]=='\r'&&bytes[next+1]=='\n')))return at;at++;}
            return -1;
        }
        static int Index(byte[] bytes,byte[] pattern,int start){for(int i=start;i<=bytes.Length-pattern.Length;i++){int j=0;for(;j<pattern.Length&&bytes[i+j]==pattern[j];j++){}if(j==pattern.Length)return i;}return -1;}
    }
}
