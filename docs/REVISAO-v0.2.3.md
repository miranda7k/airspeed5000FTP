# Revisão aprofundada v0.2.3

## Defeitos e correções

1. **Upload previamente cancelado criava arquivo remoto vazio.** Reproduzido com teste de integração antes da correção (falhou). Cancelamento agora é verificado antes de iniciar a requisição; aborta a requisição ativa e é classificado como cancelado. O teste passou após corrigir.
2. **Risco de perda de cursor da API durante paginação.** GetClipData podia reconectar enquanto GetClipList ainda dependia do cursor da conexão anterior. Agora todos os IDs são coletados antes de enriquecer metadados. Fixture ampliada para 51 IDs, com cursor por conexão, busy e desconexão forçada durante GetClipData. Rejeitam-se páginas inconsistentes, IDs vazios/repetidos. Erro de API em um clipe é registrado sem abandonar os seguintes.
3. **Destino local surgido na fila podia ser sobrescrito sem autorização.** A autorização de substituir agora acompanha cada trabalho; verificações antes e depois da transferência preservam destinos surgidos sem autorização. Smoke de UI verificou que o conteúdo preexistente permaneceu intacto.

## Resultados desta máquina

| Área | Evidência |
|---|---|
| Compilação | C# 4 com referências oficiais net40 e sem bibliotecas de aplicação externas |
| Unitários/concorrência | 56 verificações aprovadas, incluindo oito trabalhos concorrentes, limite de quatro, liberação de vaga e cancelamento |
| FTP | 17 verificações aprovadas: upload/download byte a byte; retomada; cancelamento anterior e durante transferência; retomada do parcial; leitura/escrita/REST recusados; parcial alterado; caracteres especiais; resposta final 426 em upload e download; arquivo vazio |
| API/MLSD | 57 verificações aprovadas com 51 clipes, duas páginas, busy, resposta fragmentada, reconexão, associação por ID/nome, MLSD ativo e fallback LIST |
| UI | Duas abas com metadados/detalhes; fila com sucesso, falha, conflito de destino e novo sucesso; download sem tamanho conhecido e com tamanho de inventário divergente; preservação de destino não autorizado |

A validação de tamanho pós-transferência continua removida, como solicitado. Erros de rede/FTP e cancelamentos continuam sendo erros/cancelamentos. Percentual e ETA estimados não determinam conclusão.

## Limites e pendências de validação

Esta revisão não comprova ausência de todos os defeitos. Foi executada em Linux/Mono e Xvfb, com fixtures locais. Não foram executados Windows 7 físico/VM, DPAPI no Windows, DPI/fontes desse Windows, .bat no próprio Windows 7, mídia MXF real nem interrupções do hardware AirSpeed. O protocolo da API real (especialmente GetClipList), codecs e semântica de IDs ainda precisam de resposta bruta do equipamento. A fixture é sintética, não substitui esse contrato.

Não foi possível verificar o resultado remoto do Actions nesta revisão; publicação de tag não equivale a build/Release concluídos. Arquivos grandes foram cobertos nos cálculos de progresso, mas não houve transferência real de dezenas de GB nem ensaio prolongado de muitas horas.
