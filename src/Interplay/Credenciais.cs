namespace MmIe.Core.Interplay
{
    /// <summary>Usuário e senha do Interplay. A senha só fica na memória.</summary>
    public sealed class Credenciais
    {
        public Credenciais(string usuario, string senha)
        {
            Usuario = usuario;
            Senha = senha;
        }

        public string Usuario { get; private set; }
        public string Senha { get; private set; }

        public override string ToString()
        {
            return Usuario;
        }
    }
}
