# Plano: visualizar e editar PDF (só no PC)

Fase de planejamento. Nada implementado. Revisão de 04/12/2026, com as respostas do usuário e o estudo de PDFs reais (analisados fora do repositório; ver seção 3).

## 1. Decisões do usuário

- **Só no PC.** A parte de PDF não vai para o celular.
- **Sem assinatura no app.** No lugar, um **carimbo de identificação** posicionável, para a pessoa assinar por cima (seção 7).
- **Ao salvar, tudo fica fixo na página, como impresso** (achatado). Não sobram comentários editáveis.
- **Todo tipo de PDF:** sem padrão de origem, tamanho ou forma; o app não pode supor nenhum.
- **Edição do texto já escrito:** fora do plano (confirmado). Fica só a correção por cima, com aviso.
- **Carimbo:** só nome, cargo e número do documento, todos opcionais; o que estiver vazio não aparece.
- **Páginas em branco:** o app só marca para revisar; nunca apaga sozinho.
- **PDF para Excel:** precisa melhorar (seção 9).

## 2. O que o Adobe Acrobat oferece (estudo)

| Grupo do Acrobat | Funções |
|---|---|
| Visualizar | miniaturas, zoom, ajustar à largura ou à página, página única ou contínua, girar a vista, busca, marcadores, prévia de impressão |
| Organizar páginas | girar, apagar, extrair, inserir, substituir, dividir, arrastar para reordenar |
| Editar PDF | editar texto existente com reajuste, adicionar texto, imagens, links, cortar página, cabeçalho e rodapé, marca d'água, numeração |
| Preencher e assinar | digitar em qualquer lugar, ✓, ✗, ●, data, iniciais e assinatura |
| Comentar | realce, sublinhado, tachado, caixa de texto, formas, setas, desenho à mão, notas, carimbos |
| Preparar formulário | criar, mover e redimensionar campos |
| Ocultar (redação) | apagar de vez trechos e imagens, limpar dados escondidos |
| Outros | comprimir, senha, comparar, OCR, medir, exportar para Word ou Excel |

O app já tem juntar, separar, fotos em PDF, reduzir, logo e numeração, e PDF para Excel.

## 3. O que os PDFs reais mostraram

Cinco exemplos do usuário, analisados só aqui (nada versionado; aqui só as características):

| Tipo | Como é por dentro | O que isso exige do app |
|---|---|---|
| Despacho do SEI (2 páginas) | gerado digitalmente, com texto; a 2ª página está quase em branco (só uma linha e o rodapé); rodapé com código de autenticidade | detectar página quase em branco; avisar que a cópia editada não confere com o código de autenticidade |
| Cronograma "assinado" (1 página) | a aparência da assinatura digital está na página, mas o arquivo **não tem mais a assinatura** (foi "impresso" de novo em PDF) | não basta procurar assinatura no arquivo: o texto "Assinado de forma digital" também deve gerar aviso |
| Medição de uma contratada (97 páginas, 15 MB) | **toda escaneada** (sem texto); tabelas deitadas dentro de páginas em pé; assinaturas à mão e carimbos de protocolo | girar por página; a prévia tem de ser rápida com PDF pesado; busca só com OCR |
| Medições de outra contratada (27 e 28 páginas, 34 e 38 MB) | escaneadas no começo e digitais no fim; **mistura A4 e A1** (pranchas de projeto); uma página de cabeça para baixo | girar 180°; miniaturas proporcionais ao tamanho real; zoom forte para pranchas A1; ajustar à página |

**Conclusões:**
- O caso mais comum é o **PDF escaneado**: não há texto para editar, só a imagem. Isso reforça que a edição deve ser **por cima** (carimbo, texto, marcas), não no texto existente.
- **Girar, apagar página em branco e reordenar** são as funções de maior uso.
- **Desempenho:** a prévia tem de abrir na hora e desenhar as páginas aos poucos, mesmo com 100 páginas escaneadas e pranchas A1.

## 4. Dá para fazer com precisão?

| Nível | Funções | Por quê |
|---|---|---|
| **Precisa (sem perda)** | visualizar; girar, apagar, reordenar, inverter, inserir, extrair e duplicar páginas; texto digitado em qualquer lugar; ✓, ✗, data; formas, setas, realce, desenho à mão; carimbo de identificação; preencher formulários; mover campos de formulário | Só reorganiza ou acrescenta por cima. O conteúdo original fica intacto. |
| **Boa, com aviso** | "corrigir" um trecho cobrindo com branco e escrevendo por cima | No papel fica certo; num PDF digital, o texto antigo continua por baixo e pode ser copiado. |
| **Fora do plano** | editar o texto existente com reajuste; ocultação definitiva; comparar arquivos | O PDF guarda letras soltas, com fontes parciais; em PDF escaneado nem há texto. |

## 5. Regras

- **O original nunca é alterado.** A edição gera `nome (editado).pdf`, com prévia antes de salvar. Não sobrescreve arquivo existente sem confirmação.
- **Tudo é achatado ao salvar:** o que foi acrescentado vira parte da página.
- **Aviso de documento oficial**, antes de editar, quando houver:
  - assinatura digital no arquivo ("a assinatura deixará de valer na cópia");
  - aparência de assinatura digital no texto ("Assinado de forma digital", "assinado eletronicamente");
  - código de autenticidade do SEI ("a cópia editada não confere com o código de autenticidade").
  O aviso não bloqueia: o usuário decide.
- **PDF com senha:** mensagem específica, sem contornar.
- **Desfazer e Refazer** em tudo, até salvar.
- Nenhum logo SPOBRAS em documento de terceiros.

## 6. Visualizar (em todas as ferramentas da tela PDF)

- **Onde:** ao clicar num arquivo da lista, a prévia abre ao lado (embaixo, em janela estreita).
- **Prévia:**
  - miniaturas na lateral, proporcionais (A1 parece A1, página deitada parece deitada);
  - página grande com zoom (+, −, Ctrl+roda), ajustar à largura e à página, até 800% para pranchas;
  - página única ou rolagem contínua; ir para a página digitada; Page Up e Page Down;
  - busca de texto quando o PDF tem texto (escaneado mostra "sem texto: busca indisponível").
- **Por ferramenta:**
  - **Separar:** clique na miniatura marca ou desmarca.
  - **Juntar:** mostra o resultado na ordem da lista.
  - **Logo e numeração:** mostra a posição real.
  - **Reduzir:** compara antes e depois numa página ampliada.
- **Desempenho:** desenha só as páginas visíveis, em segundo plano, com memória limitada. Meta: abrir PDF de 100 páginas escaneadas em menos de 1 s e rolar sem travar.

**Motor de desenho (decidir na prova):** o leitor que já vem no Windows (`Windows.Data.Pdf`, nada a instalar) ou o PDFium (motor do Chrome, licença BSD, cerca de 5 MB). Como agora é só PC, o leitor do Windows ganha força. A prova decide por fidelidade (pranchas A1, escaneados, formulários) e velocidade.

## 7. Carimbo de identificação (no lugar da assinatura)

Um quadro com linhas que o usuário preenche e posiciona na página, para assinar por cima depois de impresso ou na versão digital.

```
┌──────────────────────────┐
│                          │  ← espaço para assinar
│  ______________________  │
│  NOME COMPLETO           │
│  Cargo                   │
│  Documento: número       │
└──────────────────────────┘
```

- **Três linhas, todas opcionais:** nome, cargo e número do documento. O rótulo do número é livre (CREA, CPF, RF…) ou nenhum. Linha vazia não aparece, nem deixa espaço (regra do projeto inteiro). Sem nenhuma linha, sobra só o espaço de assinar.
- **Meus carimbos:** salvar vários modelos (por exemplo, "Fiscal" e "Engenheiro") e escolher na hora.
- **Formato:**
  - com ou sem moldura;
  - com ou sem a linha de assinatura;
  - alinhamento centralizado ou à esquerda;
  - tamanho da letra (pequeno, médio, grande).
- **Posicionar:** arrastar na prévia, redimensionar pelas alças e encaixar nas margens.
- **Onde colocar:**
  - "só nesta página";
  - "na última página";
  - "em todas as páginas, no mesmo lugar".
- **Dados pessoais:** os carimbos ficam só no PC, na pasta de dados do app. Nunca vão para o repositório, para relatório de erro ou para o histórico com o conteúdo.
- **Não é assinatura:** o app deixa claro que o carimbo só identifica e que a assinatura é feita por cima.

## 8. Editar PDF (ferramenta nova)

Sétima opção na tela PDF, com a prévia grande, a barra de ferramentas em cima e as miniaturas na lateral.

**Páginas (por miniaturas):**
- arrastar para reordenar, com seleção em lote (Ctrl e Shift);
- girar 90° e 180°, na página ou na seleção;
- inverter a ordem de todas ou só da seleção;
- apagar, duplicar e extrair;
- "procurar páginas em branco": marca as quase vazias (só rodapé ou uma linha) para você revisar e apagar; nunca apaga sozinho;
- inserir página em branco, outro PDF ou fotos.

**Por cima da página (achatado ao salvar):**
- **Texto:** clicar e digitar; letra, tamanho, cor, negrito e alinhamento; mover e redimensionar.
- **Marcas:** ✓, ✗, ●, linha e data de hoje.
- **Carimbo de identificação** (seção 7).
- **Formas e destaque:** retângulo, elipse, seta, realce e desenho à mão.
- **Imagem:** inserir, mover e redimensionar.
- **Corrigir trecho:** retângulo branco com texto por cima, com aviso.

**Formulários:** preencher campos e mover ou redimensionar os existentes. Ao salvar, também ficam fixos.

## 9. PDF para Excel: o que deu errado e como melhorar

### 9.1 O caso

Um despacho do SEI (2 páginas de texto corrido, com cabeçalho centralizado e em negrito, logo, selo e rodapé) virou planilha. Analisado aqui, sem versionar.

O que saiu:
- **Cada linha do PDF virou uma linha da planilha.** Os parágrafos ficaram partidos no meio da frase, onde o PDF quebrava a linha.
- **A formatação sumiu:** tudo em letra 11, sem negrito e alinhado à esquerda (no PDF o cabeçalho é centralizado e em negrito).
- **As células são mescladas em duas colunas estreitas (A e B) sem quebra de linha,** então o texto passa da borda ou é cortado.
- **O rodapé saiu diferente em cada página:** numa página numa célula só, na outra partido em duas colunas.
- **"fi" e "fl" como uma letra só:** saíram como "ﬁrmado" e "Veriﬁca-se". Quem procura "firmado" no Excel não acha.
- **Logo, selo do SEI, espaços e a separação entre as páginas se perderam.**

### 9.2 Causas (no código atual, `TabelaPdf.cs`)

1. **Tudo é tratado como tabela.** Não existe a ideia de "página de texto": página sem grade vai para a leitura de colunas pelo alinhamento, que põe cada linha visual numa linha da planilha.
2. **Na página sem grade, a formatação é jogada fora.** A leitura com grade guarda negrito, tamanho, cor e alinhamento, mas a leitura pelo alinhamento cria a célula só com o texto.
3. **Uma linha sozinha cria colunas.** O rodapé da página 2 tem um vão grande no meio e, por ser a única linha da página, esse vão virou um corte de coluna.
4. **Ligaduras não são desfeitas:** o PDF guarda "fi" como um caractere só (U+FB01), e o app copia como está.
5. **Larguras e altura:** as colunas saem com a largura dos vãos, não do texto, e as células mescladas não quebram linha.
6. **Imagens e páginas:** imagens não entram e não há quebra de página entre as páginas do PDF.

### 9.3 Como outros programas fazem

- **Adobe Acrobat (exportar para Excel):** escolhe uma planilha por tabela, por página ou para o documento todo, e define separador decimal e de milhar. Tenta manter texto e formatação.
- **ABBYY FineReader:** analisa a página em **áreas** (texto, tabela, imagem) antes de converter. Tem a opção **"ignorar o texto fora das tabelas"** e "uma planilha por página".
- **Camelot e Tabula (só tabelas):** dois modos, **"com linhas"** (pela grade) e **"sem linhas"** (pelos espaços). A pessoa pode marcar a área da tabela e onde ficam as colunas. Texto fora da tabela é ignorado.
- **Ponto em comum:** primeiro separar o que é tabela do que é texto, e deixar a pessoa escolher o que quer na planilha.

### 9.4 Proposta

1. **Separar texto de tabela:**
   - Por página e por área: grade de linhas, ou colunas que se repetem em várias linhas seguidas, é **tabela**; o resto é **texto**.
   - Um corte de coluna só vale se pelo menos 3 linhas seguidas o respeitarem (resolve o rodapé partido).
2. **Escolha na tela, com prévia:**

   | Opção | O que faz |
   |---|---|
   | **Só as tabelas** (padrão quando o PDF tem tabela) | O texto em volta fica de fora ou vai para uma aba "Texto", à escolha. |
   | **Página como está** (padrão quando não há tabela) | O texto sai em blocos, com a largura da página e quebra de linha. Os parágrafos são refeitos, e o negrito, o tamanho e o alinhamento são mantidos. Há quebra de página entre as páginas do PDF. Imagens, só se marcado. |
   | **Uma aba por página** ou **tudo numa aba** | Como no Adobe e no ABBYY. |

3. **Refazer parágrafos:** linhas seguidas com a mesma margem e o mesmo espaçamento, sem linha em branco entre elas, viram um parágrafo só, e a palavra partida com hífen no fim da linha volta inteira. Título, assinatura e rodapé (centralizados ou isolados) ficam como estão.
4. **Manter a formatação também sem grade:** negrito (pelo nome da fonte), tamanho, cor e alinhamento (comparando o centro da linha com o centro da página).
5. **Desfazer ligaduras:** "ﬁ", "ﬂ", "ﬀ", "ﬃ", "ﬄ" viram letras normais. Só esses caracteres; o resto do texto não muda.
6. **Aviso honesto:** se o PDF não tem nenhuma tabela, a tela avisa: "Este PDF é só texto. No Excel ele fica como texto em blocos; para editar como documento, o Word é melhor." Converter para Word fica como ideia futura (seção 11).
7. **Marcar a área à mão (depois):** na prévia, arrastar um retângulo em volta da tabela e, se precisar, onde ficam as colunas, como no Tabula. Serve para os casos difíceis.
8. **Testes:** PDFs sintéticos com as mesmas características: ofício com cabeçalho centralizado e negrito, parágrafos longos, ligaduras, rodapé com vão, página quase em branco, tabela no meio do texto. Conferir que o texto e os números não se perdem e que a planilha abre sem reparo.

## 10. Ordem sugerida

1. **Prova (sem tela):**
   - desenhar com o leitor do Windows e com o PDFium os tipos da seção 3;
   - gravar texto, carimbo, giro e reordenação com o PDFsharp (já no app);
   - conferir no Adobe e no navegador.
   Os PDFs reais ficam só na análise; os testes usam PDFs sintéticos com as mesmas características (escaneado, A1 misturado com A4, página girada, página quase em branco).
2. **PDF para Excel** (seção 9): corrige uma ferramenta que já existe, então pode vir antes. A prévia com marcação de área entra depois da etapa 3.
3. **Visualizar** nas ferramentas atuais.
4. **Editar · páginas.**
5. **Editar · por cima e carimbo.**
6. **Editar · formulários.**

Cada etapa: testes de unidade e estresse (PDF de 500 páginas e de 40 MB), testes de tela no CI, beta tester e `PROGRESSO.md`.

## 11. Perguntas abertas

1. **PDF para Excel:** o padrão "só as tabelas" quando há tabela e "página como está" quando não há, como na seção 9.4, está bom?
2. **Imagens (logo, selo, fotos):** devem entrar no Excel ou basta o texto?
3. **Converter PDF para Word:** interessa como ideia futura, para documentos de texto como despachos e ofícios?
