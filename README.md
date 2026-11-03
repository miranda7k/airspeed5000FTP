# AirSpeed FTP

Aplicação Windows Forms em C# 4, somente BCL .NET Framework 4.0. Inventário FTP, perfis com senha DPAPI, comparação com pasta local, outro FTP ou CSV, exportação Excel pt-BR e fila serial de upload/download. Não há exclusão nem renomeação remota.

## Executar
Windows 7 com .NET Framework 4.0. Extraia o ZIP numa pasta gravável e execute AirSpeedFTP.exe. O modo simulado começa ativado e apresenta três entradas fictícias, sem transferir mídia. O modo somente leitura começa ativado.

Em **Novo perfil**, informe host (sem esquema/caminho), porta, usuário, senha, modo passivo e timeout. Habilite FTP no AirSpeed e confira as permissões do usuário. Desmarque Simulado, mantenha `/active/clips` com a capitalização correta e clique Testar conexão/Atualizar. Perfis são salvos em `%LOCALAPPDATA%\AirSpeedFTP\profiles.xml`, com senha protegida por DPAPI CurrentUser. O XML de exemplo não é importado automaticamente. Para usá-lo, copie para esse caminho antes da primeira execução. Não transporte senhas DPAPI entre usuários/máquinas.

Dê duplo clique numa pasta da árvore para navegar. Use filtros e cabeçalhos para ordenar. Compare com uma pasta (nível atual), CSV ou outro perfil FTP no mesmo caminho remoto. Os nomes são comparados com capitalização exata. Datas ausentes ou sem timezone conhecido não comprovam igualdade. Chaves duplicadas são indicadas como ambíguas. Nome + tamanho trata tamanhos diferentes como chaves distintas.

CSV de entrada: cabeçalho `Nome;Tamanho;DataUTC`, datas ISO 8601 UTC com Z, aspas duplicadas para escape. Não suporta campos multilinha. Exportação usa ponto e vírgula, UTF-8 com BOM e neutraliza fórmulas Excel.

Para transferir, desative somente leitura e confirme no Remote Console que os clipes não estão em uso. Selecione entradas no inventário para download. Arquivos parciais têm sufixo `.airspeed-part`; a retomada usa REST, somente se o servidor suportar e a origem não mudou. Arquivos finais só são substituídos após a confirmação e conclusão. Upload sempre pede autorização, pois pode substituir um clipe. Cancelamento é cooperativo entre blocos de 256 KiB; uma operação de rede bloqueada pode aguardar o timeout. Upload cancelado pode deixar mídia parcial remota; verifique no equipamento. O botão Cancelar fila cancela o item atual e descarta os pendentes. Logs diários ficam junto ao executável.

## Build sem IDE
Execute `build.bat` no Windows com .NET 4.0. Usa MSBuild do próprio Framework, compila Release e executa o runner de testes. Não usa NuGet em runtime nem DLLs adicionais. O workflow Actions obtém os assemblies oficiais net40 para compilar em runners atuais. O sucesso do Actions não substitui teste em Windows 7.

## Download
Após um build bem-sucedido, baixe `AirSpeedFTP-net40` na aba Actions. Tags `vX.Y.Z` publicam `AirSpeedFTP.zip` em Releases. Consulte o estado real do workflow antes de considerar o pacote publicado.

## Limitações e validação
- FtpWebRequest não aceita MLSD pela API pública. O parser MLSD tem testes, mas a consulta usa LIST Unix/DOS com SIZE/MDTM; não há tentativa de MLSD no transporte atual. LIST não reconhecido falha explicitamente.
- Retomada de upload não implementada; não presumimos suporte a REST+STOR. Download pode retomar se o servidor aceitar REST.
- Listagens não confirmam gravação/uso. A confirmação humana no Remote Console é obrigatória para transferir; não há detecção automática confiável.
- Tamanho do MXF exportado pode diferir do inventário AirSpeed por reempacotamento e Mark IN/OUT. Divergência preserva o download parcial e exige conferência. Não há hash de conteúdo fornecido pelo servidor.
- Metadados editoriais/Clip ID, timezone de LIST e codificação do equipamento permanecem a confirmar. IMetadataProvider permite trocar a fonte. O exemplo TCP GetClipData não é executado.
- Não há FTPS nesta versão. Use rede operacional confiável: FTP envia credenciais sem criptografia no protocolo; DPAPI protege somente o armazenamento local.
- Simulação testa inventário; não gera MXF real. Transferências de integração devem usar FTP de teste.

Veja [docs/ANALISE.md](docs/ANALISE.md). Os manuais preservam suas atribuições e direitos dos respectivos fabricantes.
