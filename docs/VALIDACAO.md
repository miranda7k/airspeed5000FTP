# Validação v0.2.0

- Compilação C# 4 com `-nostdlib` e assemblies oficiais Microsoft.NETFramework.ReferenceAssemblies.net40 1.0.3: aprovada.
- 28 verificações unitárias: parsers FTP/XML, IDs internos separados de Video ID, associação de arquivo, paginação de 50+3, rejeição de DTD, XML legado e cálculo de velocidade/ETA: aprovadas.
- Seis verificações API/MLSD em loopback: Initialize, duas respostas GetClipData fragmentadas, lista de IDs, MLSD ativo e fallback LIST: aprovadas. A fixture também devolve busy (ErrNum 4) e interrompe uma conexão para exercitar retry/reconexão.
- Seis verificações FTP: tamanho de upload, inventário, MDTM, download byte a byte, REST byte a byte e cancelamento: aprovadas.
- Smoke de UI em Mono/Xvfb: janela principal, duas abas simultâneas, metadados e detalhes, download real da fixture e monitor com 100%, bytes e tempo positivos: aprovado. O teste foi incluído no workflow Windows.
- Captura `UI-v0.2.0.png`: janela real executada em Mono/Xvfb com dados sintéticos e transferência de loopback. Aparência nativa no Windows pode variar.

Não executados nesta máquina: Windows 7/.NET 4.0, DPAPI no Windows e AirSpeed real. As respostas XML são sintéticas; não foram fornecidos API Guide nem captura real. A hipótese sobre formato da página e Video ID permanece a confirmar. O envio de arquivos MXF válidos ao AirSpeed também exige teste operacional.

O GitHub Actions foi configurado para repetir testes unitários, de integração e smoke de UI no Windows. Seu resultado remoto precisa ser verificado separadamente; o sucesso local não prova publicação da Release.


## Correção v0.2.1
Compilação C# 4/net40 aprovada. 39 verificações unitárias, oito de API/MLSD e seis de FTP passaram. A fixture valida GetPaths=true/GMT=false e inclui arquivos nomeados por Video ID e nome de clipe; os testes confirmam associação e preservação de tamanho. Smoke de duas abas, detalhes e download aprovado. Novos casos cobrem nomes pontuados, prioridade de chaves, ambiguidades, mudanças de cache e caminhos UNC sintéticos. Ainda sem teste em AirSpeed real ou Windows 7.
