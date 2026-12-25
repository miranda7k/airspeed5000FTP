using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using System.Security.Cryptography;
using MmIe.Core.Interplay;

namespace MmIe.Core.Ingest
{
    public sealed class ResultadoIncertoException : Exception
    { public ResultadoIncertoException() : base("O envio foi iniciado, mas não foi possível confirmar o resultado. Consulte o Interplay antes de reenviar.") {} }
    public sealed class ResultadoCheckIn
    { public string Uri; }
    public interface IEnvioAaf
    { /* aaf nulo: já vai dentro do envelope. */ string Enviar(string envelope, Stream aaf, CancellationToken token, Action<int> progresso); }

    // Fonte: Interplay WS Reference 3.1.3, Assets/CheckInAAF (MTOM SOAP 1.1).
    // Não transporta MXF nem gera AAF. A mídia deve ter sido publicada/indexada por um fluxo Avid.
    public sealed class CheckInAaf
    {
        readonly IEnvioAaf envio;
        readonly Credenciais cred;
        readonly Action<string> validarPasta;
        readonly string workgroup;
        public CheckInAaf(IEnvioAaf envio, Credenciais cred, string workgroup, Action<string> validarPasta)
        { this.envio=envio; this.cred=cred; this.workgroup=workgroup; this.validarPasta=validarPasta; }
        /// <summary>O que o servidor explicou, em uma linha. Sem isso, "OTHER ERROR" não diz o que corrigir.</summary>
        internal static string Motivo(string mensagem,string detalhes)
        {
            string a=System.Text.RegularExpressions.Regex.Replace(mensagem??"","\\s+"," ").Trim(),b=System.Text.RegularExpressions.Regex.Replace(detalhes??"","\\s+"," ").Trim();
            string t=a+(a!=""&&b!=""&&b!=a?" • ":"")+(b!=a?b:"");
            return t==""?" Verifique permissões, pasta e AAF.":" "+(t.Length>600?t.Substring(0,600)+"…":t);
        }
        public static string ResolverAaf(string caminho)
        {
            if (string.Equals(Path.GetExtension(caminho),".mxf",StringComparison.OrdinalIgnoreCase))
            {
                string sidecar=Path.ChangeExtension(caminho,".aaf");
                if(!File.Exists(sidecar)) throw new InvalidOperationException("MXF exige o AAF correspondente com o mesmo nome na pasta. Não é possível gerar o master clip a partir deste MXF isolado.");
                caminho=sidecar;
            }
            if(!string.Equals(Path.GetExtension(caminho),".aaf",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Selecione um AAF binário ou MXF acompanhado do AAF correspondente.");
            return Path.GetFullPath(caminho);
        }
        static int Medida(byte b){return b>=0x80?b&0x0f:0;}
        static bool Igual(byte[] h,int em,string hex){return em+hex.Length/2<=h.Length&&BitConverter.ToString(h,em,hex.Length/2).Replace("-","")==hex;}
        public static void ValidarAssinatura(Stream stream)
        {
            if(stream.Length<512)throw new InvalidOperationException("AAF vazio ou incompleto.");
            byte[] h=new byte[105];int n=0,r;while(n<h.Length&&(r=stream.Read(h,n,h.Length-n))>0)n+=r;stream.Position=0;
            // As duas formas de AAF: arquivo composto da Microsoft e KLV. A segunda começa como um MXF; o que a separa é o rótulo do padrão operacional.
            if(!Igual(h,0,"D0CF11E0A1B11AE1")&&!(Igual(h,0,"060E2B34020501010D010201")&&Igual(h,17+Medida(h[16])+64,"060E2B34040101030E040201")))throw new InvalidOperationException("O arquivo não tem assinatura binária de AAF. XML e MXF não são AAF.");
        }
        public static string Hash(Stream stream)
        { stream.Position=0; using(var h=SHA256.Create()){string result=BitConverter.ToString(h.ComputeHash(stream)).Replace("-","");stream.Position=0;return result;} }
        public static string Preparar(string arquivo)
        { using(var f=new FileStream(ResolverAaf(arquivo),FileMode.Open,FileAccess.Read,FileShare.Read)){ValidarAssinatura(f);return Hash(f);} }
        // xs:base64Binary sem MTOM: maior, mas não depende de como o servidor junta o anexo.
        static string Base64(Stream s){using(var m=new MemoryStream()){s.CopyTo(m);return Convert.ToBase64String(m.ToArray());}}
        public void ValidarDestino(string destino)
        {
            string prefix="interplay://"+workgroup+"/";
            if(string.IsNullOrWhiteSpace(destino)||!destino.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||destino.Contains("?")||destino.Contains("#")||destino.Contains("\\")||destino.Substring(prefix.Length).Split('/').Any(p=>p==".."||p=="."))
                throw new InvalidOperationException("Informe a URI de uma pasta do workgroup conectado: "+prefix+"Projects/Entrada");
        }
        public ResultadoCheckIn Executar(string arquivo,string destino,string hashEsperado,CancellationToken token,Action<int> progresso,string videoId=null,bool noCorpo=false)
        {
            ValidarDestino(destino); token.ThrowIfCancellationRequested();validarPasta(destino);
            using(var f=new FileStream(ResolverAaf(arquivo),FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                ValidarAssinatura(f);
                if(Hash(f)!=hashEsperado)throw new InvalidOperationException("O AAF mudou depois de entrar na fila. Adicione o arquivo novamente.");
                XNamespace n=EnvelopeSoap.NsAssets,xop="http://www.w3.org/2004/08/xop/include";
                var body=new XElement(n+"CheckInAAF",new XElement(n+"InterplayURI",destino),new XElement(n+"AAF",noCorpo?(object)Base64(f):new XElement(xop+"Include",new XAttribute(XNamespace.Xmlns+"xop",xop.NamespaceName),new XAttribute("href","cid:aaf@interplay-explorer"))));
                if(!string.IsNullOrEmpty(videoId))body.Add(new XElement(n+"Attributes",new XElement(n+"Attribute",new XAttribute("Group","USER"),new XAttribute("Name","Video ID"),videoId)));
                body.Add(new XElement(n+"OverrideUserProp",false));
                string xml=envio.Enviar(EnvelopeSoap.Montar(EnvelopeSoap.NsAssets,cred,body),noCorpo?null:f,token,progresso);
                RespostaSoap resp;
                try { resp=RespostaSoap.Ler(xml); }
                catch(InterplayException e){throw new InterplayException(e.Codigo,"O Interplay recusou o check-in ("+e.Codigo+")."+Motivo(e.Message,e.Detalhes),e.Detalhes);}
                catch(Exception){throw new ResultadoIncertoException();}
                if(resp.Erros.Count>0)
                {
                    var e=resp.Erros[0];string message=e.Codigo=="8999014d"?"Conflito de versão. Revise a versão atual no Interplay antes de reenviar.":"O Interplay recusou o check-in ("+e.Codigo+")."+Motivo(e.Mensagem,e.Detalhes);
                    throw new InterplayException(e.Codigo,message,e.Detalhes);
                }
                var uri=resp.Corpo.Elements().FirstOrDefault(e=>e.Name.LocalName=="InterplayURI");
                if(resp.Corpo.Name.LocalName!="CheckInAAFResponse"||uri==null||!(uri.Value.StartsWith("interplay://"+workgroup+"?",StringComparison.OrdinalIgnoreCase)||uri.Value.StartsWith("interplay://"+workgroup+"/",StringComparison.OrdinalIgnoreCase)))throw new ResultadoIncertoException();
                return new ResultadoCheckIn{Uri=uri.Value};
            }
        }
    }
    public sealed class EnvioMtom : IEnvioAaf
    {
        readonly string host;
        public EnvioMtom(string host){this.host=host;}
        public static byte[] Cabecalho(string boundary,string envelope)
        { return Encoding.UTF8.GetBytes("--"+boundary+"\r\nContent-Type: application/xop+xml; charset=utf-8; type=\"text/xml\"\r\nContent-Transfer-Encoding: 8bit\r\nContent-ID: <root@interplay-explorer>\r\n\r\n"+envelope+"\r\n--"+boundary+"\r\nContent-Type: application/octet-stream\r\nContent-Transfer-Encoding: binary\r\nContent-ID: <aaf@interplay-explorer>\r\n\r\n"); }
        public string Enviar(string envelope,Stream aaf,CancellationToken token,Action<int> progresso)
        {
            string boundary="ix_"+Guid.NewGuid().ToString("N");
            bool inteiro=aaf==null;if(inteiro)aaf=Stream.Null;
            byte[] head=inteiro?new UTF8Encoding(false).GetBytes(envelope):Cabecalho(boundary,envelope),tail=inteiro?new byte[0]:Encoding.ASCII.GetBytes("\r\n--"+boundary+"--\r\n");
            var req=(HttpWebRequest)WebRequest.Create("http://"+host+"/services/Assets");
            req.Method="POST";req.ContentType=inteiro?"text/xml; charset=utf-8":"multipart/related; type=\"application/xop+xml\"; boundary=\""+boundary+"\"; start=\"<root@interplay-explorer>\"; start-info=\"text/xml\"";
            req.Headers.Add("SOAPAction","\"\""); req.Accept="text/xml, multipart/related";
            req.KeepAlive=false;req.Pipelined=false;req.AllowAutoRedirect=false;req.AllowWriteStreamBuffering=false;req.SendChunked=false;req.Proxy=null;
            req.ContentLength=checked(head.LongLength+aaf.Length+tail.LongLength);req.Timeout=120000;req.ReadWriteTimeout=120000;req.ServicePoint.Expect100Continue=false;
            bool started=false;
            using(token.Register(()=>req.Abort()))
            try
            {
                token.ThrowIfCancellationRequested();
                using(var stream=req.GetRequestStream())
                {
                    started=true;stream.Write(head,0,head.Length);byte[] buffer=new byte[65536];int count,last=-1;long sent=0;
                    while((count=aaf.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();stream.Write(buffer,0,count);sent+=count;int pct=(int)(sent*100/aaf.Length);if(progresso!=null&&pct!=last){last=pct;progresso(pct);}}
                    stream.Write(tail,0,tail.Length);
                }
                using(var response=(HttpWebResponse)req.GetResponse())return Ler(response);
            }
            catch(WebException e)
            {
                if(e.Response!=null)using(var response=(HttpWebResponse)e.Response)
                {
                    try {string xml=Ler(response);var parsed=RespostaSoap.Ler(xml);if(parsed.Erros.Count>0)return xml;}
                    catch(InterplayException fault){throw new InterplayException(fault.Codigo,"O Interplay recusou o check-in ("+fault.Codigo+")."+CheckInAaf.Motivo(fault.Message,fault.Detalhes),fault.Detalhes);}
                    catch(Exception){ /* HTTP body is not a usable SOAP response. Outcome below remains uncertain. */ }
                }
                if(started)throw new ResultadoIncertoException();
                token.ThrowIfCancellationRequested();throw new ConexaoException("Não foi possível iniciar o envio ao Web Services.");
            }
            catch(OperationCanceledException){if(started)throw new ResultadoIncertoException();throw;}
            catch(IOException){if(started)throw new ResultadoIncertoException();throw;}
            catch(InterplayException){throw;}
            catch(Exception){if(started)throw new ResultadoIncertoException();throw;}
        }
        static string Ler(HttpWebResponse response)
        {
            using(var input=response.GetResponseStream())using(var output=new MemoryStream())
            {byte[] b=new byte[8192];int n;while((n=input.Read(b,0,b.Length))>0){if(output.Length+n>4*1024*1024)throw new InvalidOperationException("Resposta SOAP excede 4 MB.");output.Write(b,0,n);}return ExtrairXml(response.ContentType,output.ToArray());}
        }
        public static string ExtrairXml(string contentType,byte[] bytes)
        {
            string text=Encoding.UTF8.GetString(bytes);
            if(contentType!=null&&contentType.StartsWith("multipart/",StringComparison.OrdinalIgnoreCase))
            {
                var match=System.Text.RegularExpressions.Regex.Match(contentType,"boundary=\"?([^\";]+)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if(!match.Success)throw new FormatException("Resposta MIME sem boundary.");
                string rootId=null;var start=System.Text.RegularExpressions.Regex.Match(contentType,"start=\"([^\"]+)\"",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if(start.Success)rootId=start.Groups[1].Value;
                foreach(string part in text.Split(new[]{"--"+match.Groups[1].Value.Trim()},StringSplitOptions.None))
                {int split=part.IndexOf("\r\n\r\n",StringComparison.Ordinal);if(split<0)continue;string headers=part.Substring(0,split);
                 if(rootId!=null&&headers.IndexOf(rootId,StringComparison.Ordinal)<0)continue;
                 if(headers.IndexOf("application/xop+xml",StringComparison.OrdinalIgnoreCase)>=0||headers.IndexOf("text/xml",StringComparison.OrdinalIgnoreCase)>=0){text=part.Substring(split+4).Trim();break;}}
            }
            using(var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024}))return XDocument.Load(reader).ToString();
        }
    }
}
