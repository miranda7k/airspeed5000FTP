using System;

namespace MmIe.Core.Tempo
{
    public static class CalculoDeTrecho
    {
        /// <summary>
        /// start e duracao vêm do asset. entrada/saida null = ausentes. Os quadros de entrada/saida são usados como estão
        /// (o chamador lê IN/OUT no modo do asset com Timecode.AnalisarNoModo). Sem wrap na meia-noite.
        /// </summary>
        public static Trecho Calcular(Timecode start, Timecode duracao, Timecode entrada, Timecode saida)
        {
            if (start == null) throw new ArgumentNullException("start");
            if (duracao == null) throw new ArgumentNullException("duracao");

            long inicio = entrada == null ? 0 : entrada.Quadros - start.Quadros;
            long fim = saida == null ? duracao.Quadros : saida.Quadros - start.Quadros;
            long fimDoMaterial = duracao.Quadros;

            if (entrada != null)
            {
                if (inicio < 0)
                    throw new TrechoInvalidoException("O IN (" + Texto(start, entrada) + ") é antes do começo do material (" + start + ").");
                if (inicio >= fimDoMaterial)
                    throw new TrechoInvalidoException("O IN (" + Texto(start, entrada) + ") é depois do fim do material ("
                        + start.Mais(fimDoMaterial) + ") ou igual a ele.");
            }
            if (saida != null)
            {
                if (fim > fimDoMaterial)
                    throw new TrechoInvalidoException("O OUT (" + Texto(start, saida) + ") é depois do fim do material ("
                        + start.Mais(fimDoMaterial) + ").");
                if (fim <= inicio)
                {
                    string ini = entrada == null ? start.ToString() : Texto(start, entrada);
                    throw new TrechoInvalidoException("O OUT (" + Texto(start, saida) + ") precisa ser depois do "
                        + (entrada == null ? "começo do material" : "IN") + " (" + ini + ").");
                }
            }

            Trecho t = new Trecho();
            t.QuadroInicial = inicio;
            t.Quadros = fim - inicio;
            t.Inteiro = entrada == null && saida == null;
            t.SegundosIniciais = inicio / start.Taxa.PorSegundo;
            t.Segundos = t.Quadros / start.Taxa.PorSegundo;
            return t;
        }

        // Mostra o TC no modo do start (quadros são a verdade).
        private static string Texto(Timecode start, Timecode tc)
        {
            return Timecode.DeQuadros(tc.Quadros, start.Taxa, start.DropFrame).ToString();
        }
    }
}
