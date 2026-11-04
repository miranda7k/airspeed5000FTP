# SBT • AirSpeed FTP

Aplicação portátil Windows Forms, C# 4 e .NET Framework 4.0. Sem instalador, IDE, Node, Python ou DLL adicional no computador do operador. Extraia o ZIP numa pasta gravável e execute AirSpeedFTP.exe. Requer .NET 4.0 instalado. Perfis ficam em `%LOCALAPPDATA%\AirSpeedFTP\profiles.xml`; logs diários ficam ao lado do executável.

## Servidores e tela
Use **Gerenciar servidores** para adicionar, editar e remover perfis. Configure host, usuário/senha FTP, porta FTP, modo passivo, pasta (padrão `/active/clips`), porta API (59451), GMT (desmarcado por padrão), consulta de caminhos UNC, somente leitura e conexão automática. Senhas usam DPAPI CurrentUser. Para editar/remover, desconecte a aba. Não copie senhas DPAPI entre usuários ou máquinas. O XML de exemplo pode ser copiado para o caminho dos perfis antes da primeira execução; não é importado automaticamente.

Conecte vários servidores: cada um abre numa aba independente, com pasta, arquivos, detalhes, fila e log próprios. **Atualizar** carrega FTP e enriquece progressivamente os metadados da API. O filtro é por nome, contém. Clique no cabeçalho para ordenar; tamanho é numérico. Clique nas pastas da árvore para carregar seus conteúdos ou dê duplo clique numa pasta da lista.

Colunas padrão: **Nome | ID | Tamanho | Criação | Tipo**. O nome exibido vem de GetClipData.Name. Sem nome retornado pela API, a coluna mostra “Nome indisponível”; o arquivo técnico (por exemplo 0_162.mxf) continua no painel de detalhes e na dica da linha, e a entrada fica cinza quando não há correspondência API. A busca também aceita o nome técnico FTP e o Video ID. Selecione um clipe para ver os atributos retornados pela API. O menu de contexto da lista habilita colunas extras. **Só na API** mostra clipes sem arquivo correspondente no diretório FTP atual. Comparações com pasta/CSV/outro FTP, exportação CSV e simulação foram removidas.

## Monitor de transferências
A fila de cada aba mostra **barra de progresso por arquivo, percentual, velocidade em KB/s ou MB/s, tempo restante estimado, bytes transferidos e estado**. A velocidade é a média dos bytes transmitidos durante a sessão atual; exclui o parcial já existente numa retomada. Quando RETR não informa o total, a barra e o tempo restante usam o tamanho da listagem como estimativa (≈). Se esse tamanho for ultrapassado, a barra fica em até 99% e o restante fica indisponível até o fim da transferência. Sem total nem tamanho de listagem, o percentual fica indisponível e a barra geral fica animada; bytes e velocidade continuam funcionando. 100% só aparece após conclusão. Há também barra geral para o item ativo. É uma estimativa; disco, rede e processamento do AirSpeed afetam o resultado.

As filas são seriais por servidor e compartilham um limite global de quatro transferências. Esse limite não inclui transferências feitas por outros clientes ou shared storage: cabe ao operador respeitar o total do equipamento. Buffer de 256 KiB. Cancelamento de upload/download aborta a requisição FTP ativa; consultas de inventário/API ainda podem aguardar o timeout. Cancelar fila remove pendentes e solicita cancelamento do item atual.

## Download
Selecione arquivos e clique **Download**. Escolha a pasta de destino. Não há confirmação operacional sobre clipe em uso antes de baixar. Substituição local sempre pede confirmação. Se um destino surgir depois de enfileirar sem autorização para substituir, o download não o sobrescreve. Parciais usam `.airspeed-part`; retomada usa REST quando aceito pelo servidor e depende de a origem não ter mudado. A conclusão não depende de comparar o tamanho recebido com o inventário. O arquivo final é disponibilizado quando a transferência termina sem erro de rede/FTP; cancelamento ou erro mantém o parcial. O tamanho do MXF exportado pode diferir do inventário por reempacotamento/Mark IN/OUT; isso não comprova corrupção nem integridade.

## Upload de um arquivo
Clique **Upload**, selecione um arquivo e confira o AirSpeed/pasta de destino na confirmação. A seleção é individual, sem pasta vinculada nem envio em lote. **Somente leitura** desabilita upload; downloads manuais e automáticos continuam disponíveis. Um arquivo remoto de mesmo nome será substituído apenas após confirmar o envio. O aviso também cobre um arquivo criado no destino entre a listagem e o envio.

Use material compatível com a importação do AirSpeed (por exemplo MXF OP1A); a extensão não comprova o container. Arquivos locais modificados após a confirmação são recusados. Não há validação de tamanho remoto pós-envio. Upload cancelado pode deixar mídia parcial remota; não há exclusão, renomeação ou retomada de upload.

## Automação por AirSpeed
Selecione a aba do **AirSpeed de destino da regra**, depois **Automação → Nova regra**. A regra pertence exclusivamente àquele perfil. Perfis novos começam sem regras; não há replicação. O editor identifica nome, host e porta do AirSpeed. Perfis com regras não permitem trocar host, porta FTP ou pasta: crie outro perfil ou remova suas regras antes.

1. Escolha **Video ID (ID da API)** ou **Nome do clipe (Name da API)**. Os exemplos fornecidos parecem Video IDs, por isso esse campo é o padrão. O nome técnico FTP não é usado para comparar regras.
2. Para `SH0010SWPRODBL03EXIB`, use **`SH*EXIB`**. Para qualquer texto contendo SD, incluindo `SD00003WPRODBLOC02`, use **`*SD*`**. `*` aceita qualquer sequência, `?` um caractere; a comparação ignora maiúsculas/minúsculas. O campo de teste mostra se um exemplo corresponde.
3. Escolha a pasta local/compartilhada, marque **Regra ativa** e salve. Para incluir o acervo já presente, marque **Incluir clipes já existentes na primeira consulta**. Sem essa opção, a primeira consulta estabelece o inventário inicial; clipes identificados como gravando nessa consulta continuam elegíveis quando terminarem.
4. Marque **Automação ativa neste servidor**. O intervalo padrão é 30 segundos, configurável entre 10 e 3.600 segundos. **Verificar agora** antecipa uma consulta. O programa precisa permanecer aberto e o servidor conectado; **Conectar ao abrir**, no perfil, restabelece a aba no próximo uso.

Por padrão, **Exigir gravação concluída na API** aguarda `IngestStatus` textual Complete, Completed, Finished, Idle, Ready ou Stopped. Não presumimos o significado de códigos numéricos desconhecidos; eles ficam aguardando. Estados com Recording, Ingesting, Capturing, Transferring ou In Progress impedem o disparo. Essa interpretação foi testada com XML sintético; valide os estados reais retornados pelo equipamento. Desmarcar a exigência permite disparar assim que houver associação FTP/API e correspondência da regra, mesmo sem um estado reconhecido de conclusão; nesse modo pode baixar mídia incompleta. Estados explícitos de gravação/transferência continuam aguardando. Não há comparação de tamanho para liberar nem finalizar um download.

A consulta usa a pasta FTP configurada do perfil, independentemente da pasta atualmente exibida na tela. Consultas e transferências são seriais por servidor: o intervalo é retomado quando a aba fica livre. A demora inclui o intervalo, a consulta de metadados e a fila; não é uma notificação instantânea do AirSpeed. O histórico mostra fila, conclusão e falha; a fila de transferências exibe progresso e velocidade.

O histórico é persistido por perfil e identifica clipes por ID interno + CreationDate. Regras sobrepostas não duplicam um clipe; um mesmo ID em outro AirSpeed é independente. Quando há vários nomes FTP associados ao mesmo clipe, prioriza o arquivo de ID interno. Um novo CreationDate permite reconhecer reutilização do ID; sem esse atributo não é possível distinguir reutilizações com segurança. Downloads preservam o nome técnico FTP e nunca substituem destinos locais automaticamente. O histórico de concluídos continua valendo mesmo após editar/remover uma regra; para baixar de novo, use Download manual.

Falhas de transferência recebem até três tentativas, com intervalo crescente. Parciais automáticos possuem sufixo próprio e são reiniciados na próxima tentativa, sem REST automático. Depois de corrigir a causa (pasta inacessível, nome já existente etc.), **Rearmar falhas** libera novas tentativas. Um trabalho interrompido pelo encerramento do programa aguarda esse rearmamento. **Cancelar fila** também pausa a automação para evitar que o arquivo cancelado seja reenfileirado. Desativar a automação cancela itens automáticos pendentes ao processar a fila; um download já iniciado pode terminar.

## Aparência
Tema escuro nos painéis, abas, listas, formulários e confirmações do aplicativo. Logo SBT incorporado ao executável e ao cabeçalho, sem download em tempo de execução. As janelas nativas de seleção de arquivo/pasta, barras de rolagem e decoração da janela podem seguir o tema do Windows, especialmente no Windows 7.

## API e associação
API usa XML UTF-8 sobre TCP, um comando por vez, sem NULL após `</AMS>`. Após Initialize, arquivos FTP com nome interno numérico, como 0_162.mxf, são consultados diretamente com GetClipData ID="0_162". Essa consulta não depende de GetClipList. Depois, GetClipList complementa o inventário em páginas de 50; seus IDs são coletados antes de novas consultas GetClipData, preservando o cursor durante reconexões. IDs já consultados não são repetidos. Uma falha de GetClipList preserva os nomes obtidos diretamente e avisa que a visão Só na API pode estar incompleta. Erro 4 recebe até três novas tentativas com backoff; conexão interrompida durante GetClipData é reaberta. A porta configurada é tentada antes das alternativas 59451–59456. Os atributos recebidos são mantidos em memória por servidor; Atualizar refaz o cache.

**GetClipData pode limpar a lista de mudanças do servidor.** Essa consequência aparece no log; não são enviados comandos de alteração de clipe. A consulta pode interferir em outros consumidores dessa lista.

A consulta GetClipData segue o script PowerShell que o usuário informou ter funcionado: `GetPaths="true" GMT="false"` por padrão, preservando escolhas de perfis existentes. O arquivo enviado contém o script, não a resposta XML do equipamento. O formato GetClipList e a semântica dos campos de retorno ainda dependem de captura real.

`AirSpeedAssociation` associa o nome FTP sem extensão nesta ordem: ID interno da lista, atributo ID (Video ID) e atributo Name. Também aceita o nome completo FTP igual ao Video ID ou Name. Comparações são exatas, com capitalização preservada; pontos internos do nome não são removidos. Se houver mais de um clipe na melhor regra, a associação é marcada como ambígua e não mostra metadados de um clipe escolhido ao acaso. O painel informa a regra usada, ID interno, tamanho FTP em bytes e tipo (extensão + codec). Os testes e o servidor de fixtures usam respostas XML **sintéticas**, não captura de equipamento.

FTP tenta MLSD por um transporte BCL pequeno (FtpWebRequest não permite esse comando na API pública) e cai para LIST Unix/DOS se o comando não for suportado. Transferências continuam usando FtpWebRequest, com SIZE/MDTM quando necessário. Não há FTPS; use rede operacional confiável, pois FTP transmite credenciais sem criptografia no protocolo.

## Build e download
`build.bat` usa MSBuild do .NET 4.0 instalado no Windows, compila Release e roda testes sem IDE. Actions usa referências oficiais net40. Na aba Actions do GitHub, abra um build bem-sucedido e baixe **Artifacts → AirSpeedFTP-net40**. Tags `vX.Y.Z` disparam a publicação do ZIP em Releases. Verifique o resultado do workflow; a existência da tag não comprova publicação.

Veja `docs/ANALISE.md` e `docs/VALIDACAO.md`. Compilação net40 e testes Linux/Mono não substituem validação em Windows 7 e AirSpeed real.

## Desenvolvimento e testes opcionais
O workflow roda testes de integração com Python apenas no runner de desenvolvimento, não no PC do operador. Para repetir, instale pyftpdlib 2.2.0 em ambiente de teste, execute `python tests/fixtures/server.py`, e rode `AirSpeedFTP.Tests.exe api`, `AirSpeedFTP.Tests.exe <pasta-temporaria-vazia>` e `AirSpeedFTP.UiTests.exe integration`. A fixture escuta somente loopback e fornece XML sintético. O smoke de UI precisa de desktop Windows ou Mono/Xvfb. Não exponha a fixture na rede operacional.

![Interface v0.3.0 com dados sintéticos](docs/UI-v0.3.0.png)

![Automação por AirSpeed](docs/AUTOMACAO-v0.3.0.png)

## Miniaturas — avaliação
Os documentos fornecidos não estabelecem um comando para obter JPEG/thumbnail. A BCL .NET 4.0 não oferece decodificação geral de MXF. Uma possibilidade é usar um decodificador opcional portátil, compatível com Windows 7, para extrair um quadro após o download local e guardá-lo em cache. Outra é ler um JPEG/proxy já disponibilizado pelo AirSpeed, caso seu caminho/protocolo seja confirmado. Nenhuma dessas opções foi implementada nesta correção; a aplicação continua sem decodificador adicional.
