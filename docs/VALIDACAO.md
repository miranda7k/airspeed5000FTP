# Validação desta instância

Compilação com Mono 6.12, `-langversion:4`, `-nostdlib` e referências oficiais Microsoft.NETFramework.ReferenceAssemblies.net40 1.0.3: aprovada.

25 testes de parser, comparação, CSV e pasta local aprovados. Seis verificações FTP contra pyftpdlib 2.2.0 em loopback aprovadas: upload com tamanho, LIST/SIZE, MDTM, download byte a byte, REST com comparação byte a byte e cancelamento. O servidor era uma fixture temporária com acesso anônimo local, não configuração recomendada para AirSpeed.

Não executados: interface gráfica e DPAPI no Windows, build.bat no Windows 7, equipamento AirSpeed real e execução do GitHub Actions. A compatibilidade net40 foi verificada na compilação; isso não comprova execução em Windows 7.

Pendências funcionais: tentativa de MLSD no transporte e retomada de upload. A interface gráfica ainda exige teste manual. O pacote é uma versão inicial de avaliação, não uma entrega com todos os critérios de aceite certificados.
