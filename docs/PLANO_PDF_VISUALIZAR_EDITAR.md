# Plano: visualizar e editar PDF

Fase de planejamento (04/12/2026). Nada implementado. Ver as perguntas da seção 8.

## 1. O que o usuário pediu

- **Visualizar:** ao escolher um PDF na tela PDF, ver as páginas antes de agir, como numa prévia de impressão. Deve dar para ler, ampliar, ir para qualquer página e ver o resultado das edições.
- **Editar:** funções parecidas com as do Adobe Acrobat, como inverter e reordenar páginas, escrever ou digitar sobre o PDF e mudar campos de lugar.
- **Pergunta:** isso é possível com precisão?

## 2. O que o Adobe Acrobat oferece (estudo)

Agrupado como no Acrobat atual ("Todas as ferramentas"):

| Grupo do Acrobat | Funções |
|---|---|
| Visualizar | miniaturas na lateral, zoom, ajustar à largura ou à página, página única, duas páginas ou rolagem contínua, girar a vista, busca de texto, marcadores, modo leitura e prévia de impressão |
| Organizar páginas | girar, apagar, extrair, inserir (de outro PDF, página em branco ou foto), substituir, dividir e arrastar miniaturas para reordenar |
| Editar PDF | editar o texto existente (o parágrafo se reajusta), adicionar texto, adicionar, trocar, mover e redimensionar imagens, links, cortar página, cabeçalho e rodapé, marca d'água, fundo e numeração |
| Preencher e assinar | digitar em qualquer lugar, marcas (✓, ✗, ●), linha, data, iniciais e assinatura desenhada, digitada ou em imagem |
| Comentar | nota, realce, sublinhado, tachado, caixa de texto, setas e formas, desenho à mão livre e carimbos |
| Preparar formulário | detectar campos, criar, mover e redimensionar campos, propriedades e ordem de tabulação |
| Ocultar (redação) | apagar de vez trechos e imagens, procurar e ocultar, e limpar os dados escondidos do arquivo |
| Outros | comprimir, proteger com senha, comparar arquivos, OCR, medir e exportar para Word ou Excel |

O app já faz parte disso: juntar, separar, fotos em PDF, reduzir tamanho, logo e numeração, e PDF para Excel.

## 3. Resposta direta: dá para fazer com precisão?

**Dá, para a maior parte do que se usa no dia a dia.** Edições que **acrescentam** coisas ao PDF ou **mexem nas páginas inteiras** são precisas e não estragam o conteúdo. Mexer no **texto que já está escrito** no PDF, como o Adobe faz, é outra história:

| Nível | Funções | Por quê |
|---|---|---|
| **Precisa (sem perda)** | visualizar; girar, apagar, reordenar, inserir, extrair e duplicar páginas; digitar texto em qualquer lugar; ✓, ✗, data, assinatura em imagem; realce, sublinhado, tachado, formas, setas, desenho e notas; carimbos; preencher formulários; mover e redimensionar campos de formulário | Só reorganiza ou acrescenta camadas. O conteúdo original fica intacto. |
| **Boa, com limite claro** | "corrigir" um trecho: cobrir com um retângulo branco e escrever por cima; trocar ou mover uma imagem existente | Fica certo no papel, mas o texto antigo continua no arquivo, por baixo, e ainda pode ser copiado. |
| **Não recomendado** | editar o texto existente com reajuste do parágrafo, como no Adobe | O PDF guarda as letras soltas, em posições fixas, e muitas vezes só com as letras que o documento usou. Sem a letra "ç" na fonte embutida, não dá para escrever "ç" naquela fonte. Até o Adobe erra nisso. |
| **Ocultação de verdade** | apagar trechos de vez | Só é seguro transformando a página em imagem e perdendo o texto selecionável. Fazer de outro jeito pode deixar o dado escondido no arquivo. |

**Sugestão:** fazer as funções precisas e a correção com aviso. A edição do texto existente fica fora; quem precisar usa o Adobe.

## 4. Regras que continuam valendo

- **O original nunca é alterado.** Toda edição gera um arquivo novo (`nome (editado).pdf`), com prévia antes de salvar.
- **PDF assinado digitalmente** (como o N.R.T. da imagem): qualquer edição invalida a assinatura. O app avisa antes, em vermelho ("A assinatura digital deixará de valer na cópia editada"), e só segue com confirmação. Só visualizar não mexe em nada.
- **PDF com senha:** mensagem específica, sem tentar contornar.
- **Desfazer e Refazer** em toda edição, até salvar.
- Nada de logo SPOBRAS em documento de terceiros (regra que já existe).

## 5. Visualizar (primeira entrega)

- **Onde:** no painel "PDF que vai ser…" de todas as ferramentas. Ao clicar num arquivo da lista, abre a prévia ao lado (ou embaixo, em janela estreita).
- **Prévia:**
  - miniaturas na lateral;
  - página grande, com zoom (+, −, ajustar à largura, à página, Ctrl+roda);
  - página única ou rolagem contínua;
  - ir para uma página digitando o número;
  - teclas Page Up e Page Down;
  - busca de texto, quando o PDF tem texto.
- **Por ferramenta:**
  - **Separar:** as páginas escolhidas aparecem marcadas, e um clique na miniatura marca ou desmarca.
  - **Juntar:** mostra o resultado na ordem da lista.
  - **Logo e numeração:** já mostra a posição real em cima da página.
  - **Reduzir:** compara antes e depois numa página.
- **Desempenho:** as páginas são desenhadas aos poucos, só as que aparecem, guardadas em memória. Um PDF de 300 páginas tem de abrir na hora.
- **Celular:** a mesma prévia, com gesto de pinça e deslizar.

### Como desenhar as páginas (a decidir com prova)

| Opção | A favor | Contra |
|---|---|---|
| **Leitor do Windows** (`Windows.Data.Pdf`, já incluso no Windows 10 e 11) | Nada a instalar e de graça. O app já usa a versão de Windows que permite isso. | Só no PC e não roda nos testes em Linux. Pode não mostrar alguns campos de formulário preenchidos. |
| **PDFium** (o motor do Chrome, licença livre BSD) | Mesmo resultado no PC e no celular, testável em Linux e fiel, com formulários e anotações. | Soma cerca de 5 MB ao app; precisa escolher um pacote .NET mantido. |

**Sugestão:** fazer uma prova com os dois, usando PDFs reais (assinado, escaneado, com formulário, com 300 páginas) analisados só aqui, sem versionar, e escolher pelo resultado. O celular pode usar o leitor do próprio Android, se a prova for boa.

## 6. Editar (nova ferramenta "Editar PDF")

Uma sétima opção na tela PDF, com a prévia grande no centro, a barra de ferramentas em cima e as miniaturas na lateral.

### 6.1 Páginas (por miniaturas)
- **Arrastar para reordenar**, com seleção em lote (Ctrl e Shift).
- **Girar** 90° para um lado ou para o outro, na página ou na seleção.
- **Inverter a ordem** de todas as páginas ou só da seleção (útil para digitalizações feitas de trás para frente).
- **Apagar, duplicar e extrair** a seleção.
- **Inserir** página em branco, outro PDF (escolhendo as páginas) ou fotos.
- **Cortar margens**, se a página tiver borda sobrando.

### 6.2 Escrever e marcar (camadas por cima, sem tocar no original)
- **Texto:** clicar e digitar; mudar letra, tamanho, cor, negrito e alinhamento; mover e redimensionar a caixa.
- **Marcas rápidas:** ✓, ✗, ●, linha e data de hoje.
- **Assinatura e rubrica:** desenhada, digitada ou em imagem, guardada para reusar. Não é assinatura digital com certificado.
- **Comentários:** realce, sublinhado e tachado (seguindo o texto, quando o PDF tem texto), retângulo, elipse, seta, desenho à mão e nota.
- **Imagem:** inserir, mover e redimensionar.
- **Corrigir trecho:** retângulo branco com texto por cima. O app avisa que o texto antigo continua no arquivo.
- **Escolha ao salvar:** comentários editáveis (outra pessoa pode mexer no Adobe) ou "achatar" tudo na página (fica fixo, como impresso).

### 6.3 Formulários
- **Preencher** os campos do PDF (texto, caixa de marcar, lista).
- **Mover e redimensionar campos** existentes. Na tela, cada campo ganha uma moldura com alças.
- **Criar campo novo:** depois, se for preciso.

### 6.4 Fora do plano
- editar o texto já escrito, com reajuste de parágrafo (ver seção 3);
- ocultação definitiva;
- comparar arquivos;
- assinatura digital com certificado.

## 7. Ordem sugerida

1. **Prova (sem tela):** desenhar páginas com o leitor do Windows e com o PDFium, e gravar texto, marcas, giro e reordenação com o PDFsharp (que o app já usa). Conferir no Adobe e no navegador se tudo abre igual. PDFs reais só aqui, sem versionar.
2. **Visualizar:** a prévia nas ferramentas atuais (PC e depois celular).
3. **Editar · páginas:** girar, inverter, reordenar, apagar, inserir e extrair.
4. **Editar · escrever e marcar:** texto, marcas, assinatura, comentários, imagem e correção de trecho.
5. **Editar · formulários:** preencher e mover campos.

Cada etapa com testes de unidade e de estresse (PDF de 500 páginas), testes visuais, beta tester e CI verde.

## 8. Perguntas para o usuário

1. **Editar o texto já escrito:** aceita ficar fora (usar o Adobe nesses casos), com a "correção" por retângulo branco e aviso?
2. **Celular:** a prévia e a edição também no celular, ou edição só no PC?
3. **Assinatura:** só imagem ou desenho da rubrica basta, ou precisa de assinatura digital com certificado (gov.br, e-CPF)? A digital é outro projeto.
4. **Ao salvar:** padrão "comentários editáveis" ou "achatar tudo"?
5. **Quais PDFs mais usa** para testar a precisão? Assinados, escaneados, formulários ou planilhas exportadas? Pode mandar exemplos; ficam só na análise, sem ir para o repositório.
