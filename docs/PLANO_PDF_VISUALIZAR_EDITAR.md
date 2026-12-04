# Plano: visualizar e editar PDF (só no PC)

Fase de planejamento. Nada implementado. Revisão de 04/12/2026, com as respostas do usuário e o estudo de PDFs reais (analisados fora do repositório; ver seção 3).

## 1. Decisões do usuário

- **Só no PC.** A parte de PDF não vai para o celular.
- **Sem assinatura no app.** No lugar, um **carimbo de identificação** posicionável, para a pessoa assinar por cima (seção 7).
- **Ao salvar, tudo fica fixo na página, como impresso** (achatado). Não sobram comentários editáveis.
- **Todo tipo de PDF:** sem padrão de origem, tamanho ou forma; o app não pode supor nenhum.
- **Edição do texto já escrito:** fora do plano (o usuário não se opôs; confirmar na seção 10).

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

- **Linhas livres:** nome, cargo e documento. O rótulo do documento é livre (CREA, CPF, RF, matrícula, OAB…) e pode ficar vazio. Linha vazia não aparece (regra do projeto inteiro).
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
- "procurar páginas em branco": marca as quase vazias para revisar e apagar, sem apagar sozinho;
- inserir página em branco, outro PDF ou fotos.

**Por cima da página (achatado ao salvar):**
- **Texto:** clicar e digitar; letra, tamanho, cor, negrito e alinhamento; mover e redimensionar.
- **Marcas:** ✓, ✗, ●, linha e data de hoje.
- **Carimbo de identificação** (seção 7).
- **Formas e destaque:** retângulo, elipse, seta, realce e desenho à mão.
- **Imagem:** inserir, mover e redimensionar.
- **Corrigir trecho:** retângulo branco com texto por cima, com aviso.

**Formulários:** preencher campos e mover ou redimensionar os existentes. Ao salvar, também ficam fixos.

## 9. Ordem sugerida

1. **Prova (sem tela):**
   - desenhar com o leitor do Windows e com o PDFium os tipos da seção 3;
   - gravar texto, carimbo, giro e reordenação com o PDFsharp (já no app);
   - conferir no Adobe e no navegador.
   Os PDFs reais ficam só na análise; os testes usam PDFs sintéticos com as mesmas características (escaneado, A1 misturado com A4, página girada, página quase em branco).
2. **Visualizar** nas ferramentas atuais.
3. **Editar · páginas.**
4. **Editar · por cima e carimbo.**
5. **Editar · formulários.**

Cada etapa: testes de unidade e estresse (PDF de 500 páginas e de 40 MB), testes de tela no CI, beta tester e `PROGRESSO.md`.

## 10. Perguntas abertas

1. Confirma que editar o texto já escrito fica fora (só a correção por cima, com aviso)?
2. O carimbo precisa de mais alguma linha fixa, como órgão ou unidade, ou nome, cargo e documento bastam?
3. Página quase em branco: só marcar para você revisar (sugestão) ou apagar direto com Desfazer?
