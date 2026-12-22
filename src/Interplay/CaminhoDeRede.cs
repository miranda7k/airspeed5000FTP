namespace MmIe.Core.Export
{
    /// <summary>Converte caminhos do Interplay (//servidor/...) para caminhos do Windows (\\servidor\...).</summary>
    public static class CaminhoDeRede
    {
        /// <summary>Trata '/' e '\' como separador; //isis/Jornalismo/Avid MediaFiles/x.mxf vira \\isis\Jornalismo\Avid MediaFiles\x.mxf.</summary>
        public static string ParaWindows(string filePath)
        {
            return filePath == null ? null : filePath.Replace('/', '\\');
        }

        /// <summary>Workspace = segundo segmento do UNC (\\isis\Jornalismo\... vira Jornalismo); o resto vira "".</summary>
        public static string Workspace(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                return "";
            }
            var caminho = ParaWindows(filePath);
            if (!caminho.StartsWith("\\\\", System.StringComparison.Ordinal))
            {
                return "";
            }
            var partes = caminho.Substring(2).Split(new[] { '\\' }, System.StringSplitOptions.RemoveEmptyEntries);
            return partes.Length >= 2 ? partes[1] : "";
        }
    }
}
