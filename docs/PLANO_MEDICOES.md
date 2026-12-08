# Medições

## Projeto do relatório de acompanhamento (08/12/2026)

A aba **Medições** vai reunir o histórico da contratada para consulta do fiscal e da empresa. A referência visual é o modelo em Excel com o histórico e o total pago primeiro, seguidos da **Situação contratual**. As referências de trabalho foram analisadas fora do repositório. O formato está em revisão antes da implementação.

### Regras definidas pelo usuário

- **Um relatório por contratada.** Usar o título **Relatório de medições — [Contratada]**. A empresa aparece no título, sem coluna repetida no histórico. Dotação e empenho disponível ficam fora.
- **Ordem fixa e crescente**, na tela e no Excel: número da portaria, número do contrato e número da medição. A comparação é numérica, de modo que 2 venha antes de 10, com os identificadores completos e seus zeros iniciais preservados na saída.
- **Valor da medição:** buscar o **Valor considerado** e somar o **reajuste**, quando houver. **Valor pago** vem da coluna de pagamento da própria medição. **Status da medição** e **Data de pagamento** precisam estar visíveis.
- **Situação contratual embaixo.** Mostrar o nome de cada obra, o valor original, o aditivo, o contratado com aditamento, a data da OS, o término contratual, o status do contrato e o prazo até o vencimento. Fechar com o total geral do recorte.

### Decisões e ajustes após comparar com o modelo (08/12/2026, Claude)

O modelo em Excel (resumo de uma contratada) foi comparado com este plano fora do repositório. Respostas do usuário:

- **Sem protocolo:** medições em análise ou devolução fiscal ainda sem data de protocolo **entram**, seguindo a regra da Base para "em trâmite", com a situação visível na linha.
- **Saldo da Situação contratual:** usar `SALDO A MEDIR` da Base e **avisar na prévia** quando ele não bater com `VALOR CONTRATADO COM ADITAMENTO − VALOR MEDIDO`.
- **Colunas do modelo que continuam no histórico:** **Lote** (muda por contrato, então fica na tabela e não só no cabeçalho) e **Período em duas colunas** (início e fim), além das colunas do plano. Tipologia e valor protocolado ficam de fora.
- **Subtotal em trâmite:** **valor considerado + reajuste**, o mesmo da coluna da medição.
- **Status pago:** a fonte usa só `PAGAMENTO EFETUADO`. No relatório (tela, PDF e Excel) ele aparece como **Pago**, para economizar largura de coluna. Os outros status saem como vêm da fonte.

Ajustes que o modelo mostrou (propostas, conferir na implementação):

- **Medição com letra** (complementar, ex.: "0003C"): fica logo depois da de mesmo número (3 → 3C → 4). No modelo atual a 4 aparece antes da 3C.
- **Nome da escola de uma fonte só** (a obra na Base): no modelo, a mesma escola aparece com grafias diferentes nas duas tabelas.
- **Status do contrato e prazo calculado discordando** (ex.: "VENCIDO" com término no futuro): mostrar os dois e destacar a diferença.
- **% aditado com duas casas:** aditivos de centavos (negativos, por arredondamento) não podem virar "0%".
- **Impressão:** paisagem, ajustada à largura (a Situação contratual tem 13 colunas).
- **Excel:** totais com fórmula `SOMA` sobre as linhas, como no modelo, para conferência.

### Protótipo (08/12/2026)

O usuário concordou com tudo o que está acima. Protótipo com dados fictícios em `docs/interface/Medicoes.dc.html` (tela, com Todas/Pagas/Em trâmite e filtro de escola funcionando, avisos de conferência, pizza Medido × A medir) e `docs/interface/MedicoesExcel.dc.html` (planilha em paisagem, com fórmulas de soma, subtotais por contrato e células de conferência em laranja).

### Tela e layout propostos

Selecionar a contratada e permitir combinar filtros por **escola, portaria, contrato, status da medição e período**. Oferecer **Todas**, **Pagas** e **Em trâmite** na prévia. Indicar o recorte e a data da última leitura da Base. Se contrato e lote forem comuns a todo o recorte, podem aparecer também no cabeçalho.

**Histórico de medições**, em cima, em uma única tabela. Isso preserva a ordem mesmo quando o mesmo contrato tem registros pagos e em trâmite.

| Portaria | Contrato | Lote | Escola | Nº da medição | Início do período | Fim do período | Data de protocolo | Valor da medição c/ reajuste | Valor pago | Status da medição | Data de pagamento |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |

O rótulo **Valor da medição c/ reajuste** é a proposta para o campo de valor. Se houver necessidade de exibir também **Valor protocolado**, ele corresponde à coluna de origem `VALOR PROTOCOLADO`. Destacar o **Total pago** do histórico.

**Situação contratual**, embaixo, com uma linha por **escola e contrato**.

| Escola | Portaria | Contrato | Valor original | Aditivo | % aditado | Contratado c/ aditamento | Medido acumulado | Saldo a medir | Data da OS | Término contratual | Status do contrato | Prazo restante |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |

- **Medido acumulado:** usar o `VALOR MEDIDO` da Base e mostrá-lo junto do `SALDO A MEDIR` da própria fonte. O total das linhas do histórico fica identificado separadamente, porque abrange as medições que passaram pelo filtro.
- **% aditado:** calcular `valor do aditivo ÷ valor original`. Nos subtotais e no total geral, dividir a soma dos aditivos pela soma dos valores originais. Com valor original indisponível ou zero, o percentual fica indisponível.
- **Prazo restante:** calcular em relação à data de referência do relatório. Exemplos de exibição: **Vence em 12 dias**, **Vence hoje** e **Vencido há 5 dias**. O status do contrato continua sendo o da fonte.
- **Subtotais:** consolidar uma vez por contrato e fechar com o total da contratada no recorte. Se um contrato aparecer em várias portarias, mostrar seu subtotal consolidado no bloco inferior para preservar a ordem do histórico.
- **Gráfico:** uma pizza no recorte inteiro, ou no contrato selecionado quando o filtro deixar apenas um. A proposta é mostrar **Medido** e **A medir** quando os valores forem comparáveis e fecharem com o total contratado com aditamento. Pago e trâmite continuam nos indicadores e subtotais.
- **Excel:** usar valores numéricos e datas nativas, preservando o número da medição como código.

### Fontes e critérios a confirmar

| Informação | Fonte ou critério |
| --- | --- |
| Histórico | `preCadastro_VW_RELATORIO_MEDICOES`. O período, o protocolo e o pagamento têm campos distintos. Buscar `VALOR CONSIDERADO`, `VALOR REJUSTE` e `VALOR PAGO` na própria medição. |
| Portaria | A fonte de medições contém `portaria`, ainda ausente de `MedicaoLida`. Priorizar a portaria da medição e recorrer à da obra apenas quando o vínculo por escola e contrato for inequívoco. Sinalizar divergência para conferência. |
| Pagas | A fonte usa só `PAGAMENTO EFETUADO` (confirmado em 08/12/2026); no relatório aparece como **Pago**. Sinalizar divergências entre status, data e valor na prévia. |
| Em trâmite | A regra vigente da Base inclui medições sem pagamento em contratos em andamento, inclusive sem protocolo, e aplica as exclusões já configuradas. Para este relatório, falta decidir se análise e devolução fiscal sem protocolo devem entrar ou se o recorte começa no protocolo. |
| Valores da situação contratual | Usar `VALOR EMPREENDIMENTO`, `VALOR ADITADO`, `VALOR CONTRATADO COM ADITAMENTO`, `VALOR MEDIDO` e `SALDO A MEDIR` da tabela de obras da Base. OS, término e status vêm do mesmo vínculo. |

### Conferência para a implementação

- Verificar filtros combinados e ordem crescente em um contrato que apareça em duas portarias. Conferir contratos e escolas com códigos parecidos e medições com o mesmo número em obras diferentes.
- Conciliar totais de pago e do valor da medição com as linhas exibidas. Somar a situação contratual na granularidade de escola e contrato para evitar duplicação por medição.
- Testar protocolo e pagamento ausentes, diferenças entre valor considerado e pago, reajuste ausente, portaria divergente, pagamento histórico em contrato concluído e obra sem medições.
- Confirmar o tratamento de medições sem protocolo, o lançamento no Android e a oferta de PDF além do Excel antes de ampliar o escopo de implementação.

## Estudo anterior — organizar o PDF recebido da contratada

Fase de estudo (04/12/2026), a pedido do usuário. Nada implementado e nada decidido. Três medições reais, de duas contratadas, foram analisadas fora do repositório; aqui só as características, sem nomes, contratos ou valores.

## 1. O que as medições mostraram

- **Peças comuns** (a ordem e a forma mudam por contratada):
  1. capa (contrato, processo, objeto, nº da medição e período);
  2. ofício de encaminhamento;
  3. atestado técnico de qualidade;
  4. resumo da medição;
  5. planilha de medição;
  6. memória de cálculo;
  7. relatório fotográfico;
  8. projetos e pranchas.
- **Sem padrão:**
  - uma contratada escaneia tudo, com 97 páginas e nenhum texto;
  - outra mistura páginas escaneadas e digitais, e A4 com A1;
  - as tabelas vêm deitadas em páginas em pé;
  - há página de cabeça para baixo.
- **Assinaturas à mão e carimbos de protocolo** em várias páginas.
- **Arquivos pesados:** de 15 a 38 MB.

## 2. Metodologia sugerida (por que não "ler tudo sozinho")

Como não há padrão e a maioria é escaneada, um leitor automático que "entende" a medição erraria sem avisar. A proposta é **o app ajudar e a pessoa confirmar**:

1. **Organizar o PDF:** girar, apagar páginas em branco e separar as peças. A prévia mostra as miniaturas e a pessoa marca de onde a onde vai cada peça (capa, resumo, planilha…). O app sugere, pela posição e pelo texto quando houver, e a pessoa confirma.
2. **Ler o que der:** nas páginas digitais, o texto é lido direto. Nas escaneadas, só com OCR (etapa já prevista, local e com conferência). O que for lido aparece ao lado da página, para conferir.
3. **Conferir com a Base:**
   - contrato, objeto e período batem com a obra escolhida na Base;
   - checklist de peças presentes, como "tem atestado?", "tem memória de cálculo?" e "tem relatório fotográfico?".
4. **Guardar:** a medição organizada vira um arquivo novo (o original fica intacto), com nome padrão, e entra na ficha da obra.

## 3. O que NÃO fazer sem regra do usuário

- **Valores:** nenhum cálculo de saldo, percentual ou acumulado sem regra confirmada pelo usuário (regra do projeto: não inventar regra financeira).
- **Aprovação:** nada de aprovar ou reprovar medição automaticamente.
- **Colunas:** nenhuma coluna da planilha de medição é assumida sem conferir em `FONTES.md`.

## 4. Perguntas para quando o assunto voltar

1. O que você faz hoje com uma medição que chega: confere peças, confere valores contra o cronograma, encaminha no SEI?
2. Qual parte toma mais tempo?
3. Quer guardar um histórico de medições por obra (nº, período e situação) na Base?
4. O OCR (texto de página escaneada) é prioridade para isso?
