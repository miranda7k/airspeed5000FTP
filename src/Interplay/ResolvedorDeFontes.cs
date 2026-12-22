using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MmIe.Core.Interplay;
using MmIe.Core.Modelo;
using MmIe.Core.Tempo;

namespace MmIe.Core.Export
{
    /// <summary>Descobre os MXF de vídeo e áudio de um master clip ou de uma sequence com mixdown (só leitura no Interplay).</summary>
    public sealed class ResolvedorDeFontes : IResolvedorDeFontes
    {
        private const int MaximoDeAudios = 8;
        private readonly InterplayClient _cliente;
        private readonly object _trava = new object();
        private List<string> _ultimosAvisos = new List<string>();

        public ResolvedorDeFontes(InterplayClient cliente)
        {
            if (cliente == null) throw new ArgumentNullException("cliente");
            _cliente = cliente;
        }

        /// <summary>Avisos da última chamada a Resolver (cópia). Mantido por compatibilidade: o certo é ler FontesDeMidia.Avisos.</summary>
        public IList<string> UltimosAvisos
        {
            get { lock (_trava) { return new List<string>(_ultimosAvisos); } }
        }

        public FontesDeMidia Resolver(Asset asset)
        {
            if (asset == null) throw new ArgumentNullException("asset");
            lock (_trava)
            {
                var avisos = new List<string>();
                _ultimosAvisos = avisos;
                switch (asset.Tipo)
                {
                    case TipoAsset.MasterClip: return DeMasterClip(asset, avisos);
                    case TipoAsset.Sequence: return DeSequence(asset, avisos);
                    default:
                        throw new ExportRecusadoException("Só master clips e sequences com mixdown podem ser exportados.");
                }
            }
        }

        private FontesDeMidia DeMasterClip(Asset asset, IList<string> avisos)
        {
            var arquivos = _cliente.ObterArquivos(asset.Uri);
            var video = EscolherVideo(arquivos, null);
            if (video == null)
                throw new ExportRecusadoException("O clipe não tem vídeo.");
            ExigirOnline(video, "A mídia do clipe está offline");

            var audios = new List<ArquivoDeMidia>();
            foreach (var a in arquivos.Where(EAudio).OrderBy(a => a.NumeroDaTrilha))
            {
                if (!a.Online || string.IsNullOrEmpty(a.Caminho))
                    avisos.Add("Áudio " + a.Trilha + " offline: ignorado; os canais seguintes andam uma posição.");
                else
                    audios.Add(a);
            }
            return Montar(asset, video, audios, avisos);
        }

        /// <summary>
        /// Sequence simples: V1 e trilhas de áudio, só cortes secos (mixdown com 1 corte
        /// era recusado). Recusa segunda trilha de vídeo, buraco e sobreposição (transição/efeito).
        /// Uma peça inteira por trilha (o mixdown puro) segue o caminho simples: XDCAM sem recomprimir.
        /// </summary>
        private FontesDeMidia DeSequence(Asset asset, IList<string> avisos)
        {
            var segs = _cliente.ObterSegmentos(asset.Uri);
            var porTrilha = new Dictionary<string, List<Segmento>>(StringComparer.Ordinal);
            foreach (var s in segs)
            {
                var t = s.TrilhaNaComposicao ?? string.Empty;
                if (!t.StartsWith("V", StringComparison.Ordinal) && !t.StartsWith("A", StringComparison.Ordinal)) continue; // TC, dados
                List<Segmento> l;
                if (!porTrilha.TryGetValue(t, out l)) porTrilha[t] = l = new List<Segmento>();
                l.Add(s);
            }
            var trilhasDeVideo = porTrilha.Keys.Where(k => k.StartsWith("V", StringComparison.Ordinal)).ToList();
            if (trilhasDeVideo.Count == 0)
                throw new ExportRecusadoException("A sequence não tem vídeo.");
            if (trilhasDeVideo.Any(k => k != "V1"))
                throw new ExportRecusadoException("A sequence tem mais de uma trilha de vídeo (" + string.Join(", ", trilhasDeVideo.OrderBy(k => k).ToArray())
                    + "). Só dá para exportar sequence com V1 e cortes secos; faça o mixdown no Media Composer.");

            var cache = new Dictionary<string, IList<ArquivoDeMidia>>();
            Func<Segmento, IList<ArquivoDeMidia>> arquivosDe = delegate (Segmento s)
            {
                if (s.Clipe == null || string.IsNullOrEmpty(s.Clipe.Uri)) throw new ExportRecusadoException("A sequence tem um segmento sem clipe.");
                IList<ArquivoDeMidia> l;
                if (!cache.TryGetValue(s.Clipe.Uri, out l)) cache[s.Clipe.Uri] = l = _cliente.ObterArquivos(s.Clipe.Uri);
                return l;
            };

            // V1
            var segV = Ordenar(porTrilha["V1"], "V1");
            ArquivoDeMidia primeiroVideo = null;
            var pecasV = new List<Peca>();
            foreach (var s in segV)
            {
                var v = EscolherVideo(arquivosDe(s), s.Trilha);
                if (v == null) throw new ExportRecusadoException("Um clipe da sequence (" + NomeDe(s) + ") não tem vídeo.");
                ExigirOnline(v, "A mídia de " + NomeDe(s) + " está offline");
                if (primeiroVideo == null) primeiroVideo = v;
                pecasV.Add(new Peca { Arquivo = CaminhoDeRede.ParaWindows(v.Caminho), MarkIn = s.MarkIn, Quadros = s.Duracao, Posicao = s.PosicaoNaComposicao });
            }
            long totalV = Montagem.Total(pecasV);

            // áudios, na ordem A1, A2...
            var pecasA = new List<IList<Peca>>();
            var audiosSimples = new List<ArquivoDeMidia>();
            foreach (var t in porTrilha.Keys.Where(k => k.StartsWith("A", StringComparison.Ordinal)).OrderBy(NumeroDe))
            {
                var segA = Ordenar(porTrilha[t], t);
                var pecas = new List<Peca>();
                ArquivoDeMidia primeiro = null;
                bool falhou = false;
                foreach (var s in segA)
                {
                    var a = arquivosDe(s).FirstOrDefault(f => f.Trilha == s.Trilha && EAudio(f));
                    if (a == null || !a.Online || string.IsNullOrEmpty(a.Caminho)) { falhou = true; break; }
                    if (primeiro == null) primeiro = a;
                    pecas.Add(new Peca { Arquivo = CaminhoDeRede.ParaWindows(a.Caminho), MarkIn = s.MarkIn, Quadros = s.Duracao, Posicao = s.PosicaoNaComposicao });
                }
                if (falhou)
                {
                    avisos.Add("Áudio " + t + " offline ou não encontrado: ignorado; os canais seguintes andam uma posição.");
                    continue;
                }
                if (Montagem.Total(pecas) < totalV)
                    throw new ExportRecusadoException("A trilha " + t + " é mais curta que o vídeo (" + Montagem.Total(pecas) + " de " + totalV
                        + " quadros). Estenda o áudio ou faça o mixdown.");
                pecasA.Add(pecas);
                audiosSimples.Add(primeiro);
            }

            var fontes = Montar(asset, primeiroVideo, audiosSimples, avisos);
            bool simples = pecasV.Count == 1 && pecasV[0].MarkIn == 0 && pecasA.All(l => l.Count == 1 && l[0].MarkIn == 0);
            if (!simples)
            {
                fontes.PecasDeVideo = pecasV;
                fontes.PecasDeAudio = pecasA.Take(MaximoDeAudios).ToList();
            }
            return fontes;
        }

        /// <summary>Ordena pela posição e exige pedaços colados: começa no 0, sem buraco e sem sobreposição.</summary>
        private static List<Segmento> Ordenar(List<Segmento> segs, string trilha)
        {
            var l = segs.OrderBy(s => s.PosicaoNaComposicao).ToList();
            long esperado = 0;
            foreach (var s in l)
            {
                if (s.Duracao <= 0) continue;
                if (s.PosicaoNaComposicao > esperado)
                    throw new ExportRecusadoException("A trilha " + trilha + " tem um espaço vazio no quadro " + esperado
                        + ". Só dá para exportar sequence sem buracos; preencha ou faça o mixdown.");
                if (s.PosicaoNaComposicao < esperado)
                    throw new ExportRecusadoException("A trilha " + trilha + " tem pedaços sobrepostos no quadro " + s.PosicaoNaComposicao
                        + " (transição ou efeito). Só dá para exportar cortes secos; faça o mixdown.");
                esperado = s.PosicaoNaComposicao + s.Duracao;
            }
            return l.Where(s => s.Duracao > 0).ToList();
        }

        private static string NomeDe(Segmento s)
        {
            return s.Clipe == null || string.IsNullOrEmpty(s.Clipe.Nome) ? "um clipe" : s.Clipe.Nome;
        }

        private static FontesDeMidia Montar(Asset asset, ArquivoDeMidia video, List<ArquivoDeMidia> audios, IList<string> avisos)
        {
            if (audios.Count > MaximoDeAudios)
            {
                avisos.Add("O material tem " + audios.Count.ToString(CultureInfo.InvariantCulture) + " áudios: só os 8 primeiros serão usados.");
                audios = audios.Take(MaximoDeAudios).ToList();
            }

            TaxaDeQuadros taxa;
            bool df;
            Timecode start, duracao;
            var textoStart = string.IsNullOrEmpty(asset.Start) ? "00:00:00:00" : asset.Start;
            try
            {
                taxa = TaxaDeQuadros.DeCfps(asset.Cfps);
                df = textoStart.IndexOf(';') >= 0;
                start = Timecode.Analisar(textoStart, taxa, df);
                string fim;
                asset.Atributos.TryGetValue("SYSTEM:End", out fim);
                duracao = Timecode.DuracaoDoAsset(start, asset.Duracao, fim);
            }
            catch (FormatException)
            {
                throw new ExportRecusadoException("Timecode do material ilegível: Start='" + asset.Start + "', Duration='" + asset.Duracao + "'.");
            }

            var caminhoVideo = CaminhoDeRede.ParaWindows(video.Caminho);
            if (string.IsNullOrEmpty(asset.Workspace)) asset.Workspace = CaminhoDeRede.Workspace(caminhoVideo);
            return new FontesDeMidia
            {
                Video = caminhoVideo,
                Audios = audios.Select(a => CaminhoDeRede.ParaWindows(a.Caminho)).ToList(),
                Formato = video.Formato,
                Taxa = taxa,
                DropFrame = df,
                Start = start,
                Duracao = duracao,
                Avisos = new List<string>(avisos)
            };
        }

        private static ArquivoDeMidia EscolherVideo(IEnumerable<ArquivoDeMidia> arquivos, string trilha)
        {
            var videos = arquivos.Where(a => a.EVideo).OrderBy(a => a.NumeroDaTrilha).ToList();
            return videos.FirstOrDefault(a => trilha != null && a.Trilha == trilha) ?? videos.FirstOrDefault();
        }

        private static void ExigirOnline(ArquivoDeMidia video, string inicio)
        {
            if (!video.Online || string.IsNullOrEmpty(video.Caminho))
                throw new ExportRecusadoException(inicio + " (" + (video.Status ?? "sem status") + ").");
        }

        private static bool EAudio(ArquivoDeMidia a)
        {
            return a.Trilha != null && a.Trilha.StartsWith("A", StringComparison.Ordinal);
        }

        private static int NumeroDe(string trilha)
        {
            int n;
            return trilha != null && trilha.Length > 1
                && int.TryParse(trilha.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }
    }
}
