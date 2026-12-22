using System;
using System.Linq;
using System.Xml.Linq;

namespace MmIe.Core.Modelo
{
    /// <summary>Um Segment do GetSegmentsFromComposition: um pedaço de uma sequência/mixdown.</summary>
    public sealed class Segmento
    {
        public Asset Clipe;
        public long MarkIn, Duracao, OffsetInicio, PosicaoNaComposicao, DuracaoDaComposicao;
        public string Trilha, FileMob, TrilhaNaComposicao;

        public static Segmento DeXml(XElement segment)
        {
            if (segment == null) throw new ArgumentNullException("segment");

            var descricao = Leitura.Filhos(segment, "AssetDescription").FirstOrDefault();
            return new Segmento
            {
                Clipe = descricao == null ? null : Asset.DeXml(descricao),
                MarkIn = Leitura.Long(Leitura.FilhoTexto(segment, "SegmentMarkIn")),
                Duracao = Leitura.Long(Leitura.FilhoTexto(segment, "SegmentDuration")),
                OffsetInicio = Leitura.Long(Leitura.FilhoTexto(segment, "SegmentStartOffset")),
                PosicaoNaComposicao = Leitura.Long(Leitura.FilhoTexto(segment, "CompositionPosition")),
                DuracaoDaComposicao = Leitura.Long(Leitura.FilhoTexto(segment, "CompositionDuration")),
                Trilha = Leitura.FilhoTexto(segment, "SegmentTrack"),
                FileMob = Leitura.FilhoTexto(segment, "SegmentFileMOB"),
                TrilhaNaComposicao = Leitura.FilhoTexto(segment, "CompositionTrack"),
            };
        }
    }
}
