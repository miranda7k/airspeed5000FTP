using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using MmIe.Core.Modelo;

namespace MmIe.Core.Interplay
{
    public sealed class AtributoPedido
    {
        public AtributoPedido(string grupo, string nome)
        {
            Grupo = grupo;
            Nome = nome;
        }

        public string Grupo { get; private set; }
        public string Nome { get; private set; }
    }

    public sealed class InfoWorkgroup
    {
        public string Nome, EngineHost, EngineVersao;
    }

    public sealed class InfoVersao
    {
        public string VersaoWebServices;
        public IList<InfoWorkgroup> Workgroups = new List<InfoWorkgroup>();
    }

    /// <summary>Cliente SOAP do Interplay Web Services. Somente leitura.</summary>
    public sealed class InterplayClient
    {
        static readonly XNamespace Typ = EnvelopeSoap.NsAssets;
        static readonly XNamespace TypInfra = EnvelopeSoap.NsInfra;

        public static readonly AtributoPedido[] ColunasPadrao =
        {
            new AtributoPedido("SYSTEM", "Type"),
            new AtributoPedido("SYSTEM", "Media Status"),
            new AtributoPedido("SYSTEM", "Duration"),
            new AtributoPedido("SYSTEM", "Tracks"),
            new AtributoPedido("SYSTEM", "Creation Date"),
            new AtributoPedido("SYSTEM", "Modified Date"),
            new AtributoPedido("SYSTEM", "Created By"),
            new AtributoPedido("SYSTEM", "Start"),
            new AtributoPedido("SYSTEM", "End"),
            new AtributoPedido("SYSTEM", "MOB ID"),
            new AtributoPedido("SYSTEM", "Path"),
            new AtributoPedido("SYSTEM", "CFPS"),
            new AtributoPedido("USER", "Display Name"),
            new AtributoPedido("USER", "Video ID"),
        };

        /// <summary>Colunas que o Access exporta. O grupo de cada uma não está no guia:
        /// pede nos dois. Se o Interplay recusar o pedido com elas, o cliente volta só às ColunasPadrao.</summary>
        public static readonly AtributoPedido[] ColunasExtras = new[]
        {
            "Workspace", "Media Size", "Disk Label", "Tape", "Original Machine Name",
            "Original Project", "Original Bin", "Initial Checkin Date", "Current Video Resolution",
        }.SelectMany(n => new[] { new AtributoPedido("SYSTEM", n), new AtributoPedido("USER", n) }).ToArray();

        bool _semExtras;

        readonly ITransporteSoap _transporte;
        readonly Credenciais _cred;
        readonly Diagnostico _diag;

        public InterplayClient(ITransporteSoap transporte, Credenciais cred, string workgroup, Diagnostico diagnostico = null, string uriRaiz = null)
        {
            _transporte = transporte;
            _cred = cred;
            Workgroup = workgroup;
            _diag = diagnostico;
            _raiz = string.IsNullOrEmpty(uriRaiz) ? "interplay://" + workgroup : uriRaiz;
        }

        readonly string _raiz;

        /// <summary>Nome padrão do banco do Interplay (o que aparece no topo da árvore do Access).</summary>
        public const string BancoPadrao = "AvidWG";

        public string Workgroup { get; private set; }
        public string UsuarioAutenticado { get { return _cred == null ? null : _cred.Usuario; } }

        /// <summary>Cliente novo com as mesmas credenciais (só na memória), workgroup e diagnóstico, falando por outro transporte (ex.: servidor reserva).</summary>
        public InterplayClient ComTransporte(ITransporteSoap novo)
        {
            if (novo == null) throw new ArgumentNullException("novo");
            return new InterplayClient(novo, _cred, Workgroup, _diag, _raiz);
        }

        /// <summary>Pasta do topo da árvore, descoberta no login (ver <see cref="CandidatosDeRaiz"/>).</summary>
        public string UriRaiz { get { return _raiz; } }

        /// <summary>URI do workgroup (sem pasta), para as operações de infraestrutura.</summary>
        public string UriWorkgroup { get { return "interplay://" + Workgroup; } }

        /// <summary>Caminho abaixo da raiz: Caminho("Projects/X") = raiz + "/Projects/X".</summary>
        public string Caminho(string relativo)
        {
            var r = (relativo ?? string.Empty).Replace('\\', '/').Trim('/');
            return r.Length == 0 ? _raiz : _raiz.TrimEnd('/') + "/" + r;
        }

        /// <summary>Formas possíveis da raiz, na ordem em que o login tenta. O guia 3.1.3 não diz qual vale num Interplay real
        /// (só a primeira forma já respondeu PATH_NOT_FOUND em um servidor real).</summary>
        public static IList<string> CandidatosDeRaiz(string workgroup)
        {
            var wg = "interplay://" + workgroup;
            var banco = "interplay://" + BancoPadrao;
            var lista = new List<string> { wg, wg + "/", wg + "/" + BancoPadrao, banco, banco + "/" };
            return lista.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public IList<Asset> ListarPasta(string uriPasta)
        {
            return PedirAssets("GetChildren", uriPasta, extras => new XElement(Typ + "GetChildren",
                new XElement(Typ + "InterplayURI", uriPasta),
                new XElement(Typ + "IncludeFolders", "true"),
                new XElement(Typ + "IncludeFiles", "false"),
                new XElement(Typ + "IncludeMOBs", "true"),
                Atributos("ReturnAttributes", extras)));
        }

        public IList<Asset> Buscar(string uriPastaRaiz, string texto, int max)
        {
            return Buscar(uriPastaRaiz, texto, max, "Display Name");
        }

        /// <summary>Procura o texto em um atributo do grupo USER: "Display Name" (nome) ou "Video ID" (MOS).</summary>
        public IList<Asset> Buscar(string uriPastaRaiz, string texto, int max, string atributo)
        {
            texto = LimparTexto(texto);
            if (string.IsNullOrEmpty(texto))
            {
                throw new ArgumentException("Digite o texto da busca.", "texto");
            }
            return PedirAssets("Search", uriPastaRaiz, extras =>
            {
                var corpo = new XElement(Typ + "Search",
                    new XElement(Typ + "InterplayPathURI", uriPastaRaiz),
                    new XElement(Typ + "SearchGroup", new XAttribute("Operator", "AND"),
                        new XElement(Typ + "AttributeCondition", new XAttribute("Condition", "CONTAINS"),
                            new XElement(Typ + "Attribute", new XAttribute("Group", "USER"), new XAttribute("Name", atributo), texto))),
                    Atributos("ReturnAttributes", extras));
                if (max > 0)
                {
                    corpo.Add(new XElement(Typ + "MaxResults", max.ToString(CultureInfo.InvariantCulture)));
                }
                return corpo;
            });
        }

        public IList<Asset> ObterAtributos(IList<string> uris)
        {
            if (uris == null || uris.Count == 0)
            {
                return new List<Asset>();
            }
            var corpo = new XElement(Typ + "GetAttributes",
                new XElement(Typ + "InterplayURIs", uris.Select(u => new XElement(Typ + "InterplayURI", u))),
                Atributos("Attributes"));
            var principal = uris.Count > 0 ? uris[0] : string.Empty;
            var itens = Executar("Assets", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, "GetAttributes", principal, corpo, "Results");
            return itens.Select(Asset.DeXml).ToList();
        }

        public IList<ArquivoDeMidia> ObterArquivos(string uriMasterClip)
        {
            var corpo = new XElement(Typ + "GetFileDetails",
                new XElement(Typ + "InterplayURIs", new XElement(Typ + "InterplayURI", uriMasterClip)));
            var itens = Executar("Assets", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, "GetFileDetails", uriMasterClip, corpo, "Results");
            return itens
                .SelectMany(d => Filhos(d, "FileLocations"))
                .SelectMany(l => Filhos(l, "FileLocation"))
                .Select(ArquivoDeMidia.DeXml)
                .ToList();
        }

        /// <summary>Os workspaces que o Media Indexer lê (serviço Transfer, GetIndexedWorkspaces). Só leitura.</summary>
        public IList<string> WorkspacesIndexados()
        {
            XNamespace n = EnvelopeSoap.NsTransfer;
            var corpo = new XElement(n + "GetIndexedWorkspaces", new XElement(n + "WorkgroupURI", UriWorkgroup));
            // As credenciais do serviço Transfer são as do esquema do Assets.
            return Executar("Transfer", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, "GetIndexedWorkspaces", UriWorkgroup, corpo, "Results")
                .Select(e => e.Value.Trim()).Where(v => v != "").ToList();
        }

        /// <summary>Troca a imagem do clipe na lista do Interplay (SetHeadframe). Aceita JPEG, GIF, PNG ou BMP.</summary>
        public void DefinirHeadframe(string uri, byte[] imagem)
        {
            var corpo = new XElement(Typ + "SetHeadframe",
                new XElement(Typ + "InterplayURI", uri),
                new XElement(Typ + "Headframe", Convert.ToBase64String(imagem)));
            Stopwatch cron;
            var resp = Chamar("Assets", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, "SetHeadframe", uri, corpo, out cron);
            Concluir(_diag, "SetHeadframe", uri, cron, resp, 0);
            if (resp.Erros.Count > 0) throw ErroDe(resp.Erros[0], uri);
        }

        public IList<Segmento> ObterSegmentos(string uriComposicao)
        {
            var corpo = new XElement(Typ + "GetSegmentsFromComposition",
                new XElement(Typ + "InterplayURI", uriComposicao),
                new XElement(Typ + "TopTrackOnly", "false"),
                Atributos("Attributes"));
            var itens = Executar("Assets", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, "GetSegmentsFromComposition", uriComposicao, corpo, "Segments");
            return itens.Select(Segmento.DeXml).ToList();
        }

        public InfoVersao ObterVersao()
        {
            var corpo = new XElement(TypInfra + "GetVersionInformation",
                new XElement(TypInfra + "WorkgroupURI", UriWorkgroup));
            Stopwatch cron;
            var resp = Chamar("Infrastructure", EnvelopeSoap.NsInfra, _cred, _transporte, _diag, "GetVersionInformation", UriWorkgroup, corpo, out cron);
            var versao = new InfoVersao();
            var v = resp.Corpo.Elements().FirstOrDefault(e => e.Name.LocalName == "InterplayWebServicesVersion");
            versao.VersaoWebServices = v == null ? null : v.Value;
            foreach (var w in Filhos(resp.Corpo, "Workgroups").SelectMany(x => Filhos(x, "Workgroup")))
            {
                versao.Workgroups.Add(LerWorkgroup(w));
            }
            Concluir(_diag, "GetVersionInformation", UriWorkgroup, cron, resp, versao.Workgroups.Count);
            if (resp.Erros.Count > 0 && versao.VersaoWebServices == null && versao.Workgroups.Count == 0)
            {
                throw ErroDe(resp.Erros[0], UriWorkgroup);
            }
            return versao;
        }

        public static IList<InfoWorkgroup> ObterConfiguracao(ITransporteSoap t)
        {
            return ObterConfiguracao(t, null);
        }

        static IList<InfoWorkgroup> ObterConfiguracao(ITransporteSoap t, Diagnostico diag)
        {
            var corpo = new XElement(TypInfra + "GetConfigurationInformation");
            Stopwatch cron;
            var resp = Chamar("Infrastructure", EnvelopeSoap.NsInfra, null, t, diag, "GetConfigurationInformation", string.Empty, corpo, out cron);
            var lista = Filhos(resp.Corpo, "Results").SelectMany(r => Filhos(r, "Workgroup")).Select(LerWorkgroup).ToList();
            Concluir(diag, "GetConfigurationInformation", string.Empty, cron, resp, lista.Count);
            if (resp.Erros.Count > 0 && lista.Count == 0)
            {
                throw ErroDe(resp.Erros[0], string.Empty);
            }
            return lista;
        }

        /// <summary>Descobre o workgroup, cria o cliente e valida a senha listando a raiz. Tenta cada forma da raiz
        /// (<see cref="CandidatosDeRaiz"/>) e fica com a primeira que o Interplay aceitar. Senha errada e falha de rede
        /// param na hora. <paramref name="tentativas"/>, se vier, recebe uma linha por forma tentada.</summary>
        public static InterplayClient Entrar(ITransporteSoap t, Credenciais cred, Diagnostico d, IList<string> tentativas = null, string engine = null)
        {
            var workgroups = ObterConfiguracao(t, d);
            if (workgroups.Count == 0)
            {
                throw new InterplayException("SEM_WORKGROUP", "O Interplay não informou nenhum workgroup.");
            }
            var wg = EscolherWorkgroup(workgroups, engine).Nome;
            InterplayException primeiro = null;
            foreach (var raiz in CandidatosDeRaiz(wg))
            {
                var cliente = new InterplayClient(t, cred, wg, d, raiz);
                try
                {
                    var n = cliente.ListarPasta(raiz).Count;
                    if (tentativas != null) tentativas.Add(raiz + ": OK (" + n + " item(ns))");
                    if (d != null) d.Registrar("login: raiz " + raiz);
                    return cliente;
                }
                catch (InterplayException ex)
                {
                    if (ex.Codigo == "INVALID_CREDENTIALS") throw;
                    if (tentativas != null) tentativas.Add(raiz + ": " + ex.Codigo + (string.IsNullOrEmpty(ex.Detalhes) ? "" : " (" + ex.Detalhes + ")"));
                    if (primeiro == null) primeiro = ex;
                }
            }
            throw new InterplayException(primeiro.Codigo,
                "Nenhuma forma da raiz do Interplay funcionou (" + string.Join(", ", CandidatosDeRaiz(wg).ToArray()) + "). " + primeiro.Message,
                primeiro.Detalhes);
        }

        /// <summary>O workgroup cujo engine é o servidor escolhido (uma máquina de Web Services pode informar mais de um);
        /// sem engine ou sem nenhum que bata, o primeiro.</summary>
        public static InfoWorkgroup EscolherWorkgroup(IList<InfoWorkgroup> workgroups, string engine)
        {
            if (!string.IsNullOrWhiteSpace(engine))
            {
                var alvo = engine.Trim().Split('.')[0];
                foreach (var w in workgroups)
                {
                    var host = (w.EngineHost ?? string.Empty).Trim().Split('.')[0];
                    if (string.Equals(host, alvo, StringComparison.OrdinalIgnoreCase)) return w;
                }
            }
            return workgroups[0];
        }

        /// <summary>Check-in do AAF nesta conexão. Só existe em conexão real; o resultado é conferido por quem chama.</summary>
        public MmIe.Core.Ingest.CheckInAaf CriarCheckIn()
        {
            return new MmIe.Core.Ingest.CheckInAaf(new MmIe.Core.Ingest.EnvioMtom(HostReal()), _cred, Workgroup, uri => { ListarPasta(uri); });
        }

        /// <summary>Lê do Interplay o AAF atual do material (GetLatest). Não altera nada.</summary>
        public MmIe.Core.Ingest.GetLatestClient CriarGetLatest()
        {
            return new MmIe.Core.Ingest.GetLatestClient(HostReal(), _cred);
        }

        string HostReal()
        {
            var http = _transporte as TransporteHttp;
            if (http == null) throw new InvalidOperationException("Esta operação exige uma conexão real com o Interplay.");
            return http.Host;
        }

        // ---------- internos ----------

        static string LimparTexto(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            return new string(texto.Where(c => c >= ' ' || c == '\t').ToArray()).Trim();
        }

        static InfoWorkgroup LerWorkgroup(XElement w)
        {
            return new InfoWorkgroup
            {
                Nome = TextoDe(w, "WorkgroupName"),
                EngineHost = TextoDe(w, "InterplayEngineHost"),
                EngineVersao = TextoDe(w, "InterplayEngineVersion"),
            };
        }

        static IEnumerable<XElement> Filhos(XElement pai, string nomeLocal)
        {
            return pai.Elements().Where(e => e.Name.LocalName == nomeLocal);
        }

        static string TextoDe(XElement pai, string nomeLocal)
        {
            var e = Filhos(pai, nomeLocal).FirstOrDefault();
            return e == null ? null : e.Value;
        }

        static XElement Atributos(string nome, bool comExtras = false)
        {
            var lista = comExtras ? ColunasPadrao.Concat(ColunasExtras) : ColunasPadrao;
            return new XElement(Typ + nome,
                lista.Select(a => new XElement(Typ + "Attribute", new XAttribute("Group", a.Grupo), new XAttribute("Name", a.Nome))));
        }

        /// <summary>Pede com as colunas extras; se o Interplay recusar por outro motivo que não acesso, caminho ou senha,
        /// passa a pedir só as padrão (vale para o resto da sessão deste cliente).</summary>
        IList<Asset> PedirAssets(string operacao, string uri, Func<bool, XElement> corpo)
        {
            if (!_semExtras)
            {
                try
                {
                    return Executar("Assets", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, operacao, uri, corpo(true), "Results")
                        .Select(Asset.DeXml).ToList();
                }
                catch (InterplayException ex)
                {
                    if (ex.Codigo == "INVALID_CREDENTIALS" || ex.Codigo == "ACCESS_DENIED"
                        || ex.Codigo == "PATH_NOT_FOUND" || ex.Codigo == "OBJECT_NOT_FOUND") throw;
                    _semExtras = true;
                    if (_diag != null) _diag.Registrar(operacao + ": recusou as colunas extras (" + ex.Codigo + "); seguindo só com as padrão");
                }
            }
            return Executar("Assets", EnvelopeSoap.NsAssets, _cred, _transporte, _diag, operacao, uri, corpo(false), "Results")
                .Select(Asset.DeXml).ToList();
        }

        /// <summary>Envia o pedido, registra no diagnóstico e devolve a resposta lida.</summary>
        static RespostaSoap Chamar(string servico, string ns, Credenciais cred, ITransporteSoap t, Diagnostico diag,
            string operacao, string uri, XElement corpo, out Stopwatch cronometro)
        {
            var envelope = EnvelopeSoap.Montar(ns, cred, corpo);
            cronometro = Stopwatch.StartNew();
            try
            {
                var resposta = RespostaSoap.Ler(t.Enviar(servico, operacao, envelope));
                return resposta;
            }
            catch (InterplayException ex)
            {
                Registrar(diag, operacao, uri, cronometro, "erro " + ex.Codigo, null);
                throw;
            }
            catch (ConexaoException)
            {
                Registrar(diag, operacao, uri, cronometro, "erro de conexão", null);
                throw;
            }
            catch (FormatException ex)
            {
                Registrar(diag, operacao, uri, cronometro, "resposta inesperada", null);
                throw new ConexaoException("Resposta inesperada do servidor (" + ex.Message + ").", ex);
            }
        }

        static void Concluir(Diagnostico diag, string operacao, string uri, Stopwatch cronometro, RespostaSoap resp, int resultados)
        {
            string erro = resp.Erros.Count > 0 && resultados == 0 ? "erro " + resp.Erros[0].Codigo : null;
            Registrar(diag, operacao, uri, cronometro, erro, resultados);
        }

        static void Registrar(Diagnostico diag, string operacao, string uri, Stopwatch cronometro, string erro, int? resultados)
        {
            if (diag == null) return;
            var fim = erro ?? (resultados.HasValue ? resultados.Value.ToString(CultureInfo.InvariantCulture) + " resultado(s)" : "ok");
            diag.Registrar(operacao + " " + uri + " " + cronometro.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms " + fim);
        }

        /// <summary>Chamada de leitura: devolve os itens de Results/Segments; erro sem itens vira exceção.</summary>
        static IList<XElement> Executar(string servico, string ns, Credenciais cred, ITransporteSoap t, Diagnostico diag,
            string operacao, string uri, XElement corpo, string nomeLista)
        {
            Stopwatch cron;
            var resp = Chamar(servico, ns, cred, t, diag, operacao, uri, corpo, out cron);
            var lista = Filhos(resp.Corpo, nomeLista).SelectMany(l => l.Elements()).ToList();
            Concluir(diag, operacao, uri, cron, resp, lista.Count);
            if (resp.Erros.Count > 0)
            {
                if (lista.Count == 0) throw ErroDe(resp.Erros[0], uri);
                if (diag != null)
                {
                    foreach (var e in resp.Erros)
                        diag.Registrar(operacao + " erro parcial " + e.Codigo + " " + (e.InterplayUri ?? uri));
                }
            }
            return lista;
        }

        static InterplayException ErroDe(ErroInterplay e, string uri)
        {
            var alvo = string.IsNullOrEmpty(e.InterplayUri) ? uri : e.InterplayUri;
            string msg;
            switch (e.Codigo)
            {
                case "INVALID_CREDENTIALS":
                    msg = "Usuário ou senha do Interplay incorretos.";
                    break;
                case "ACCESS_DENIED":
                    msg = "Sem permissão para ver " + alvo + ".";
                    break;
                case "PATH_NOT_FOUND":
                case "OBJECT_NOT_FOUND":
                    msg = alvo + " não encontrado no Interplay.";
                    break;
                default:
                    msg = e.Mensagem ?? ("Erro do Interplay: " + e.Codigo);
                    break;
            }
            return new InterplayException(e.Codigo, msg, e.Detalhes);
        }
    }
}
