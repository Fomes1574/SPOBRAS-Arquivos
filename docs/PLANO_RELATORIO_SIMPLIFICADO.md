# Plano: Relatório Simplificado, período e tópicos que funcionam

Status: **planejamento, não implementado.** Pedido do usuário em 11/12/2026. Implementar só depois da aprovação.

Abrange PC (WPF) e celular (Blazor/WebView). A lógica fica em `Spobras.Core`, que é testável em Linux. O editor fica fino em cada plataforma.

## 1. Nomes dos modelos

O app terá três modelos, e os nomes aparecem iguais no seletor, nos avisos, no título do documento e no nome sugerido do arquivo:

| Enum (`TipoRelatorio`) | Nome na tela e no documento | Hoje |
|---|---|---|
| `Simplificado` (novo) | **Relatório Simplificado** | não existe |
| `Fotografico` | **Relatório Fotográfico** | "Relatório fotográfico" |
| `Ficha` | **Ficha de Obra** | "Ficha da obra + fotos" |

- O seletor tem três botões, na ordem Simplificado, Fotográfico, Ficha de Obra.
- O padrão de um rascunho novo continua sendo o Fotográfico. Os rascunhos antigos continuam abrindo, e o valor do enum que não existe cai no Fotográfico, como já acontece hoje.
- Ao trocar de modelo aparece o mesmo aviso de hoje ("Nada foi perdido"), com os nomes novos.
- Nome sugerido do arquivo: "Relatório Simplificado - Escola - aaaa-mm-dd". Os outros modelos mantêm o nome de hoje.
- Onde trocar os nomes: `RelatorioTela.xaml`, `RelatorioVm.Ficha.cs`, `RelatorioDados.razor`, `DesenhoRelatorio.cs`, `GeradorRelatorio.cs` e `CabecalhoRelatorio.NomeSugerido`. Os textos dos testes também mudam.

## 2. Relatório Simplificado

O objetivo é escrever mais texto e mostrar mais fotos com menos papel. O cabeçalho completo sai só na primeira página.

### Página 1
- Cabeçalho completo, como no Fotográfico: escola, contrato, lote, contratada, portaria, fiscal, SEI e objeto, só os campos preenchidos.
- Data ou período abaixo do título (seção 3).
- **Descrição geral com formatação** (tópicos, negrito, título), até **700 caracteres** contando só o texto. A descrição sai com as linhas e tópicos que o usuário escreveu e nunca vira linha corrida.
- **Fotos na página 1:** o usuário escolhe 6, 4, 2 ou nenhuma, e o **padrão é 4**.
  - Se o texto não couber com a escolha feita, o paginador avisa: "A descrição não cabe com 6 fotos na primeira página; escolha 4 ou menos". O app nunca corta texto.
  - Com "nenhuma", a página 1 tem só o cabeçalho e a descrição, e as fotos começam na página 2.

### Páginas seguintes
- **Sem cabeçalho.** As fotos sobem até o topo da margem e ficam maiores.
- **6 fotos por página (padrão) ou 8.** As opções de 1 ou 2 fotos não entram aqui, porque o modelo é para muitas fotos.
- Embaixo de cada foto vão a legenda ("Foto 01 — legenda") e, se a foto tiver item, o nome do item, como no Fotográfico com "item na foto".
- **Rodapé pequeno** em todas as páginas: "Escola · 07/12/2026 a 11/12/2026" à esquerda e "Página X de Y" à direita. É o rodapé de hoje, com o período quando houver.
- O modelo não tem faixa de item nem ficha. Os itens aparecem só na linha embaixo de cada foto, e só se existirem.
- **Assinaturas**, se marcadas, ficam no fim da última página, como hoje, e nunca sozinhas numa página.

### Opções que não se aplicam
- O modo "Legenda + descrição do serviço" limita a 4 fotos por página no Fotográfico. No Simplificado, a pergunta 1 do fim decide se ele fica disponível; a proposta é deixá-lo **desligado**.
- Foto de abertura, modalidade, término e situação são da Ficha de Obra. Ficam guardados no rascunho e não aparecem.

### Core
- `TipoRelatorio.Simplificado` e, em `OpcoesRelatorio`, `FotosNaPrimeira` (0, 2, 4 ou 6; padrão 4) e `MaximoDaDescricaoSimplificada = 700`.
- O `PaginadorRelatorio` ganha o ramo do Simplificado:
  - na página 1, o topo das fotos fica abaixo do cabeçalho e da descrição medida;
  - nas demais páginas, o topo é a margem.
  - A grade (`GradeRelatorio`) de 6 e de 8 é recalculada para a altura livre maior.
- A descrição formatada do Simplificado é desenhada pelo **mesmo código que a Ficha de Obra já usa** para as observações (`FichaRelatorio`, linhas ricas com `TextoRico.Quebrar`). Esse código é reaproveitado, não duplicado.
- A prévia da tela e o PDF continuam desenhando o mesmo plano (`DesenhoRelatorio`). O Excel segue o mesmo plano, como hoje.

## 3. Data ou período (nos três modelos)

- Ao lado do campo Data há uma **chave (switch) "Data | Período"**.
  - **Data:** um campo, como hoje.
  - **Período:** dois campos, "De" e "Até", ambos obrigatórios quando a chave está em Período.
  - Ao trocar de Data para Período, a data atual vira o "Até" e o "De" fica vazio. Ao voltar para Data, fica o "Até".
- Avisos: "De" depois de "Até" impede gerar. Período com mais de 31 dias apenas avisa, sem impedir.
- **No documento:**
  - No Fotográfico e no Simplificado, abaixo do título aparece "Período: 07/12/2026 a 11/12/2026". Com data única continua a data por extenso de hoje.
  - Na Ficha de Obra, a linha "DATA DA VISTORIA" vira "PERÍODO DA VISTORIA" com "07/12/2026 a 11/12/2026".
  - Rodapé: "Escola · 07/12/2026 a 11/12/2026".
- **Nome sugerido do arquivo:** usa a data **final** (`aaaa-mm-dd`). Assim a ordenação por nome continua cronológica.
- Core: `DadosRelatorio` ganha `DateOnly? Inicio`, e `Data` passa a valer como o fim. Com `Inicio` nulo, é data única. Os rascunhos antigos não mudam: falta o `Inicio`, então é data única.
- **Celular:** a mesma chave aparece na tela de dados, com área de toque de 44 px ou mais. O rascunho grava `Inicio`.

## 4. Relatório Fotográfico: descrição maior e com linhas

- `MaximoDaDescricaoGeral` passa de 300 para **450**. O contador ("x de 450") e o aviso de perto do limite acompanham a mudança.
- Hoje o Fotográfico achata o texto (`TextoRico.Plano`) numa linha só, e é isso que deixa "tudo junto" no PDF. Passa a sair **com as linhas e tópicos** que o usuário escreveu, desenhados com as mesmas linhas ricas da seção 2.
- No Fotográfico o cabeçalho, com a descrição, se repete em todas as páginas, como hoje. Uma descrição de 450 caracteres em tópicos ocupa mais altura, e o paginador já mede o cabeçalho real. Se as fotos ficarem pequenas demais, o app avisa e sugere o Relatório Simplificado. Ver a pergunta 2 do fim.
- Excel: a célula da descrição recebe as quebras de linha (`\n` com quebra automática) e os marcadores "•", com a altura da linha calculada como hoje.

## 5. Editor de texto: tópicos e colagem (PC e celular)

A pesquisa do relatório "Listas e colagem no editor", feita fora do repositório, estudou como o Word e o Google Docs tratam listas e colagem. A conclusão é que **no Word cada parágrafo é um item**. Enter num item vazio encerra a lista. Backspace no início do item tira o marcador. "- " no começo da linha vira tópico, e um Desfazer volta. Para pôr um título acima de uma lista, o Word usa Enter no início do primeiro item e depois tira o marcador. O nosso editor deve fazer o mesmo.

### 5.1 Causas encontradas no código (PC)
1. **Os botões da barra pegam o foco.** O clique em "• Tópicos" dispara `LostKeyboardFocus` → `TextoSaiu`, que grava e **recarrega o documento inteiro** (`CarregarTexto`). A seleção e o Desfazer se perdem, e o `ToggleBullets` age só no começo do texto. É a causa provável de "o tópico fica só no primeiro".
2. **`EditorRico.Html` grava `LineBreak` como espaço.** Linhas coladas de Word ou Outlook (RTF com `\line`) ou separadas com Shift+Enter viram um bloco só, e é por isso que tudo sai junto no relatório.
3. **A linha em branco** antes e depois da lista vem da margem automática que o tema do WPF dá à `List`.
4. **O título acima da lista some.** O `EditorRico` descarta blocos vazios e o documento é recarregado ao perder o foco, então o parágrafo vazio que o usuário criou some antes de ele digitar.
5. **Backspace no início de um item que não é o primeiro** cria um parágrafo de continuação dentro do item anterior. O app grava esse parágrafo como tópico, e o marcador "volta".

### 5.2 Correções no PC (`RelatorioTela.xaml(.cs)`, `EditorRico.cs`)
Na ordem de prioridade:
1. Os botões da barra do editor ganham `Focusable="False"`. O documento **nunca é recarregado enquanto o editor está em uso**: `TextoSaiu` só grava, e a recarga acontece só ao abrir um rascunho ou trocar de modelo.
2. **Colagem** (`DataObject.AddPastingHandler`):
   - usa sempre o texto puro (`UnicodeText`) e ignora RTF e XAML;
   - normaliza as quebras (`\r\n`, `\r`, U+2028, U+2029, U+0085, `\v` → `\n`);
   - tira espaços duros e caracteres invisíveis e descarta linhas vazias;
   - cada linha vira um parágrafo.
   O WPF já faz um parágrafo por linha com texto puro. O handler garante isso também para o que vem do Word ou do Outlook.
3. **Serialização sem perdas:** `LineBreak` vira parágrafo novo, e não espaço. O parágrafo de continuação dentro de um item vira parágrafo solto. O parágrafo vazio no meio do texto é mantido enquanto se edita e só sai no texto final.
4. **Botão "• Tópicos" próprio**, no lugar do `ToggleBullets`:
   - se alguma linha selecionada está sem marcador, aplica a todas; se todas têm, tira de todas;
   - funciona com seleção mista, como título solto mais itens;
   - junta com a lista vizinha;
   - a operação inteira entra entre `BeginChange()` e `EndChange()`, então um Ctrl+Z desfaz.
   O mesmo vale para "1. Numerada".
5. **Margens normalizadas:** um estilo implícito para `List` e `Paragraph` dentro do editor tira a linha em branco falsa.
6. **Teclado como no Word:**
   - Enter num item vazio sai da lista; o WPF já faz isso e só precisa de teste.
   - Backspace no início do item tira o marcador daquele item.
   - Shift+Enter cria uma linha nova sem marcador, ou seja, um parágrafo.
7. **Autoformatação:** "- ", "* " ou "• " no começo de uma linha vazia vira tópico; o primeiro Ctrl+Z ou Backspace desfaz. "1. " vira numerada.
8. Atalho **Ctrl+Shift+L** para tópicos, o mesmo do Word.

### 5.3 Correções no celular (`editor.js`)
1. Os botões da barra tratam `pointerdown` com `preventDefault()`, para o teclado não fechar e a seleção não se perder, e guardam e restauram o `Range` antes do comando. A área de toque é de 44 a 48 px.
2. **Colagem:** lê `text/plain`, normaliza como no PC e insere **um `<p>` por linha**. Hoje o `insertText` põe todas as linhas num bloco só, com `<br>`.
3. `defaultParagraphSeparator = 'p'`, o editor começa com `<p><br></p>` e, depois de cada entrada, um normalizador converte `div` em `p` e divide `p` com `<br>` em vários `p`.
4. **Lista feita pelo próprio editor**, sem `execCommand('insertUnorderedList')`, que é obsoleto e coloca marcador só na primeira linha. A regra é a mesma do PC (aplica a todas ou tira de todas). O editor tem pilha própria de Desfazer (botão ↶ na barra).
5. **`beforeinput`** em vez de `keydown`, porque o Gboard não envia teclas confiáveis:
   - `insertParagraph` num `<li>` vazio fecha a lista;
   - `deleteContentBackward` no início do `<li>` vira `<p>`;
   - por segurança, há uma verificação depois do `input`;
   - nada é feito durante a composição (`isComposing`).
6. A autoformatação "- " + espaço funciona igual ao PC.

### 5.4 Novidades (além do Word)
- **Colar como lista** (botão na barra, PC e celular, e também ao colar quando a pergunta 3 for aprovada). Ele pega o texto da área de transferência, por exemplo uma mensagem do WhatsApp, e:
  - remove marcas como "- ", "– ", "• ", "* " e "1. " do começo das linhas;
  - **mantém o ";"** no fim da linha (decisão do usuário);
  - descarta linhas vazias e espaços repetidos;
  - se a **primeira linha** termina com ":", ou não tem ";" enquanto as outras têm, ela vira **título em negrito, sem marcador**, e as demais viram tópicos;
  - um Ctrl+Z (ou ↶) desfaz tudo.
- **Inserir itens como tópicos** (botão, quando o relatório tem itens): insere no cursor o título "Serviços realizados no período:" (ou "...na data:" quando é data única), em negrito, e um tópico por item com o nome e o local. O título pode ser editado depois.
- **Título acima de lista pronta:** basta Enter no início do primeiro item e depois Backspace, como no Word. Isso passa a funcionar de forma confiável com as correções acima. Os testes da seção 6 cobrem esse caso.

### 5.5 Core compartilhado
- Uma função pura, `TextoRico.DeColagem(string texto, bool comoLista)`, devolve os blocos (título e tópicos) a partir do texto colado. O PC e o celular usam a mesma função; o celular a chama pelo lado C#, via ponte do Blazor.
- `TextoRico.Plano` deixa de ser usado no documento e fica só onde o texto precisa ser uma linha, como o nome do arquivo e as buscas.
- A contagem de caracteres (450 ou 700) conta o texto, sem marcadores nem quebras.

## 6. Testes

**Core** (Linux):
- `DeColagem`:
  - mensagem de WhatsApp sintética com título e linhas com "- " e ";";
  - `\r\n` misturado com U+2028;
  - linhas vazias;
  - numeração "1." e "1)";
  - texto sem título.
- Paginador do Simplificado:
  - 0, 2, 4 e 6 fotos na página 1;
  - 6 e 8 nas demais;
  - descrição de 700 caracteres em 12 tópicos cabe com 4 fotos;
  - aviso quando não cabe com 6;
  - páginas 2 em diante sem cabeçalho;
  - rodapé com período.
- Período:
  - texto do cabeçalho, do rodapé e da Ficha;
  - nome do arquivo com a data final;
  - "De" depois de "Até" impede gerar;
  - rascunho antigo abre como data única.
- Fotográfico: a descrição de 450 caracteres em tópicos sai em linhas, e não junta.

**Documentos:**
- PDF real lido com PdfPig:
  - cada tópico em sua linha;
  - "Período: 07/12/2026 a 11/12/2026";
  - nenhuma reticência;
  - número de páginas esperado com 50 fotos (Simplificado com 6 e com 8).
- Excel com quebras de linha na descrição.

**App (Windows, CI):**
- `EditorRico` ida e volta:
  - `LineBreak` vira dois parágrafos;
  - continuação dentro do item vira parágrafo;
  - parágrafo vazio preservado durante a edição.
- Tela de verdade:
  - colar 5 linhas, selecionar tudo, clicar em Tópicos e conferir 5 itens;
  - pôr título acima da lista com Enter e Backspace;
  - a chave Data/Período.
- Foto da tela com o Simplificado.

**Celular** (bUnit e testes do JS, se houver):
- colagem vira `<p>` por linha;
- tópicos em várias linhas;
- `beforeinput` simulado para Enter e Backspace.

**Peso e estresse:** 200 fotos no Simplificado com 8 por página, prévia e PDF dentro do tempo dos testes atuais.

**Teste manual no Windows e no Android** (não dá para automatizar tudo): colar do WhatsApp Desktop, do WhatsApp Web e do Gboard. Antes de implementar a colagem, registrar os formatos que cada um põe na área de transferência.

## 7. Ordem de implementação

Cada passo vira um commit com testes e CI verde.

1. **Editor** (seção 5), primeiro no PC e depois no celular, mais `DeColagem` no Core. É o que mais incomoda hoje.
2. **Período** (seção 3) nos três modelos.
3. **Fotográfico com 450 caracteres em linhas** (seção 4).
4. **Relatório Simplificado** (seção 2) e os nomes novos (seção 1).
5. Atualizar ARQUITETURA, seção 13 (nova 13.x "Relatório Simplificado e editor"), PROGRESSO e CONVERSA, e apagar este plano.

## 8. Perguntas ao usuário

1. No Simplificado, o modo "Legenda + descrição do serviço" (texto longo embaixo de cada foto) fica fora? Proposta: **fora**, só legenda e item.
2. No Fotográfico, a descrição de 450 caracteres em tópicos se repete em todas as páginas, como hoje, e as fotos ficam menores. Ou ela passa a sair só na primeira página, como no Simplificado? Proposta: **manter como hoje** e avisar quando as fotos ficarem pequenas.
3. Ao colar várias linhas que começam com "-" ou "•", o app converte direto em tópicos (Ctrl+Z volta) ou só converte pelo botão "Colar como lista"? Proposta: **converter direto**, porque é o caso do WhatsApp.
4. O título padrão de "Inserir itens como tópicos" fica "Serviços realizados no período:" (ou "na data:")?
