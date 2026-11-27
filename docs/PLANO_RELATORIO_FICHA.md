# Plano: relatório fotográfico com "Ficha da obra + fotos", itens e ordenação

Implementado em 27/11/2026 no PC e no celular (ver `PROGRESSO.md`). As decisões vieram de quatro protótipos fora do repositório, com dados fictícios. A seção 4.4 de `ESPECIFICACAO.md` foi atualizada.

Ficou de fora, à espera de resposta (seção 9): o cronograma dos itens e o objeto integral. A faixa de item começa desligada.

## 1. Dois modelos, um rascunho

- **Seletor no topo da tela:** "Relatório fotográfico" ou "Ficha da obra + fotos", no PC e no celular. A escolha fica guardada no rascunho.
- **"Relatório fotográfico":** o fluxo de hoje (Dados → Fotos e legendas → Conferência e geração), com os mesmos campos e os dois modos de legenda.
- **"Ficha da obra + fotos":** a primeira etapa vira "Ficha", com os campos extras da Base, a foto de abertura e as Observações da vistoria.
- **A troca redesenha a tela na hora.** Nada se perde: o que só vale para a ficha some da tela e volta quando o modelo voltar.

## 2. Campos

- **Uma data só:** sai "Data do relatório" e fica um campo **Data**, que vale para os dois modelos. No modelo simples aparece no cabeçalho, como hoje; na ficha, com o rótulo "Data da vistoria". A Data da OS continua (é o início da obra).
- **Um texto só:** a "Descrição geral" do modelo simples e as "Observações da vistoria" da ficha são o mesmo campo. A troca de modelo leva o texto junto.
  - Na ficha sai com a formatação, sem limite de tamanho, e continua na página seguinte se for preciso.
  - No modelo simples sai sem formatação, na linha DESCRIÇÃO, com o limite de 300 caracteres. Se passar disso, o app avisa e não gera; nada é cortado sem aviso.
- **Borracha em todos os campos**, inclusive nos que vêm da Base. O campo apagado não sai no papel (nem o rótulo nem o espaço) e **continua apagado** ao reabrir o rascunho ou ao usar "Atualizar da Base". Hoje "Atualizar da Base" traz de volta o que foi apagado; isso muda. Para recuperar, usar "Trazer da Base" no próprio campo.
- **Campos extras da ficha (vêm da Base, entram só se marcados):** Modalidade, Término previsto e Situação. Sem valores em dinheiro.
- **Objeto:** vem da coluna `ESCOPO`, que é um resumo, com um campo de complemento. Ver a pergunta 1 da seção 9.

## 3. Ficha (primeira página do modelo novo)

- **Título:** só "Relatório de Vistoria", com o logo à direita. Logo abaixo, o nome da escola bem maior.
- **Identificação:** com foto de abertura, 2 colunas de dados e a foto à direita. Sem foto, os dados passam para 3 colunas e ocupam a largura toda.
- **Blocos, nesta ordem:** Objeto do contrato, **Observações da vistoria** e **Itens** (nome, local, período e descrição; sem coluna de fotos).
- **Saem do papel:** a linha de resumo ("13 fotos · 3 itens…") e o rótulo "Fotos gerais".
- **Páginas de fotos:** sem o cabeçalho completo; uma linha com o logo pequeno, o título "Relatório fotográfico", a escola, o contrato e a data.
- **Rodapé de todas as páginas:** "Escola · data" à esquerda e "Página X de Y" à direita, sem repetir o título.

## 4. Foto de abertura (placa ou fachada)

- **Interruptor** "Incluir foto de abertura na ficha" no lugar do campo de texto.
- **Tipo da foto:** Placa da obra, Fachada da escola ou Outra. Os dois primeiros dão a legenda automática ("Placa da obra", "Fachada da escola").
- **Borracha na foto:** tira a foto e a legenda da ficha e desliga o interruptor, com Desfazer. O arquivo original nunca é tocado.
- Só existe no modelo da ficha.

## 5. Observações da vistoria (editor)

- **Barra:** negrito, itálico, letra um pouco menor ou maior (três tamanhos, sem passar do mínimo de impressão), tópicos, lista numerada e limpar formatação. Atalhos Ctrl+B e Ctrl+I no PC. No celular, botões de 44 px numa barra que rola para o lado.
- **No PDF:** sai como na prévia. Se o texto passar da ficha, continua na página seguinte com um cabeçalho curto, e a lista numerada não recomeça.
- **No Excel:** negrito e itálico saem; tópicos e tamanhos podem variar conforme a versão do Excel (aceito pelo usuário).

## 6. Itens (nos dois modelos)

- **Onde:** na etapa "Fotos e legendas", ao lado da grade de fotos. São opcionais: sem itens, o relatório sai como hoje.
- **Campos:** nome, local (opcional) e, na ficha, início, fim e descrição do serviço (escrita uma vez para o item).
- **Filtro:** "Todas as fotos", cada item com a contagem e "Sem item". O filtro só escolhe o que aparece na tela.
- **Vincular:** seleção em lote (clique e Shift no PC; toque e segure no celular), "Vincular a item", "Tirar do item" e criar o item ali mesmo. Tudo com Desfazer.
- **Câmera do celular:** abrir a câmera a partir de um item deixa esse item ativo; as fotos entram nele até tocar em "Trocar".
- **Criar:** "+ Novo item" abre um rascunho com **Salvar** e **Cancelar**. Cancelado, não entra na lista.
- **Apagar:** "Apagar item" manda as fotos para "Sem item", com as legendas e descrições, e o Desfazer devolve o item e os vínculos.
- **"Sem item" e as contagens só existem no app.** No papel, a foto sem item sai normalmente, com a legenda.

## 7. Texto embaixo de cada foto (PDF e Excel)

- **Sem número:** "Foto 01" não sai no papel de forma alguma. No app, o número continua na grade e na conferência, para localizar a foto.
- **Sem referências no papel:** nada de "Fotos 03 a 05" na ficha, nas faixas de item ou no cronograma.
- **Ordem das linhas, cada uma só se estiver preenchida:**
  1. a legenda, em negrito;
  2. o nome do item, em linha própria, com " · local" quando houver local;
  3. a descrição do serviço, no modo "Legenda e descrição".
- **Em branco não aparece:** sem legenda, sem item e sem descrição, não sai texto nenhum embaixo da foto.
- **Faixa de item (opcional, só na ficha):** quando fotos seguidas são do mesmo item, uma faixa com o nome, o local e a descrição do item abre o grupo. Com a faixa ligada, o nome do item não se repete embaixo de cada foto.

## 8. Página de fotos e ordenação

- **Padrão mantido:** todas as fotos com o mesmo quadro, inteiras, sem corte e sem distorção. 1, 2, 4, 6 ou 8 por página; com descrição, no máximo 4. A proposta "Ajustar à foto" foi descartada.
- **Espaço do texto:** igual em todas as fotos, pelo maior texto do relatório (como hoje). Se nenhuma foto tiver texto, não se reserva espaço.
- **Ordenar** (botão na etapa de fotos; a última ordenação aplicada é a que vale):
  - **por legenda ou item:** lista dos grupos que existem (o nome do item ou, sem item, a legenda), com a contagem, para escolher qual vem primeiro;
  - **por formato:** deitadas e quadradas primeiro, ou em pé primeiro;
  - **por nome do arquivo** ou **por data da foto**, como hoje;
  - **à mão:** arrastar continua valendo depois de qualquer ordenação.
- **As ordenações se combinam:** fotos que empatam mantêm a ordem anterior. Exemplo: "deitadas primeiro" e depois "por item" deixa cada item junto, com as deitadas antes das em pé dentro dele.
- Cada ordenação tem Desfazer. A ordem final é a do PDF e do Excel.

## 9. Perguntas ainda abertas

1. **Objeto integral:** a coluna `OBJETO` da planilha de medições traz o objeto completo do contrato? Hoje o app não a importa.
2. **Cronograma dos itens:** a página com as barras dos períodos de cada item (sem cálculo) vale a pena, ou a tabela de Itens da ficha basta?
3. **Faixa de item:** começa ligada ou desligada na ficha?

## 10. Ordem de implementação (quando o usuário liberar)

1. **Core:** texto sem número, linhas só quando preenchidas, ficha nova (título, escola, 2 ou 3 colunas, Observações, Itens), Observações com formatação e continuação, faixa de item e ordenações estáveis. Testes de unidade, de peso e de estresse, por exemplo 500 fotos com legendas e itens aleatórios.
2. **Rascunho (PC e celular):** modelo escolhido, data única, texto único, itens e vínculos, campos apagados de propósito, interruptor e tipo da foto de abertura. Rascunhos antigos abrem sem perder nada; a "Data do relatório" antiga vira a Data.
3. **PC:** seletor de modelo, telas por modelo, Itens em "Fotos e legendas", Ordenar, editor das Observações. Fotos de tela no CI.
4. **Celular:** as mesmas telas, a barra do editor, a câmera com item ativo e Ordenar. Teste visual.
5. **Beta tester,** correções, CI verde, `PROGRESSO.md` e seção 4.4 de `ESPECIFICACAO.md`.
