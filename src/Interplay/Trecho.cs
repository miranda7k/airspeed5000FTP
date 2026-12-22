namespace MmIe.Core.Tempo
{
    /// <summary>Trecho a exportar, em quadros desde o começo do arquivo.</summary>
    public sealed class Trecho
    {
        public long QuadroInicial;   // 0 = início do clipe
        public long Quadros;         // tamanho
        public bool Inteiro;         // sem IN e sem OUT
        public double SegundosIniciais, Segundos;
    }
}
