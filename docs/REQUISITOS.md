# OBJETIVO
Criar do zero uma aplicação desktop para gerenciar arquivos em um servidor de vídeo Avid AirSpeed, usando FTP como mecanismo de transferência e de consulta. A aplicação lista os arquivos do AirSpeed via FTP, mostra nomes e metadados, cruza essas informações com outra fonte (pasta local, outro FTP ou CSV) e permite transferir arquivos (upload/download). Ao final, publicar tudo no repositório Git com build automático, para que eu baixe um .exe pronto e teste.

# DOCUMENTAÇÃO
A documentação do Avid AirSpeed está na pasta /docs do repositório (PDFs e/ou textos).
- Leia TODA a pasta /docs antes de escrever código.
- Dela, extraia: como o FTP do AirSpeed funciona (porta, modo passivo/ativo, estrutura de diretórios, formato da listagem, convenção de nomes de arquivo/clipes, comandos suportados), onde ficam os metadados e como obtê-los.
- Gere docs/ANALISE.md resumindo o que encontrou e listando as dúvidas e suposições. Se algo não estiver na documentação, NÃO invente: marque como "a confirmar" e isole atrás de uma interface para eu ajustar depois.

# AMBIENTE-ALVO (RESTRIÇÃO CRÍTICA)
- Windows 7, com apenas o .NET Framework 4.0.30319 instalado. Sem IDE, sem Visual Studio, sem Node, sem Python.
- Alvo: .NET Framework 4.0 (TargetFrameworkVersion v4.0), C# 4.0.
- PROIBIDO: async/await, Task.Run com async, interpolação de string ($""), operador ?., nameof, expression-bodied members, `out var`, qualquer sintaxe C# 5/6/7+, e pacotes NuGet que exijam .NET 4.5+.
- Para concorrência use BackgroundWorker ou Thread/ThreadPool, sempre atualizando a UI via Invoke/BeginInvoke.
- Use somente a BCL do .NET 4.0: System.Net.FtpWebRequest, System.Windows.Forms, System.Xml, System.Security.Cryptography (ProtectedData/DPAPI) etc.
- Interface: Windows Forms (sem WPF, para máxima compatibilidade).
- O executável deve rodar em um Windows 7 limpo, sem instalador, sem dependências externas além do .NET 4.0. Se algum DLL extra for inevitável, justifique e deixe-o na mesma pasta.

# FUNCIONALIDADES

1. Conexão FTP
   - Cadastro de perfis de conexão (nome, host, porta, usuário, senha, passivo sim/não, timeout).
   - Senha protegida com DPAPI (ProtectedData), nunca em texto puro.
   - Botão "Testar conexão".

2. Navegação e consulta
   - Árvore e grid com os arquivos do servidor: nome, tamanho, data de modificação, tipo/extensão e demais metadados que a documentação indicar.
   - Parser robusto de listagem: tente MLSD primeiro; se não houver, faça fallback para LIST (formato Unix e formato DOS/IIS). Use SIZE e MDTM quando necessário.
   - Filtro e busca por nome (contém, prefixo, regex), ordenação por coluna, atualização manual.

3. Cruzamento (cross-check)
   - Comparar a listagem FTP do AirSpeed com uma segunda fonte: pasta local, outro perfil FTP ou arquivo CSV.
   - Chave de comparação configurável (nome exato, nome sem extensão, nome + tamanho).
   - Resultado em 4 grupos: só no AirSpeed, só na outra fonte, em ambos e iguais, em ambos mas divergentes (tamanho/data).
   - Exportar o resultado para CSV (separador ';', UTF-8 com BOM, compatível com Excel pt-BR).

4. Transferência
   - Upload e download com fila, barra de progresso, cancelamento e retomada (REST) quando o servidor suportar.
   - Conferência de tamanho ao final de cada transferência e log do resultado.
   - Respeitar as particularidades do AirSpeed descritas na documentação (por exemplo, não mexer em arquivos em gravação/uso).

5. Segurança operacional
   - Nenhuma operação destrutiva (apagar/renomear/sobrescrever) sem confirmação explícita.
   - Modo "somente leitura" nas configurações, ativado por padrão na primeira execução.

6. Log
   - Arquivo de log em texto na pasta da aplicação (rotação simples por dia) e painel de log na UI.

# ARQUITETURA
Separe em camadas, em projetos ou pastas distintos:
- Core: modelos (FileEntry com Metadata em dicionário), interfaces IFtpClient e IMetadataProvider, motor de cruzamento (sem dependência de UI, testável).
- Infra: implementação FTP com FtpWebRequest, parsers de listagem, persistência de perfis (XML ou INI).
- UI: Windows Forms.
- Tests: testes de unidade do parser de listagem e do motor de cruzamento (NUnit 2.x ou MSTest compatível com net40; se complicar, um console runner próprio simples).
Deixe a obtenção de metadados atrás de IMetadataProvider, para eu trocar a fonte (campos do FTP, arquivo sidecar, parsing de MXF etc.) conforme a documentação.

# BUILD E ENTREGA (SEM IDE)
1. Crie um projeto .csproj compatível com net40 (pode ser SDK-style com Microsoft.NETFramework.ReferenceAssemblies, ou formato clássico).
2. Crie build.bat que compile usando o msbuild/csc do próprio .NET 4.0 (C:\Windows\Microsoft.NET\Framework\v4.0.30319\), para eu poder compilar na minha máquina sem IDE caso precise.
3. Crie um workflow do GitHub Actions (.github/workflows/build.yml) em runner windows-latest que compile em Release, rode os testes e publique o .zip (exe + dependências + config de exemplo) como artefato e como GitHub Release a cada tag vX.Y.Z.
4. README.md em português com: o que faz, requisitos, como baixar o .zip, como configurar o primeiro perfil, como compilar localmente com build.bat, e limitações conhecidas.
5. .gitignore apropriado para .NET.
6. Faça commits pequenos e com mensagens claras, dê push na branch main e crie a tag v0.1.0. Informe o link do repositório e da Release.

# CRITÉRIOS DE ACEITE
- O .zip da Release abre e executa em Windows 7 com .NET 4.0, sem instalar nada.
- Conecta em um FTP, lista arquivos com metadados e exporta CSV.
- Cruzamento entre FTP e pasta local funciona e é coberto por testes.
- Nenhum recurso de linguagem acima do C# 4 no código.

# COMO TRABALHAR
- Primeiro entregue um plano curto (arquitetura + lista de dúvidas) e a ANALISE.md; em seguida implemente.
- Sem dados reais do meu ambiente, crie um servidor FTP fake (ou modo "simulado") para demonstração e testes.
- Nunca grave credenciais reais no repositório. Use config.example.xml.
- Ao terminar, liste o que ficou como "a confirmar" por falta de informação na documentação.