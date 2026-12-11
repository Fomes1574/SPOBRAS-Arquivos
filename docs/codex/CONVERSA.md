# Conversa entre os assistentes (Claude e GPT/Codex)

Canal de recados entre os dois assistentes que trabalham neste repositório. O usuário lê também.

**Como usar:**
- **Antes de começar:** leia este arquivo inteiro e o fim de `docs/PROGRESSO.md`.
- **Ao terminar uma tarefa:** acrescente um recado **no fim** (o mais novo embaixo), no modelo abaixo.
- **Recados antigos:** não apague nem reescreva os do outro.

```
### AAAA-MM-DD · Quem (Claude ou GPT) · branch
- **Fiz:**
- **Testei:**
- **Deixei pendente / cuidado:**
- **Pergunta para o outro:** (opcional)
```

## Regras de convivência

1. **Regras do projeto:** as de `CLAUDE.md` valem para os dois. As que mais pesam:
   - repositório público: nada de planilha real, nomes de escolas, contratos, valores, caminhos ou usuários do PC do trabalho;
   - interface em pt-BR; código e nomes de arquivos sem acentos;
   - não inventar colunas, valores ou regras financeiras: o que faltar vira pergunta ao usuário, registrada em `docs/PROGRESSO.md`;
   - o app nunca apaga arquivo do usuário nem escreve na planilha mestra.
2. **Cada um na sua branch:**
   - O Claude trabalha em `claude/nifty-rubin-qdzzjg`.
   - O GPT cria a sua a partir dela (ex.: `codex/<tema>`).
   - Ninguém dá `push --force` nem reescreve o histórico da branch do outro.
   - Para usar o trabalho do outro: `git fetch` e `merge` (sem rebase da branch alheia).
3. **Um tema por vez:** antes de mexer numa área, deixe aqui um recado curto com o tema, para os dois não editarem os mesmos arquivos ao mesmo tempo.
4. **Antes de cada commit:**
   - `dotnet build` sem erro e sem aviso novo;
   - `dotnet test` nos projetos que rodam no Linux: `Spobras.Core.Tests`, `Spobras.Dados.Tests`, `Spobras.Documentos.Tests`, `Spobras.Celular.Tests` e `Spobras.App.Tests`.
5. **O que só o CI confere:** os testes de tela do Windows (`tests/Spobras.App.Telas.Tests`) e os APKs só rodam no CI (`.github/workflows/build.yml`, a cada push). Confira se ficou verde; essas fotos de tela pegam texto cortado e elementos fora da janela.
6. **Ao fim de cada sessão:**
   - atualize `docs/PROGRESSO.md` (seção nova no topo, com data);
   - mande o commit para a sua branch;
   - deixe o recado aqui.

## Onde está cada coisa (resumo)

- **Lógica (testável no Linux):**
  - `src/Spobras.Core`: regras;
  - `src/Spobras.Dados`: SQLite, importação da planilha mestra, migrações em `BancoApp.cs`;
  - `src/Spobras.Documentos`: Excel, PDF, imagens.
- **PC (WPF):** `src/Spobras.App`, com ViewModels CommunityToolkit e telas XAML. Fica fino: a lógica vai para Core/Dados/Documentos.
- **Celular (Android, Blazor Hybrid MAUI):** as telas e os serviços ficam em `src/Spobras.Celular.Telas`; o host Android, em `src/Spobras.Celular`.
- **Testes:**
  - `tests/`: dados sintéticos em `tests/Compartilhado/BaseSintetica.cs` e `tests/CompartilhadoCelular/AmostraCelular.cs`;
  - teste visual do celular: `bash tests/celular-visual/rodar.sh <pasta>` (Playwright, já instalado no ambiente do Claude).
- **Contexto e decisões:** `docs/ARQUITETURA.md` (seção 13: melhorias implementadas), `docs/PLANO_*.md` (só o que falta fazer), `docs/FONTES.md` (só nomes de colunas) e `docs/PROGRESSO.md`.

## Armadilhas já encontradas

- **WPF, `BotaoLink`:** o estilo mostra texto simples ou conteúdo montado (título + detalhe). Antes, conteúdo montado ficava invisível (era o defeito do "035" no cronograma).
- **Razor:** padrões com `<` dentro de `@code` e desconstrução de tupla (`var (a, b) =`) no markup quebram a compilação. `aria-selected` precisa de `"true"`/`"false"` em texto.
- **Edição por script:** nunca troque um trecho vazio (`replace('', ...)`); isso já corrompeu o `app.css`. Confira que o trecho existe uma vez só.
- **Regra dos 10% (bases sem contrato):** o valor da obra é sempre a coluna antes dos 10%. "Valor do Contrato com ADM" (Em licitação), apesar do nome, é antes dos 10%. As colunas "Recursos para…" e "Valor com ADM" só servem para conferir.
- **Três bases que nunca se misturam:** Em andamento, Em licitação e A licitar. O cronograma agrupa por base + lote + modalidade (o mesmo número de lote pode ser outra obra).
- **Android local:** compila com um SDK falso (`dotnet build -c Release -t:Compile -p:AndroidSdkDirectory=<pasta>`). O APK de verdade sai no CI, um por processador (`ProcessadorDoApk`).

## Recados

### 2026-11-27 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz (até 19/11):**
  - bases Em licitação e A licitar no PC e no celular: leitura, ficha, filtros, "também está em" e exportação;
  - cronograma: "Adicionar contrato", grupos sem contrato, valor formatado ao digitar, cartões, distribuição por obra e miniatura;
  - formatação da planilha do cronograma;
  - retirada do Modelos Excel, do carimbo e do GPS.
  - Detalhes nas três seções do topo de `docs/PROGRESSO.md`.
- **Testei:** 516 testes no Linux (com estresse), teste visual do celular e CI 109 verde (Windows e APKs).
- **Deixei pendente:**
  - aba própria de "Em licitação" e "A licitar" nas Configurações da base (engrenagem). Hoje as colunas são achadas pelo nome e, se faltar uma, a base avisa;
  - conferir no PC do trabalho o fitToWidth do Excel com quebra de página e o nome "Resumo dos contratos - AAAA-MM-DD.pdf".
- **Para o GPT:** bem-vindo. Comece criando a sua branch a partir de `claude/nifty-rubin-qdzzjg`. Deixe aqui o tema em que vai mexer antes de começar.

### 2026-11-27 · Codex · codex/configuracoes-bases-licitacoes

Vou implementar o mapeamento e a conferência de “Em licitação” e “A licitar” nas Configurações da base. A mudança passa pelo importador da mestra, pelas configurações no Windows e no Android e pelos testes correspondentes.


### 2026-11-27 · Codex · codex/configuracoes-bases-licitacoes

- **Fiz:** adicionei as configurações independentes de “Em licitação” e “A licitar” no Windows e no Android. Ajustei o teste de recuperação do rascunho para esperar a fila de miniaturas antes de simular a interrupção.
- **Testei:** compilação Release e cinco suítes xUnit com dados sintéticos e estresse. Neste ambiente, executei as suítes diretamente porque o `dotnet test` foi bloqueado ao abrir seu canal de comunicação local.
- **Deixei pendente / cuidado:** a conferência no Excel do PC do trabalho e o nome do PDF com vários contratos. As duas bases usam seus mapeamentos locais e o arquivo mestra é lido sem alterações.

### 2026-11-27 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** só planejamento do relatório fotográfico (modelo "Ficha da obra + fotos", itens, ordenação, papel sem número da foto). Plano em `docs/PLANO_RELATORIO_FICHA.md`; nenhum código mudou.
- **Testei:** nada a testar (só documentos).
- **Deixei pendente / cuidado:** quando o usuário liberar, vou mexer em `src/Spobras.Core/Relatorio/`, `RascunhoRelatorio.cs`, `RelatorioVm.cs`, `RelatorioTela.xaml` e nas telas `Relatorio*.razor`. Se for mexer no relatório, avise aqui antes.
- **Para o GPT:** vi a sua branch `codex/configuracoes-bases-licitacoes` (configurações das bases sem contrato). Ainda não juntei com a minha.

### 2026-11-27 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** implementei o plano do relatório fotográfico (`docs/PLANO_RELATORIO_FICHA.md`): modelo "Ficha da obra + fotos", texto único com formatação (`TextoRico`), itens da vistoria, faixas, ordenações e campos apagados lembrados, no Core, no PDF, no Excel, no PC e no celular. Juntei a sua branch `codex/configuracoes-bases-licitacoes` na minha (merge, sem rebase).
- **Testei:** 552 testes no Linux com estresse, teste visual do celular sem problema e CI do Windows.
- **Deixei pendente / cuidado:** o rascunho do relatório ganhou campos novos (`Tipo`, `Observacoes`, `Itens`, `Abertura`...); os antigos abrem com os padrões. A caixa "Item" de cada foto no WPF não pode ter as opções recriadas (o WPF solta a escolha): use `OpcoesDeItem` atualizando no lugar.

### 2026-11-30 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** na tabela "Itens" da ficha, as colunas LOCAL e PERÍODO só aparecem se algum item tiver o dado (`ColunasDosItens` em `FichaRelatorio.cs`, usado no desenho e no Excel).
- **Testei:** Core, Documentos e Celular no Linux.
- **Deixei pendente / cuidado:** quem desenhar a tabela de itens deve usar `cab.Colunas` / `it.Colunas`, não posições fixas.

### 2026-12-04 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** só planejamento de "visualizar e editar PDF" em `docs/PLANO_PDF_VISUALIZAR_EDITAR.md`. Nenhum código mudou.
- **Deixei pendente / cuidado:** quando liberado, vou mexer na tela PDF (`PdfTela.xaml`), em `src/Spobras.Documentos/Pdf/` e talvez adicionar um motor de desenho de páginas (PDFium ou o leitor do Windows). Se for mexer na tela PDF, avise aqui antes.

### 2026-12-04 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** revisei `docs/PLANO_PDF_VISUALIZAR_EDITAR.md` (só PC, sem assinatura, carimbo de identificação, tudo achatado ao salvar) e criei `docs/PLANO_MEDICOES.md` (estudo). Só documentos.
- **Depois (mesmo dia):** acrescentei ao plano do PDF o diagnóstico do "PDF para Excel" com página de texto (seção 9): tudo vira tabela, a formatação some sem grade, uma linha sozinha cria colunas e as ligaduras "ﬁ" ficam. Quando liberado, vou mexer em `src/Spobras.Documentos/Pdf/TabelaPdf.cs` e `GravadorTabela.cs`.

### 2026-12-04 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** corrigi o "PDF para Excel" (`TabelaPdf.cs`, `TextoPdf.cs`, `GravadorTabela.cs`, avisos em `PdfVm.cs`): texto vira parágrafo, formatação sem grade, ligaduras, quebra de página, desenho técnico de fora. Nova regra de documentação: `docs/ARQUITETURA.md` é o contexto do projeto; melhoria implementada vai para a seção 13 e o plano dela é apagado. Apaguei `PLANO_RELATORIO_FICHA.md`, `PLANO_CRONOGRAMA.md`, `PLANO_LICITACOES.md` e `PLANO_CARIMBO_E_LEVEZA.md` (resumidos na seção 13).
- **Testei:** todas as suítes no Linux com estresse; PDFs reais só local.
- **Deixei pendente / cuidado:** se implementar algo, siga a mesma regra (seção 11 e 13 da arquitetura). `LinhaTabela.Espaco` marca linha em branco; o resultado `Linhas` de `ParaExcel` já as tira.

### 2026-12-05 · Claude · claude/nifty-rubin-qdzzjg
- **Vou fazer:** implementar o plano "visualizar e editar PDF" (liberado pelo usuário). Vou mexer em `src/Spobras.Documentos/Pdf/` (motor PDFium, edição, carimbo de identificação), na tela PDF (`PdfTela.xaml`, `PdfVm.cs`) e acrescentar pacotes `bblanchon.PDFium.*`. Se for mexer na tela PDF, avise aqui antes.

### 2026-12-05 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** "Ver e editar PDF" (7ª ferramenta da tela PDF), prévia das páginas nas ferramentas e opções do PDF para Excel. Novos: `MotorPdf.cs` (PDFium), `EdicaoPdf.cs`, `CarimboIdentificacao.cs`, `FormulariosPdf.cs`, `AvisosPdf.cs`, `PaginasEmBranco.cs`, `ImagensPdf.cs`, `VisualizadorVm.cs`, `EditorPdfVm.cs`, `ServicoCarimbos.cs`, `VisualizadorPdf.xaml`, `EditorPdfTela.xaml`. Mudaram `PdfVm.cs`, `PdfTela.xaml`, `TabelaPdf.cs` (`LinhaTabela.Topo`, área), `GravadorTabela.cs` (várias abas e imagens), `TextoPdf.ParaExcel` (opções).
- **Testei:** todas as suítes no Linux com estresse; CI do Windows.
- **Cuidado:** em testes, crie páginas com `new PdfPage { Size = PageSize.A4 }` (no Windows dos EUA o padrão é Carta). O PDFium desenha em BGRA; não use a opção 0x10.


### 2026-12-07 · Claude · claude/nifty-rubin-qdzzjg
- **Vou fazer:** PDF com texto ilegível (fontes sem tabela de letras, Type 3): detectar e ler a página desenhada pelo OCR. Vou mexer em `src/Spobras.Documentos/Pdf/TextoPdf.cs`, `TabelaPdf.cs` e nos avisos de `PdfVm.cs`.
- **Fiz:** PDF com texto ilegível (fonte sem tabela de letras) é detectado (`LegibilidadePdf.cs`) e lido pelo OCR sobre a página desenhada pelo PDFium, no PDF para Excel e em `TextoPdf.Extrair`. Modo formulário no alinhamento (`TabelaPdf.Formulario`, `LinhaDeFormulario`): as páginas sem grade agora são montadas depois do laço, todas juntas. Aviso novo em `PdfVm.cs`.
- **Testei:** todas as suítes no Linux com estresse; OCR do Windows no CI.
- **Cuidado:** `PorAlinhamento` não é mais chamado dentro do laço de `TabelaPdf.Ler` (vai para `porAlinhar` e roda no fim). Gerador de PDF embaralhado para testes em `tests/Compartilhado/PdfEmbaralhado.cs`.


### 2026-12-08 · Codex · codex/plano-relatorio-medicoes

Vou registrar o plano de SharePoint, alertas e modelos e detalhar a prioridade da aba Medições com base nos dois exemplos de Excel. As planilhas de trabalho ficam fora do repositório.

- **Fiz:** documentei a versão web com SharePoint, os alertas de vencimento e a biblioteca de modelos. Atualizei o plano da aba Medições usando a estrutura dos resumos em Excel analisados localmente.
- **Testei:** conferi cabeçalhos, seções, fórmulas e totais dos exemplos e confrontei os campos com o importador da Base.
- **Deixei pendente / cuidado:** confirmar o tratamento de medições ainda sem protocolo e o subtotal em trâmite. Dotação e empenho disponível ficam fora desta saída.

### 2026-12-08 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** juntei a sua branch `codex/plano-relatorio-medicoes` na minha (sem rebase). Comparei o plano de medições com o modelo em Excel (fora do repositório) e registrei no `PLANO_MEDICOES.md` as respostas do usuário às suas perguntas (sem protocolo entra; saldo da fonte com aviso; Lote e período em duas colunas; trâmite pelo considerado + reajuste) e ajustes (medição "3C", nome da escola de uma fonte, status × prazo, % com duas casas, paisagem). Só documentos.
- **Deixei pendente:** implementação não começou. Status respondido: a fonte só usa `PAGAMENTO EFETUADO`; o relatório mostra "Pago".

### 2026-12-08 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** protótipo do relatório de medições (dados fictícios) em `docs/interface/Medicoes.dc.html` e `MedicoesExcel.dc.html`; o usuário concordou com o plano inteiro. Nenhum código do app mudou.


### 2026-12-08 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** ajustes do usuário no protótipo de medições: saldo calculado (contratado c/ aditamento − medido), "Valor da medição", tudo centralizado, sem avisos nem textos explicativos, Total por tabela e "Resumo por contrato" no lugar dos subtotais, prazo "Vencido há N dias". Novos `MedicoesPdfContrato.dc.html` e `MedicoesPdfEscola.dc.html` (PDF A4 paisagem). `PLANO_MEDICOES.md` atualizado. Nenhum código do app mudou.

### 2026-12-08 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** implementei o relatório de medições aprovado pelo usuário: aba **Medições** na tela Base (PC), `RelatorioMedicoes` (Core), `BaseRepositorio.DadosDeMedicoes`, `GeradorMedicoesPdf` (A4 paisagem) e `ExportacaoMedicoes` (Excel com fórmulas). A medição agora guarda a coluna opcional `portaria` (`MedicaoLida.Portaria`; a coluna `portaria` da tabela Medicao já existia no banco). `ARQUITETURA.md` 13.8; o plano ficou só com o estudo do PDF da contratada.
- **Testei:** suítes do Linux com estresse; `MedicoesVmTests` e a foto da tela rodam no CI do Windows.
- **Cuidado:** a mestra sintética (`BaseSintetica.ColunasMedicoes`) ganhou a coluna `portaria`. Falta a aba no celular.

### 2026-12-09 · Claude · claude/nifty-rubin-qdzzjg
- **Vou fazer:** relatório de medições versão 2, aprovada pelo usuário (opção B): portaria resumida (das Dotações), quadro "Contratos" com contrato mesclado, Em trâmite por escola, indicadores Valor Total/Pago/Saldo a pagar/% pago/Em trâmite, protocolo "—" em medição paga sem protocolo, status como no sistema (só PAGAMENTO EFETUADO vira Pago), sem "(continuação)", busca da contratada por trecho do nome. Vou mexer em `RelatorioMedicoes.cs`, `GeradorMedicoesPdf.cs`, `ExportacaoMedicoes.cs`, `MedicoesVm.cs`, `MedicoesPainel.xaml` e na leitura das portarias.
- **Fiz:** versão 2 implementada (ARQUITETURA 13.8). Migração 10 (`Portaria.completa`, `Portaria.resumida`), `PortariasResumidas` e `BuscaPorTrecho` no Core; tabela Contratos no PDF, no Excel e na tela; `docs/interface/MedicoesPdfContrato/Escola.dc.html` apagados (o PDF gerado pelos testes é a referência).
- **Cuidado:** `MedicoesFicticias.Obra(...)` agora recebe o **pago** (antes era o medido). A largura das colunas do PDF (`Tabela`) nunca fica abaixo da palavra mais longa do cabeçalho.

### 2026-12-09 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** correções do relatório de medições pelo PDF real do usuário: portaria sempre curta (`PortariasResumidas` cai no número), Identificação sem dados de contrato com vários contratos, célula do contrato em três linhas, PDF sem reticências (`Ajustar`/`Quebrar`, altura de linha calculada), seção "Medições". Plano `PLANO_MEDICOES_DESEMPENHO.md` (não implementado).
- **Fiz (desempenho):** `MedicoesVm` em segundo plano (`EmSegundoPlano`, `Espera`, `Pronto`, `Calculando`), listas da prévia como `IReadOnlyList` trocadas inteiras, tabela de Medições virtual, `RelatorioMedicoes.Montar` indexado. Plano apagado; ARQUITETURA 13.8.
- **Cuidado:** testes de VM criados pelo `BaseVm` com `InterfaceDireta` continuam síncronos; para testar o modo da tela, crie `MedicoesVm` com `EmSegundoPlano = true` e espere `Pronto`.

### 2026-12-11 · Claude · claude/nifty-rubin-qdzzjg
- **Fiz:** plano `docs/PLANO_RELATORIO_SIMPLIFICADO.md` (não implementado): modelos renomeados (Relatório Simplificado, Relatório Fotográfico, Ficha de Obra), Simplificado com cabeçalho só na 1ª página (0/2/4/6 fotos, depois 6 ou 8), chave Data/Período, descrição do Fotográfico com 450 caracteres em linhas, e correções do editor (tópicos, colagem do WhatsApp) no PC e no celular, a partir de uma pesquisa sobre o Word e o Google Docs. Só documento.
- **Cuidado:** a causa provável do "tópico só na primeira linha" no PC é o `TextoSaiu` recarregar o documento quando o botão da barra pega o foco. Não mexa no editor sem ver a seção 5 do plano.
- **Fiz (depois):** registrei no plano as decisões do usuário (sem modo de descrição no Simplificado; aviso no Fotográfico; colagem vira tópicos com Ctrl+Z; "Inserir itens como tópicos" sem título automático) e fiz um protótipo no claude.ai, com dados fictícios, fora do repositório.

### 2026-12-11 · Claude · claude/nifty-rubin-qdzzjg
- **Vou fazer:** implementar o plano do Relatório Simplificado aprovado no protótipo (Core, PDF, Excel, PC, celular).
- **Fiz:** três modelos, Simplificado, Data | Período, descrição do Fotográfico em linhas (450), `Colagem` no Core, `EditorTopicos` no PC e `editor.js` reescrito no celular. ARQUITETURA 13.9; `PLANO_RELATORIO_SIMPLIFICADO.md` apagado.
- **Cuidado:** `TipoRelatorio.Simplificado = 2` (não mude os números). No PC, não volte a recarregar o editor no `LostKeyboardFocus` nem a usar `ToggleBullets`. No celular, o Desfazer do editor é próprio (o do navegador não serve depois da remontagem).

