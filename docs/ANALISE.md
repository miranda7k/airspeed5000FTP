# Análise técnica — AirSpeed 5000 FTP

## Escopo e fontes
Os treze textos colados são equivalentes após normalizar as quebras de linha; os requisitos consolidados estão em REQUISITOS.md. Os dez PDFs fornecidos e teste88.txt foram preservados em docs. Os PDFs foram extraídos para texto para consulta; esta análise concentra as seções relacionadas ao fluxo solicitado, e não constitui uma especificação oficial do protocolo.

## Evidência documental
- Administrators Guide v2.1, apêndice A, pp. 173–175, e Admin Guide v2.8, pp. 205–208: FTP na porta 21, mídia em `/active/clips`, autenticação obrigatória, sem anonymous; habilitar FTP na página Users. `admin` e `FTP` não são usuários FTP permitidos.
- O servidor exporta MXF OP1A, gerado a partir da representação interna. Mark IN/OUT e reempacotamento de áudio alteram o tamanho exportado. Portanto SIZE/LIST não garantem equivalência byte a byte nem integridade de conteúdo. Divergências devem ser exibidas, nunca apagadas ou tratadas silenciosamente como sucesso verificado.
- v2.8, p. 207: nomes de pastas de destino diferenciam maiúsculas/minúsculas; um destino incorreto pode encaminhar mídia ao disco C: do servidor. Preservar exatamente o caminho informado.
- Os guias e release notes recomendam no máximo quatro transferências simultâneas totais (incluindo shared storage), buffer de 256 KiB e cuidado com recursos de gravação/reprodução. A aplicação deve usar fila serial por padrão.
- README v3.0.19, seção FTP Issues, UDevC00175604: não é suportado FTP Out de um clipe durante FTP In do mesmo clipe. Não assumir que um tamanho estável comprova ausência de uso.
- Há restrições de caracteres de nomes e variações por versão; não converter nomes automaticamente. Os formatos MXF aceitos dependem da configuração/codecs do equipamento.
- Remote Console documenta inventário e informações de clipe, sem estabelecer que esses campos sejam expostos pela listagem FTP.
- O guia Microsoft .NET Interplay Web Services descreve outro serviço, não um contrato de metadados do FTP AirSpeed.
- teste88.txt é um exemplo de consulta TCP/XML na porta 59451; o próprio exemplo alerta que GetClipData pode limpar a lista de alterações. Essa consulta não será acionada automaticamente nem considerada uma operação somente leitura segura.

## A confirmar no equipamento
- Firmware exato, modo passivo/ativo, intervalo de portas de dados e política de firewall.
- Saída real de LIST e suporte a MLSD, SIZE, MDTM, REST, codificação e timezone. Não há contrato completo desses comandos nos materiais consultados.
- Mapeamento entre nome de arquivo, Clip Name, Video ID, ID interno e metadados editoriais; disponibilidade de sidecars.
- Método confiável de identificar gravação, ingestão e uso em playout. Até confirmação, o operador deve conferir no Remote Console antes de transferir.
- Semântica de retomada de upload: REST + STOR não pode ser presumido; FtpWebRequest não oferece suporte público completo a comandos arbitrários/MLSD. Não usar reflexão para contornar essa restrição. Implementar extensão separada se MLSD for obrigatório no dispositivo.
- Windows 7 com runtime CLR 4.0.30319 não identifica sozinho a versão do Framework instalada; o binário deve referenciar efetivamente assemblies v4.0 e ser validado numa máquina com .NET 4.0.

## Arquitetura e plano
1. Core: FileEntry, IFtpClient, IMetadataProvider, comparação com valores desconhecidos preservados e duplicidades explícitas.
2. Infra: FtpWebRequest, LIST Unix/DOS e parser MLSD independente; XML com senha DPAPI CurrentUser; CSV com BOM e aspas; log diário.
3. UI: Windows Forms, trabalho em BackgroundWorker, somente leitura inicial, simulação identificada e confirmações de substituição.
4. Tests: runner console C# 4 para parsers, comparação, CSV e FTP de integração controlado.
5. Build: projeto clássico net40, build.bat, Actions Windows e Release v0.1.0 apenas após build e testes bem-sucedidos.

## Validação necessária
Compilação com linguagem C# 4 e referências net40; testes de unidade e FTP controlado; execução Windows 7/.NET 4.0 e teste em AirSpeed real permanecem verificações distintas. Não afirmar compatibilidade operacional só por compilar em Linux ou Windows moderno.
