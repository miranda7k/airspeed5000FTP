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


## Correção v0.2.2
45 verificações unitárias aprovadas, incluindo RETR sem tamanho, progresso/ETA com total estimado da listagem, estimativa ultrapassada, total desconhecido, retomada e arquivo vazio. Seis verificações FTP passaram. O smoke de UI passou recebendo 1 MiB embora o inventário de teste informe 500.000 bytes; o arquivo foi finalizado com sucesso e a barra terminou em 100%. A comparação de tamanho pós-transferência foi removida para upload e download. Erros de transporte e cancelamentos continuam interrompendo a operação. Compilação C# 4/net40 aprovada; sem teste no AirSpeed real nesta sessão.


## Revisão v0.2.3
Veja [REVISAO-v0.2.3.md](REVISAO-v0.2.3.md): defeito de upload cancelado reproduzido e corrigido; paginação antes dos metadados; proteção do destino local. Passaram 56 verificações unitárias/concor­rência, 17 FTP, 57 API/MLSD e smoke de UI com recuperação da fila. Permanecem as limitações de Windows 7 e AirSpeed real.


## Correção v0.2.4
62 verificações unitárias aprovadas. Casos novos confirmam consulta direta do ID extraído de 0_162.mxf antes de GetClipList, ausência de consultas duplicadas, preservação dos nomes se a listagem falhar e separação entre Name, Video ID e arquivo técnico. Smoke WinForms em duas abas aprovado contra API que recusa GetClipList mas responde GetClipData; verificou explicitamente textos de Nome, ID e Tipo nas células, detalhes e transferências. Esta reprodução usa respostas sintéticas, sem acesso ao equipamento real.


## Automação e interface v0.3.0

- Compilação de aplicativo, runner de testes e smoke de UI com C# 4 e referências oficiais net40: aprovada. Logo PNG/ICO incorporado; executável sem dependências novas.
- 90 verificações unitárias/concor­rência aprovadas. Casos novos: SH*EXIB, *SD*, diferenciação Name/Video ID, gravação em andamento/concluída, estado desconhecido, ativação com/sem acervo existente, metadados tardios, serialização de regras/histórico, reutilização de ID com nova criação, regras sobrepostas, prioridade do nome FTP de ID interno, isolamento de perfis, deduplicação e três tentativas com intervalo.
- 57 verificações API/MLSD e 17 FTP aprovadas contra fixtures locais, incluindo upload/download/REST, cancelamento e resposta final de falha.
- Smoke gráfico aprovado: dois servidores, metadados via GetClipData quando GetClipList falha, fila com falha e recuperação, download automático efetivo, ausência de repetição na consulta seguinte, regra que não aparece no outro perfil e destino local existente preservado.
- Inspeção visual em Mono/Xvfb: inventário, aba Automação e editor de regra, incluindo teste de padrão. Capturas UI-v0.3.0.png e AUTOMACAO-v0.3.0.png usam apenas dados sintéticos. As áreas livres das abas e as barras de progresso possuem pintura própria escura.

Não validado contra AirSpeed real nem Windows 7 nesta sessão. A interpretação dos valores textuais de IngestStatus/TransferStatus ainda requer confirmação do XML real; códigos desconhecidos não são tratados como conclusão. Decoração da janela e seletores nativos seguem as capacidades do Windows. O resultado do GitHub Actions/Release deve ser conferido separadamente.


## Protocolo, inventário e nomes v0.3.1

Compilação C# 4/net40 aprovada. Passaram 105 testes unitários, 60 verificações API/MLSD e 17 FTP. Casos novos exercitam respostas FTP válidas 120→220, EPSV com delimitador alternativo, conclusão 250, login 530, SIZE já presente e MDTM não suportado; nomes de download, extensão, caracteres inválidos, nomes reservados do Windows, colisões e migração de trabalhos falhos antigos.

Três testes gráficos passaram em Mono/Xvfb: fila/automação salvando com Name da API; aparecimento de novos clipes FTP e API em gravação durante um download limitado a 64 KiB/s (com seleção preservada); login recusado pausando consultas, automação e fila. Esses testes fazem parte do workflow Windows. A fixture cria o clipe novo no teste live, que deve ser executado depois da suíte API para manter a contagem inicial de IDs.

A falha específica de protocol violation relatada pelo usuário ainda não foi reproduzida com sua resposta real; os testes comprovam os cenários sintéticos acima. Não houve teste no AirSpeed real nem Windows 7 nesta sessão.


## Correção orientada pelo log v0.3.2

O log fornecido registra falha de protocolo em MDTM às 18:07:58, respostas FTP incompletas repetidas durante atualização/automação e resposta GetClipList sem estrutura reconhecida. Não registra código 530; registra download concluído às 18:11:54. O log antigo não permite determinar a etapa das desconexões nem o formato XML recebido. O arquivo operacional não foi incorporado ao repositório.

A atualização deixou de executar SIZE/MDTM extras por arquivo. Erro de leitura/formato do canal de controle MLSD passa a identificar a etapa e acionar LIST em conexão nova, sem aceitar lista parcial. O fallback permanece no perfil apenas durante a sessão e não contorna 530/532. QUIT encerra a sessão autenticada; os temporizadores de consultas compartilham o intervalo após falha. XML com namespaces é aceito; estrutura desconhecida é diagnosticada por nomes de elementos/atributos, sem valores.

Compilação C# 4/net40 e 109 testes unitários aprovados. 66 verificações API/FTP-listagem aprovadas, incluindo conexão encerrada no MLSD e nas boas-vindas, fallback persistente entre consultas, diagnóstico por etapa e listagem repetida sem tocar em MDTM/SIZE incompatíveis. 17 testes de transferência aprovados. Os três testes gráficos passaram: fila/automação, atualização durante download e pausa por login recusado. Permanecem necessárias a verificação no AirSpeed real e a confirmação da estrutura GetClipList do equipamento.


### Reprodução conjunta da falha de automação (v0.3.2)

Foi acrescentado o smoke `automation-recovery`: a primeira atualização FTP funciona; a conexão é encerrada na consulta MLSD da automação; GetClipList retorna XML válido mas sem ClipList/GetClipList; GetClipData continua disponível. Sem mudar o código do aplicativo da v0.3.2, o teste confirmou fallback para LIST, obtenção de metadados por consulta direta, download de 1 MiB com o nome da API, persistência do histórico e nenhuma repetição na próxima consulta. O caso foi adicionado ao workflow para impedir regressões.

A consulta direta do ZIP da v0.3.2 e da página Actions retornou HTTP 404 nesta sessão; isso não permite distinguir recurso ausente de restrição de acesso ao repositório. Não foi comprovada a disponibilidade do artefato remoto. O log operacional recebido não contém a identificação de início `AirSpeed FTP v0.3.2`; esta identificação deve ser conferida na execução no equipamento, sem presumir qual binário está atualmente em uso.


## ClipInfo e diagnóstico da automação v0.3.3

O novo log identifica explicitamente a v0.3.2 e mostra a estrutura `AMS > Reply @Status > TotalClips > NumClips > ClipInfo > Clip @ID ...`. O parser anterior recusava esse formato. O fallback MLSD → LIST aparece no log, sem falha de login ou transferência registrada nesse arquivo. A ausência de metadados pode impedir regras por Nome/Video ID; o log não contém valores XML nem as opções das regras para atribuir todas as exclusões à mesma causa.

O parser passou a aceitar ClipInfo, contagens em elementos irmãos e paginação curta quando TotalClips anuncia mais resultados. Páginas válidas anteriores a uma falha continuam aproveitadas; metadados malformados de um clipe não descartam os seguintes. A consulta direta dos nomes FTP numéricos permanece disponível.

A automação ganhou diagnóstico por regra, sem download nem alteração de baseline, e uma ação explícita para incluir existentes somente na regra selecionada. Há motivos distintos para acervo excluído, ausência de API/FTP, padrão diferente, estado de gravação não confirmado, concluídos e tentativas pendentes. O inventário registra contagens e associações.

Compilação C# 4/net40, 126 verificações unitárias, 66 verificações API/listagem e 17 transferências FTP aprovadas. Os cinco smokes gráficos passaram: fila/automação e isolamento, descoberta durante download, pausa de login recusado, recuperação MLSD/GetClipList e ClipInfo com inclusão de existentes. Os novos casos cobrem ClipInfo, namespaces, contagens inconsistentes, páginas curtas, resposta maior que o limite solicitado, falha posterior de paginação, metadados inválidos e motivos de exclusão da automação.

O smoke `clip-info` usa TCP/FTP locais e uma API sintética com o formato observado no log: o servidor limita páginas a 20 apesar da solicitação de 50. Um arquivo FTP sem ID no nome só pode ser associado por GetClipList + GetClipData. O teste confirma diagnóstico de existente excluído sem efeitos colaterais, inclusão pela ação da interface, download efetivo de 4.096 bytes pelo Name da API e ausência de duplicação na consulta seguinte.

A captura AUTOMACAO-v0.3.3.png mostra o painel real em Mono/Xvfb, com dados sintéticos, após executar Diagnosticar. As fixtures reproduzem a estrutura registrada, com valores sintéticos. Não houve acesso ao AirSpeed real nem execução em Windows 7 nesta sessão. Os valores reais de IngestStatus/TransferStatus ainda precisam ser observados; estados desconhecidos não são considerados conclusão. A publicação do artefato depende do sucesso do workflow Windows no GitHub.

## Fila concorrente e IngestStatus Done v0.4.0

A fila passou a ter trabalhadores independentes, prioridade para pendentes, pausa/reinício, cancelamento e remoção individuais, limpeza de finalizados e seleção de 1–4 simultâneas por perfil. O limite global permanece quatro; a vaga e a reserva do destino são liberadas somente após encerrar o trabalhador. O padrão é uma transferência. Pausar encerra a conexão e continuar reinicia do começo, preservando o parcial até esse reinício. Cancelamento/remoção manual de um item automático exige rearmamento explícito e não gera reenvio espontâneo pela próxima consulta.

IngestStatus Done agora libera a gravação, sem veto por TransferStatus. Estados de conclusão já suportados continuam aceitos. Pastas e Só na API foram retirados da navegação; o caminho configurado no perfil continua sendo usado.

- Compilação C# 4 com referências oficiais net40: aprovada; sem dependências novas para FTP. A prévia usa o FFmpeg portátil opcional.
- 132 verificações unitárias aprovadas: incluindo Done com TransferStatus Transferring, Recording com TransferStatus Done, apresentação de Done como concluído, deduplicação de pausados e bloqueio de reentrada de removidos.
- 66 verificações API/listagem e 17 FTP aprovadas.
- Seis testes gráficos aprovados: fila/automação/isolamento de perfis, atualização durante download, login recusado, recuperação MLSD/GetClipList, ClipInfo e fila concorrente.
- O cenário ClipInfo foi alterado para IngestStatus Done + TransferStatus Transferring e continuou baixando o arquivo pelo nome da API uma única vez.
- O cenário queue verifica duas transferências efetivas, clique nas células Pausar/Remover, cancelamento individual sem parar o outro item, preservação de parcial, reinício conferido byte a byte, prioridade alta antes de baixa, limpeza sem remover pausados, limite global de quatro entre abas e liberação das vagas após cancelar.
- A captura UI-v0.4.0.png usa a interface real em Mono/Xvfb, com dados e servidor locais sintéticos.

Não testado no AirSpeed real nem em Windows 7 nesta sessão. A capacidade de concorrência depende do equipamento e de outros clientes. Upload pausado/cancelado pode deixar um arquivo parcial remoto; continuar reinicia o envio, sem exclusão remota adicional. A fila manual e suas prioridades são da sessão; o histórico da automação e o limite por perfil persistem. A publicação do ZIP depende do workflow Windows do GitHub.


### Prévia FTP antes do download — v0.4.0

A prévia usa RETR limitado a 8 MiB, interrompendo a conexão ao atingir o teto. O trecho local é passado ao FFmpeg, sem URL nem senha. A extração limita tempo e paralelismo; os temporários são removidos e o JPEG de 320×180 fica em cache. Não há fallback para baixar toda a mídia nem comandos de alteração do AirSpeed. O decoder é opcional, fornecido separadamente pelo seu distribuidor; não foi incluído no ZIP do aplicativo.

O teste criou um MXF MPEG-2 4:2:2 de aproximadamente 18 MiB. O cliente recebeu só 8 MiB, conferiu esse prefixo byte a byte e extraiu um quadro. Oito verificações passaram: limite de leitura, correspondência do trecho, imagem válida, cache reutilizado, invalidação por tamanho, mídia inválida, limpeza dos temporários e cancelamento antes de iniciar. O teste gráfico confirmou imagem no painel e ImageKey da linha, ausência de download na fila, reutilização imediata do cache, troca de seleção sem imagem trocada e cancelamento ativo em FTP lento. A captura THUMBNAILS-v0.4.0.png também confirma o desenho efetivo da miniatura na linha (a lista usa pintura própria).

A extração local usou FFmpeg 7.1.5/Linux. O workflow Windows foi estendido para usar o pacote portátil 4.4.1 do fornecedor, com SHA-256 fixado, gerar o MXF e repetir os testes de backend e interface. O pacote foi acessado e seu hash verificado nesta sessão; o executável Windows não foi executado localmente. Permanecem não verificados o Windows 7 real, o resultado remoto do workflow e outros codecs/estruturas MXF dos AirSpeeds.

## Montar e Publicar • ensaio local sem mudança de versão

Linux, Mono 6.12, Xvfb, FFmpeg/ffprobe 7.1.5 e pyftpdlib 2.2.0. Compilação Release dos três projetos com xbuild, C# 4 e alvo v4.0. Conferida a cópia de xdcam.xml para bin/Release.

* 141 verificações no runner sem argumentos, incluindo geração de comando, prefixo, nome inválido, limite de entradas, perfil e exclusão de sentidos FTP.
* Regressão com fixture em loopback aprovada. 66 verificações API/MLSD, 17 FTP, 8 miniaturas e UI integration, live, auth, automation-recovery, clip-info, queue e thumbnail.
* Após compilar, execute `bash tests/render.sh` em Linux com mono, ffmpeg e ffprobe no PATH. As duas fontes sintéticas são 640 × 360 a 25 fps com mono e 360 × 640 a 24 fps com duas faixas mono. Testado mapeamento invertido, rejeição de MP4 no validador, cancelamento pelo progresso e nova geração com barras e com PNG vermelho em retângulo 1280 × 720. Duração total verificada com tolerância de 0,1 s. A validação do arquivo confere UL OP1a, codec, perfil, pixel, tamanho, taxa nominal, cadência, ordem dos campos e PCM estéreo 48 kHz. Não foi feita medição independente do áudio ou análise visual de cada campo.
* Com uma instância nova de `python tests/fixtures/server.py` e Xvfb disponível, execute `bash tests/render.sh --publish`. A UI rejeitou perfil somente leitura. GetClipList/GetClipData identificaram VIDEO0_88 preexistente e o prazo expirou sem falso positivo. A confirmação automatizada conferiu destino e nome, o upload passou pela fila, o histórico foi escrito e SYNTH01 apareceu como 0_9901. Essa associação é exclusiva da fixture sintética. Reinicie a fixture para repetir.

Faltam Windows 7, build.bat e Actions no Windows, distribuição portátil de FFmpeg/ffprobe usada em produção, caminhos UNC com permissões reais, teste com imagens da emissora, referência MXF aceita, níveis e canais do áudio, importação FTP e playout físico. Seguir [o roteiro de pesquisa](PESQUISA.md). Interplay, proxy e MOS permanecem sem implementação.

## Ferramentas integradas e pasta de exportação

A versão do Actions executa tests/embedded.ps1 no Windows para extrair as ferramentas do binário compilado, conferir os hashes, executar ambas e examinar um MXF sintético. A compilação local padrão aceita ferramentas externas. Windows 7 em máquina física permanece a validar.

Integração por arquivo conforme miranda7k/interplay-explorer, revisão d72eebd, Configuracao.cs e PainelDeExport.cs. O runner chegou a 144 verificações com configuração sintética UTF-8 com BOM, caminho local, UNC e rejeição de URL. Acesso à rede da emissora e uso com exportações reais permanecem a validar.

## Montagem sequencial e memória

Ensaio comparativo no Linux com Mono e FFmpeg 7.1.5. Três entradas iguais de 5 s, testsrc2 H.264 ultrafast 1280×720 a 25 fps, seno mono, PNG sólido 1920×1080 com área de 1280×720. Medidos tempo de parede e máximo RSS dos processos filhos (getrusage RUSAGE_CHILDREN com um processo Mono por execução, incluindo os filhos aguardados). Um ensaio por versão, sem FTP e sem a interface.

| Versão | Pico KiB | Tempo | Duração MXF |
| --- | ---: | ---: | ---: |
| 978dbfc | 3.090.996 | 13,93 s | 14,982 s |
| Sequencial | 191.988 | 7,44 s | 15,015 s |

A redução observada não estabelece um teto universal nem reproduz o equipamento do operador. Verificar em máquina de teste os cortes entre clipes, a ordem, a continuidade de áudio e vídeo, o uso de disco, o consumo total e os tempos com material real antes de usar em produção. O runner de render verifica cancelamento, duas fontes sem fundo e três com fundo, ordem das etapas, duração total, perfil e limpeza. O Actions usa os programas extraídos do EXE para esse ensaio com MP4 e MXF sintéticos.

### Falha de alocação durante a conversão

Em Linux, tests/render.sh simula a primeira falha de FFmpeg com a mensagem de alocação e um arquivo parcial. A segunda execução exige a remoção do parcial, usa o FFmpeg real no modo econômico e verifica o MXF e sua duração. O runner com 148 verificações diferencia esse erro de falha genérica de filtro. O ensaio no Windows em tests/embedded.ps1 executa diretamente o comando econômico e valida o resultado.

Ensaios locais de clipe único com fundo em 1920×1080 incluíram 4K H.264 10 bits, vertical 1080×1920 e 720p. No 4K progressivo sintético de dois segundos, o pico amostrado a cada 100 ms passou de 386 para 325 MiB. As fontes sintéticas não reproduziram espontaneamente o erro relatado na estação.

## Revisão da publicação e dos testes de MXF

No Linux, os três projetos compilaram com Mono/xbuild e 159 verificações unitárias passaram. Os arquivos sintéticos de 25p com 27, 28 e 32 quadros (1,08, 1,12 e 1,28 s) produziram 104 quadros após arredondamento por trecho. O idet multiquadro mediu 96 TFF, zero BFF e oito progressivos. O teste exige TFF em mais da metade e no máximo um BFF, além de 104 ± 1 quadros decodificados. O render com fundo usa cópia local após renomear a imagem original. Conferidos DF e NDF e tolerância de um quadro. O XML sintético sem bit_rate resulta em aviso. Taxa presente incorreta e duração divergente são rejeitadas.

Para repetir em Linux, execute bash tests/render.sh e, com a fixture iniciada, mono bin/Release/AirSpeedFTP.Tests.exe publication. A fixture de publicação proíbe consultar um ID antigo e simula novo Video ID, nome compatível com Blind Import, nenhum ID novo e falha de API. Cinco verificações passaram. O teste de interface publish confere a pasta exclusiva de envio. Na inicialização, arquivos antigos sem marcador de propriedade ficam preservados por segurança.

O fluxo Windows executa build.bat, recompila com as referências net40, testa os binários integrados 4.4.1, roda o comando render para 25p mono, retrato 9:16 a 59,94p com duas faixas e MXF sem áudio, usa o idet e testa FTP e API em loopback. Os testes automatizados não homologam Windows 7 físico, armazenamento de rede da emissora, aceitação e reprodução no AirSpeed, atribuição de Video ID, modo da pasta, timecode no playout nem outras versões do ffprobe (inclusive 6.1 real).
