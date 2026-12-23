using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;

namespace MmIe.Core.Interplay
{
    /// <summary>POST em http://host/services/servico (porta 80), SOAP 1.1 em UTF-8.</summary>
    public sealed class TransporteHttp : ITransporteSoap
    {
        readonly int _timeoutMs;

        public TransporteHttp(string host, int timeoutMs = 60000)
        {
            Host = host;
            _timeoutMs = timeoutMs;
        }

        public string Host { get; private set; }

        public string UrlDe(string servico)
        {
            return "http://" + Host + "/services/" + servico;
        }

        public string Enviar(string servico, string operacao, string envelopeXml)
        {
            var dados = new UTF8Encoding(false).GetBytes(envelopeXml);
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(UrlDe(servico));
                req.Method = "POST";
                req.ContentType = "text/xml; charset=utf-8";
                req.Headers.Add("SOAPAction", "\"\"");
                req.ContentLength = dados.Length;
                req.Timeout = _timeoutMs;
                req.ReadWriteTimeout = _timeoutMs;
                req.Proxy = null;
                req.ServicePoint.Expect100Continue = false;
                using (var s = req.GetRequestStream())
                {
                    s.Write(dados, 0, dados.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    return Ler(resp);
                }
            }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                if (resp != null)
                {
                    HttpStatusCode status;
                    string corpo;
                    try
                    {
                        using (resp)
                        {
                            status = resp.StatusCode;
                            corpo = Ler(resp);
                        }
                    }
                    catch (Exception ex2)
                    {
                        throw new ConexaoException("Não foi possível falar com " + Host + " (" + ex2.Message + ").", ex2);
                    }
                    if (status == HttpStatusCode.InternalServerError && corpo.TrimStart().StartsWith("<", StringComparison.Ordinal))
                    {
                        return corpo;
                    }
                    if (status == HttpStatusCode.NotFound)
                    {
                        throw new ConexaoException("A máquina " + Host + " respondeu, mas não tem o Interplay Web Services (HTTP 404 em /services/" + servico + ").", ex);
                    }
                    throw new ConexaoException("Não foi possível falar com " + Host + " (HTTP " + (int)status + ").", ex);
                }
                if (ex.Status == WebExceptionStatus.Timeout)
                {
                    throw new ConexaoException("O servidor " + Host + " não respondeu em " + (_timeoutMs / 1000).ToString(CultureInfo.InvariantCulture) + " s.", ex);
                }
                throw new ConexaoException("Não foi possível falar com " + Host + " (" + ex.Message + ").", ex);
            }
            catch (IOException ex)
            {
                throw new ConexaoException("Não foi possível falar com " + Host + " (" + ex.Message + ").", ex);
            }
        }

        static string Ler(HttpWebResponse resp)
        {
            var codificacao = Encoding.UTF8;
            if (!string.IsNullOrEmpty(resp.CharacterSet))
            {
                try
                {
                    codificacao = Encoding.GetEncoding(resp.CharacterSet);
                }
                catch (ArgumentException)
                {
                    codificacao = Encoding.UTF8;
                }
            }
            using (var s = resp.GetResponseStream())
            using (var r = new StreamReader(s, codificacao))
            {
                return r.ReadToEnd();
            }
        }
    }
}
