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

## v0.5.0 • Montar e Publicar: timeline, prévia e conversão por trechos

Compilado com C# 4 contra as referências oficiais net40 (Mono `mcs -langversion:4`). Passaram 162 testes unitários, 66 verificações API/MLSD, 17 FTP, 8 de thumbnail e os sete smokes gráficos em Mono/Xvfb (integration, live, auth, automation-recovery, clip-info, queue, thumbnail), além do smoke de publicação ponta a ponta pela nova timeline (montagem, FTP e novo ID `0_9901`).

Novos casos: plano por trecho (escala antes da cadência, GOP fechado, áudio ancorado ao relógio do vídeo), 60p como campos reais, 1080i59,94 TFF sem reescala, BFF recomposto, entrada/saída, 12 vídeos sem deriva de amostras, recusa acima de 60, lista do concat com apóstrofo, leitura de VFR/rotação/HLG/offset de áudio de um iPhone a partir do XML do ffprobe. `render` monta quatro trechos (um cortado, um em retrato com duas faixas) com e sem fundo, valida o MXF e reproduz a prévia até o fim, em ordem, em tempo real, com medidor e pausa.

Medições com FFmpeg 6.1 em 4 núcleos: três fontes 4K HEVC 10 bits (30 s) passaram de 20,6 s e 1,36 GB de pico para cerca de 15,7 s e 523 MB por processo, constante; seis fontes mistas (47,5 s de programa) levaram 18,4 s com 2 processos. Fonte com áudio 278 ms atrasado: desvio entre flash e bipe de 281 ms no plano antigo e 3 ms no novo.

Não verificado nesta sessão: FFmpeg 4.4.1 portátil (o passo novo do workflow Windows cobre render, junção e prévia com ele), saída de som winmm real (o Linux usa o relógio do sistema), Windows 7, fontes de iPhone reais e aceitação do MXF juntado pelo AirSpeed.


## v0.6.0 • Ingest de cartão, check-in MultiRez e botões por função

Tudo abaixo rodou no runner Windows do GitHub Actions, com dados sintéticos.

- 213 verificações unitárias. As novas cobrem: vetores de referência do xxHash64; cópia dupla para dois destinos com conteúdo, data e pastas vazias preservados; releitura fora do cache do Windows; um único bit alterado reprova só o destino afetado; repetir copia só o que faltou; cancelar nunca vira "Verificado"; recusa de pasta com outro conteúdo e de destino no próprio cartão; conferência posterior; `.xxh` e MHL lidos de volta; caminhos que sairiam da pasta recusados.
- Check-in contra um AirSpeed simulado: pasta que faz tudo sozinha, pasta que precisa de `CreateProxy` e `Transfer` (pedidos uma única vez), falha de transferência, perfil em Somente leitura e ID já existente.
- Janela real: cartão, pausa, verificação, envio de dois clipes, histórico e servidores, com captura de cada etapa.

Revisão do código, corrigido nesta versão: `profiles.xml` danificado impedia o programa de abrir (agora há cópia anterior e o arquivo ruim é guardado); erro inesperado numa tela fechava o programa; pastas temporárias de conversão ficavam para sempre após uma queda; listas piscavam; caixas de seleção não mostravam o estado com clareza; abas tentavam se redesenhar com a janela já fechando.

Não validado: AirSpeed e Interplay reais, cartões e leitores físicos, Windows 7. A API simulada segue o guia da Avid, não uma captura do equipamento.

## v0.7.0 • MM Central

O programa passou a se chamar MM Central (`MMCentral.exe`). Os dados do operador continuam em `%LOCALAPPDATA%\AirSpeedFTP`, para não perder servidores e senhas já cadastrados.

O check-in pelo AirSpeed da v0.6.0 foi removido: os AirSpeeds são caixas de gravação separadas e os cartões vão para o ISIS. O ingest copia e verifica em qualquer destino montado. ISIS real e registro no Interplay: ainda não configurados nem testados.

## v0.8.0 • Interplay, outra ISIS, enquadramento e conversão mais rápida

- 239 verificações unitárias, 68 de API/MLSD e 17 de FTP. O nome do clipe é gravado e lido de volta em uma API simulada, e recusado em Somente leitura.
- Interplay simulado por HTTP e mídia MXF OP-Atom gerada na hora: login, reserva, busca, master clip com quatro áudios separados, sequence com três cortes, reprodução, exportação e transferência completa. Uma resposta perdida no check-in não provoca repetição nem exclusão.
- Conversão medida em Linux com 4 processadores: 60 s de 1080p60 H.264, de 40,1 s para 27,1 s; 60 s já no formato de saída, de 29,8 s para 0,9 s; 15 s de 4K HEVC praticamente igual. Áudio idêntico ao da versão anterior.

Não validado: Interplay, ISIS e AirSpeed reais, `SetClipData` em equipamento e Windows 7.

## v0.9.0 • Check-in no Interplay pela aba Ingest

- O AAF é escrito em C#, sem DLL nem Python. O dicionário embutido (`assets/aaf-base.gz`) foi extraído de um arquivo do pyaaf2 1.7.1 (licença MIT), que também serve de leitor independente nos testes (`tests/fixtures/check_aaf.py`): identificadores, durações, trilhas, timecode e descritores batem com os que ele deduz da própria mídia. No Windows, o AAF também é aberto pelo armazenamento estruturado do sistema.
- `MMCentral.Tests.exe checkin <ffmpeg>` faz o caminho completo contra um Interplay simulado: vídeo de celular em pé, com cadência variável; 59,94p com quatro canais, conferidos pela frequência; 25p sem áudio; XDCAM no formato da emissora, com vídeo idêntico ao original. Também cancela no meio, recusa, repete, perde a resposta e verifica sem reenviar.
- `MMCentral.UiTests.exe checkin <ffmpeg> <vídeo> <pasta>` percorre as janelas, do cartão copiado ao clipe online.
- O FFmpeg sorteia só 32 bits para os identificadores do MXF. Com milhares de clipes, dois poderiam ficar iguais e o Interplay ligaria o clipe à mídia errada. O programa grava identificadores próprios e confere a troca.

Não validado: CheckInAAF em Interplay real, gravação em ISIS, indexação, Media Composer, cartões P2 reais e Windows 7.

## v0.10.0 • Vários Interplays, painéis ajustáveis e sequences com espaço vazio

- Sequence com buraco no começo, no meio e no fim, e com um pedaço sem clipe: cortes conferidos quadro a quadro. Uma exportada em MXF teve o preto e o silêncio medidos no arquivo final, nos instantes esperados. Transição e segunda trilha continuam recusadas.
- Teste de tela com dois Interplays simulados conectados juntos: o buraco reproduz sem parar, e material dos dois entra na mesma timeline. Fechar uma conexão não muda a outra nem a timeline.
- Telas conferidas em 1280 × 820 e no mínimo de 1024 × 700.

Não validado: como um Interplay real descreve o espaço vazio (faltando na lista ou como pedaço sem clipe; os dois casos são aceitos), duas conexões a sistemas reais e Windows 7.

## v0.10.1 • Check-in recusado com "XML returned from getMetadata is empty"

- Primeiro check-in em sistema real: conversão, gravação na ISIS e conexão funcionaram, e o Interplay recusou o AAF com essa mensagem.
- Defeito encontrado: o pedido saía indentado, com quebras de linha em volta da referência ao anexo (`xop:Include`), que precisa ser o único conteúdo do elemento `AAF`. Um servidor que lê só o primeiro texto recebe um arquivo vazio. O pedido agora sai sem indentação, também na transferência entre ISIS.
- O Interplay simulado passou a recusar do mesmo jeito qualquer coisa em volta da referência. Com o código anterior, o teste falha.
- Check-ins recusados, não enviados ou sem confirmação voltam para a lista ao reabrir o programa. O teste de tela repete um deles e aproveita a mídia já copiada.

Não validado: se esta era a única causa da recusa no Interplay real. Se ela continuar, o próximo suspeito é o conteúdo do AAF, que ainda não foi lido por um componente da Avid.

## v0.10.2 • AAF no molde do Media Composer

- O Interplay real recusou outro clipe com a mesma mensagem, "XML returned from getMetadata is empty".
- O AAF foi comparado com cerca de 35 arquivos públicos gravados pelo Media Composer e pelo Xpress Pro (amostras do otio-aaf-adapter e do SDK da AAF Association). Em quase todos, os arquivos de mídia apontam para um original (importação ou fita), que guarda o timecode; as trilhas de áudio usam a cadência do vídeo; o master clip não tem trilha de timecode e traz `ConvertFrameRate` e `_USER_POS`; a versão declarada é 1.1. O do MM Central terminava no arquivo de mídia. Agora segue esse molde, sem copiar dados de nenhum deles.
- `check_aaf.py` percorre a cadeia nova: master clip, arquivo de cada trilha, original e timecode.
- **Repetir envio** refaz um AAF antigo lendo a mídia que já está na ISIS, sem converter nem copiar. Se a recusa continuar, a repetição seguinte manda o AAF dentro da mensagem; o contrato aceita as duas formas. A linha mostra qual foi usada. Nada disso ocorre sem clicar em **Repetir envio**.
- Na engrenagem da aba Interplay, **Salvar o AAF do clipe selecionado…** grava o AAF que o próprio Interplay entrega, só com leitura.

Não validado: aceitação pelo Interplay real e leitura por um componente da Avid.

## v0.10.3 • AAF em KLV e passagem por Creating

- O Interplay real recusou também o AAF da v0.10.2, com a mesma mensagem.
- Dois AAF que esse mesmo Interplay recebe de um sistema de ingest comercial foram analisados. Eles não são arquivos compostos da Microsoft, como os do Media Composer: são gravados em KLV, como o cabeçalho de um MXF. A cadeia é master clip, um arquivo por trilha e uma fita, que guarda o timecode na trilha 1.
- O AAF do MM Central passou a ter esse formato e essa estrutura. Comparadas classe por classe, as propriedades e a ordem delas são as mesmas, menos três do vídeo e uma do áudio, que dizem em que posição da mídia ficam a essência e o índice de quadros: o significado exato não está documentado, e por isso não são escritas.
- `assets/aaf-base.gz` traz só as definições padrão do formato, com identificadores trocados. Nomes, datas, caminhos e mobs do modelo não entram (`tests/fixtures/aaf_base.py`).
- `check_aaf.py` lê o KLV por conta própria: toda propriedade tem de estar declarada para a classe do objeto; trilhas, identificadores e descritores têm de bater com a mídia.
- A mídia é gravada em `Avid MediaFiles\MXF\Creating`, conferida e movida para a pasta final. A Avid informa que o Media Indexer ignora as pastas `creating` e `temp`, e que até 10 segundos de atraso na notificação de arquivos novos é normal ([Media Indexer not seeing new files](https://kb.avid.com/pkb/articles/en_US/troubleshooting/Media-Indexer-not-seeing-new-files)). Por isso o `CheckInAAF` só sai 15 segundos depois da mudança, e essas pastas não são aceitas como destino.
- **Repetir envio** refaz os AAF recusados antes, com a mídia que já está na ISIS.

Não validado: aceitação pelo Interplay real, indexação na ISIS e abertura no Media Composer.

## v0.11.0 • Mídia com a estrutura da Avid e presets de ingest

- Com a v0.10.3 o Interplay real aceitou o check-in e mostrou o clipe com os caminhos certos, mas a mídia não ficou online.
- Os MXF vinham do FFmpeg, que segue só o padrão SMPTE. Comparados com a estrutura das mídias Avid descrita pelo código aberto [bmx](https://github.com/bbc/bmx) (BBC, licença BSD; nenhum código dele foi copiado), faltavam: dicionários e diretório de objetos da Avid, datas, descritor CDCI com `ResolutionID`, chave da essência da Avid, índice por campo e o master clip do AAF. Essa é a causa mais provável; só o teste no sistema real confirma.
- O AAF também dizia `ResolutionID` 4076, que é 1080p25. O valor de XDCAM HD422 50 Mb/s 1080i59,94 é 4073.
- `AvidMxf.cs` grava agora cada trilha com essa estrutura, copiando o vídeo e as amostras sem recomprimir. Master clip, arquivos e fita têm os mesmos identificadores no MXF e no AAF.
- `check_aaf.py` lê cada MXF por conta própria: partições nos lugares fixos, diretório, propriedades declaradas, identificadores iguais aos do AAF e cada quadro do índice procurado de novo na mídia. Um byte trocado no índice é acusado.
- Vídeo de 130 segundos (3.900 quadros): vídeo e áudio saem idênticos à entrada, e o FFmpeg abre em qualquer ponto o mesmo quadro que abre no arquivo dele.
- Mídia feita por versões anteriores não é reenviada: o vídeo precisa de um novo check-in. **Verificar resultado** continua consultando os clipes antigos.
- Presets: testes de tela salvam, trocam, reabrem e excluem presets, e conferem que a autorização de gravar é pedida de novo.

Resultado no sistema real: o clipe entrou, mas a mídia continuou offline. A v0.11.1 trata disso.

## v0.11.1 • Mídia igual à que a ISIS já deixa online

- O mesmo clipe foi processado pela v0.11.0 e pelo sistema de ingest comercial da emissora, cuja mídia fica online. Os dois conjuntos de MXF foram comparados campo a campo. Esses arquivos não estão no repositório.
- Diferenças da v0.11.0: toda trilha dizia ser a de número 1, e não a posição dela no clipe; faltavam o endereço do arquivo e o lugar do índice; o descritor não tinha o codec nem os dados do MPEG; um rótulo de cor estava com as metades trocadas; o cabeçalho tinha propriedades a mais; o áudio, o índice e o rodapé ficavam em outros lugares. No AAF, faltavam o lugar do índice e o número da trilha era diferente do comercial.
- Prova: com a mesma imagem e os mesmos oito áudios, o vídeo e os áudios do MM Central saem com o mesmo tamanho em bytes, as mesmas partições, o mesmo índice e os mesmos campos na mesma ordem. Só mudam identificadores, datas, nomes, o programa que gravou e a origem, que aqui é uma fita com o timecode, como nos AAF comerciais já aceitos.
- A pasta `Creating` agora fica dentro da pasta de mídia, como no sistema comercial.
- `check_aaf.py` confere as regras novas, inclusive que o descritor do AAF e o do MXF são iguais.
- Não se sabe qual das diferenças deixava a mídia offline: todas foram corrigidas juntas. Clipes de versões anteriores precisam de um novo check-in.

Não validado: mídia online no Interplay real, abertura no Media Composer e Windows 7.

## v0.11.2 • O fluxo do ingest comercial

A mídia continuou offline na v0.11.0. O fluxo do sistema comercial foi conferido no [guia de integração da Telestream](https://www.telestream.net/pdfs/app-notes/Avid_Integration_Guide_V2025.1.pdf).

- **Origem importada, e não fita.** O guia avisa que mídia marcada como fita aparece offline quando o timecode passa de 26 segundos. O clipe testado era exatamente assim: fita, com timecode de 16 horas. O arquivo comercial do mesmo clipe usa importação. O MXF e o AAF agora também usam, e o timecode da câmera é mantido.
- **Oito áudios em todo clipe.** As trilhas que o vídeo não tem vão em silêncio, com a mesma duração, conferidas amostra por amostra.
- **Headframe.** Depois do check-in confirmado, `SetHeadframe` envia um quadro em JPEG de 400 × 300, com faixas pretas para não deformar o 16:9. Se o Interplay recusar, o clipe continua registrado e o motivo aparece na lista.
- **O que o Media Indexer lê.** Quando algo não está online, a linha mostra o status de cada trilha e se o workspace está entre os que o Media Indexer lê (`GetIndexedWorkspaces`, só leitura).
- **AAF comparado.** O operador enviou o AAF que o ingest comercial faz do mesmo clipe. Campo a campo, o nosso é igual; mudam só identificadores, datas, nomes, endereços e o programa que gravou. A única diferença achada, a duração escrita com um dígito de hora em vez de dois, foi corrigida. Esses AAF têm timecode inicial zero, então importação com timecode alto ainda depende do teste real.
- As chamadas novas seguem os esquemas publicados do Interplay Web Services. Os testes usam um servidor simulado.

Não validado: mídia online no Interplay real, resposta real de `SetHeadframe` e `GetIndexedWorkspaces`, abertura no Media Composer e Windows 7.


## v0.12.0 • Vários check-ins ao mesmo tempo

**Confirmado pelo operador no Interplay real com a v0.11.2: clipes online e reproduzindo.** A abertura no Media Composer ainda não foi confirmada.

- Quatro clipes ao mesmo tempo por padrão, de 1 a 6. Depois da cópia, o clipe libera o lugar enquanto espera o indexador e a mídia ficar online.
- Todas as conversões tiram processos de um só limite: três para cada quatro processadores lógicos, com 600 MB ou 1,2 GB livres para cada um. Cada clipe tem ao menos um processo quando há vaga; o que sobra vai para o mais antigo.
- No máximo duas cópias para a ISIS juntas. Os envios ao Interplay saem um por vez, e cada `CheckInAAF` continua sendo enviado uma vez só.
- O espaço em disco é reservado para todos os clipes em andamento; sem espaço, o clipe espera outro terminar.
- Teste com seis juntos, um cancelado e um defeituoso: os outros quatro terminam, cada um enviado uma vez, sem sobras em `Creating` nem em `%TEMP%`.

- Clipes a partir de 10 segundos também são divididos em trechos convertidos em paralelo; antes, só a partir de 20.
- A cópia para a ISIS lê o próximo bloco enquanto grava o anterior. Com 20 ms de atraso simulado em cada lado, 25 MB levam cerca de metade do tempo. O ganho na rede real ainda não foi medido.
- Outra ISIS: pasta do destino conferida antes da cópia, espera pelo indexador antes do check-in, fila livre durante a espera pelo Online e motivo quando a mídia continua offline. Testado de ponta a ponta com Interplay simulado.
- Linhas com quadro do vídeo, etapas e sinal de conclusão; andamento na barra de tarefas do Windows. Só o que muda é redesenhado.

Medição em máquina Linux de 4 processadores, disco local e Interplay simulado, com 4 clipes de 20 s em 1080p59,94 H.264:

| | v0.11.2, um por vez | v0.12.0, um por vez | v0.12.0, quatro juntos |
| --- | --- | --- | --- |
| Sem a espera do indexador | 44,5 s | 32,8 s | 27,3 a 29,2 s |
| Com 15 s de espera por clipe | cerca de 104 s (calculado) | cerca de 93 s (calculado) | 42,8 s |

Com clipes longos o ganho é menor: um só já usa quase todo o processador.

Não validado: transferência entre duas ISIS reais, vários check-ins juntos na ISIS e no Interplay reais, velocidade no computador da emissora, abertura no Media Composer e Windows 7.
