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

## Revisão v0.2.0
O aplicativo passa a gestão multi-servidor, removendo comparação e CSV. UI por abas com árvore navegável, cinco colunas padrão, detalhes genéricos de ClipData, colunas extras, cache por servidor e preenchimento progressivo. Filas com limite global de quatro, velocidade média por sessão, percentual e ETA. Upload tem pasta vinculada, prévia e confirmação única.

A associação foi isolada em `IClipAssociation`/`FileStemAssociation`: nome FTP sem extensão corresponde ao ID da lista. `ClipData.Id` preserva o ID solicitado; `Fields["ID"]` é exibido como Video ID. Isso é hipótese expressamente solicitada, não comportamento comprovado no equipamento. Nomes Blind Import podem não associar; arquivos continuam visíveis. Só na API refere-se ao diretório FTP atual.

Os nove PDFs reenviados são idênticos em SHA-256 aos já presentes. Não foi localizado AirSpeed API Guide entre os PDFs. O usuário não forneceu o XML real no lugar do espaço reservado. Formatos ClipList com filhos Clip ID e ClipData com atributos têm fixtures sintéticas; ainda é necessário conferir o contrato real. O cliente falha explicitamente quando não reconhece a página; mantém FTP disponível.

MLSD agora usa exclusivamente APIs BCL de sockets para listagem ativa/passiva, com fallback para LIST em respostas de comando não suportado; não utiliza reflexão. Downloads/uploads continuam em FtpWebRequest. A limitação da v0.1.0 sobre ausência de tentativa MLSD foi superada.

Não se pode detectar export-only confiavelmente antes do upload sem informação adicional: a prévia alerta para conferência operacional. Avisos de formato não validam o container MXF OP1A. GetClipData continua com efeito colateral de limpar mudanças, registrado no log/README. Não há comandos API de escrita. Taxa e ETA são estimativas da sessão, excluindo bytes retomados.


## Correção v0.2.1 — script fornecido pelo usuário
O anexo XML API AS.txt contém o mesmo tipo de script PowerShell de consulta individual, com Initialize e GetClipData, porta padrão 59451, `GetPaths="true" GMT="false"`, framing AMS sem NULL. O usuário confirmou que o script funcionou; ele não contém a resposta retornada nem GetClipList. Um teste compara a consulta gerada, byte a byte como texto UTF-8, com esse formato. As respostas de teste continuam sintéticas, inclusive Paths. Não confundir consulta confirmada com estrutura de resposta confirmada.

Novos perfis usam GMT falso e GetPaths verdadeiro. O GMT de perfis já salvos é preservado; a opção de consultar caminhos UNC foi acrescentada ao editor. As associações são recalculadas com o cache completo, na prioridade: ID interno, Video ID, nome exato. Empates no melhor nível ficam ambíguos, sem associação. Não há aproximação por nome, normalização de capitalização nem truncamento de pontos internos. Cada arquivo FTP preserva seu tamanho e extensão; o nome exibido e codec vêm da API quando a associação é única. O painel mostra tamanho em bytes e a origem da associação. Nenhuma nova operação de escrita API foi introduzida.


## Correção v0.2.2 — progresso e fluxo de download
A captura real mostrou RETR sem ContentLength: bytes e velocidade existiam, mas o total ficava desconhecido. O monitor agora usa o tamanho de LIST/MLSD como estimativa quando necessário, com indicador ≈. A estimativa é apenas visual: não bloqueia finalização por diferenças de tamanho; chegar ao total estimado não equivale a terminar a operação. Confirmação de clipe em uso foi removida conforme pedido do usuário. Substituição local e retomada de parcial continuam solicitando escolhas explícitas. A confirmação de upload permanece.

Não foi encontrado contrato de thumbnail nos documentos disponíveis. Para miniaturas reais de MXF, avaliar um decodificador portátil compatível com Windows 7 sobre arquivo local já baixado, ou uma fonte de JPEG/proxy confirmada no servidor. Não gerar comandos de API nem URLs de miniatura por suposição.


## Correção v0.2.4 — coluna Nome e consulta direta
O nome técnico 0_162.mxf estava sendo usado como fallback visual quando o enriquecimento API não ocorria. Havia dependência de GetClipList, cujo formato real ainda não foi fornecido. Agora os nomes FTP no padrão numérico ID_ID (por exemplo 0_162) são usados diretamente em GetClipData antes da listagem de clipes. GetClipList passa a complementar a consulta; sua falha não apaga metadados já recebidos. As associações por Video ID/nome permanecem para os demais arquivos quando a listagem API estiver disponível.

Coluna Nome: atributo Name da resposta; coluna ID: atributo ID/Video ID. Arquivo técnico e ID interno continuam nos detalhes. Sem Name retornado, a coluna diz Nome indisponível, sem inventar um nome a partir do ID. Nenhuma transferência troca o caminho FTP pelo nome de exibição. Consulta direta segue GetPaths/GMT do perfil.
