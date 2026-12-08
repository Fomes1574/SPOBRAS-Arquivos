# Medições

## Prioridade de 08/12/2026 — relatório de acompanhamento

Criar a aba **Medições** para o fiscal e a contratada acompanharem o histórico e extraírem um relatório da Base. A referência é o resumo em Excel com duas partes: medições primeiro e **Situação contratual** embaixo. Os dois exemplos reais foram lidos fora do repositório.

### Tela e saída propostas

- **Escolher o contrato**, com busca por número, obra ou contratada. Exibir, por padrão, todas as obras do contrato e permitir filtrar por escola ou portaria. O escopo escolhido aparece no cabeçalho do relatório. Como melhoria de uso, oferecer **Todas**, **Pagas** e **Em trâmite** na prévia.
- **Medições**, em cima. Separar o histórico de pagas e as medições em trâmite, com identificação, contagem e subtotais visíveis. Em cada linha, mostrar nome do empreendimento, portaria, nº da medição, período, datas de protocolo e pagamento, status de origem, valor protocolado e valor pago. Informar contrato, lote e contratada no cabeçalho quando forem comuns ao relatório.
- **Situação contratual**, embaixo. Uma linha por obra, com empreendimento, portaria, valor original, aditado, contratado com aditamento, medido acumulado, saldo a medir, data da ordem de serviço, término e status do contrato. Fechar com totais monetários do escopo. A prévia e a planilha preservam a separação visual clara do modelo de referência.
- **Exportar Excel**, com valores que possam ser somados, datas nativas do Excel e número de medição preservado como código. Informar a data da última leitura da Base. Dotação e empenho disponível ficam fora da tela e da exportação.

### Fontes e critérios

| Informação | Fonte ou regra a validar |
| --- | --- |
| Medição, período, protocolo, pagamento e status | Tabela `preCadastro_VW_RELATORIO_MEDICOES`, já importada. O período da medição e a data de protocolo são campos distintos. |
| Valores protocolado e pago | Usar `VALOR PROTOCOLADO` e `VALOR PAGO` da própria medição, em colunas distintas. Nos exemplos, o total pago confere com a soma das linhas, e os valores protocolado e pago coincidem nas linhas de um deles. Essa coincidência não é regra de cálculo. |
| Portaria | A fonte de medições tem a coluna `portaria`, mas o objeto `MedicaoLida` ainda não a guarda. Proposta: priorizar a portaria da própria medição e recorrer à do cadastro da obra só quando o vínculo por obra e contrato for inequívoco. Se houver divergência, sinalizar para conferência. |
| Pagas | O status padrão da Base é `PAGAMENTO EFETUADO`. Um resumo de referência usa `PAGO`; confirmar se essa grafia também vem da fonte oficial. Na prévia, sinalizar eventual divergência entre status, data e valor em vez de trocar a classificação silenciosamente. |
| Em trâmite | O app já conta medições de contratos em andamento com status diferente de `PAGAMENTO EFETUADO`, inclusive sem protocolo, e exclui as sob gestão da SIURB. O indicador atual usa valor considerado mais reajuste, sem remuneração. Preservar a regra existente nos resumos atuais. Confirmar se o novo relatório inclui as pendências anteriores ao protocolo e se deve mostrar o indicador existente além do valor protocolado. |
| Situação contratual e saldo | A tabela de obras já fornece `VALOR EMPREENDIMENTO`, `VALOR ADITADO`, `VALOR CONTRATADO COM ADITAMENTO`, `VALOR MEDIDO` e `SALDO A MEDIR`, além de OS, término e status. O modelo de referência calcula seu saldo como valor total menos medido. Preferir a coluna `SALDO A MEDIR` da Base e comparar as duas origens antes de adotar qualquer saldo calculado. |

### Conferência para o primeiro relatório

- Encaixar o caso de um contrato com várias escolas e portarias. A mesma escola em outro contrato deve ficar fora, e a mesma numeração de medição em obras diferentes deve aparecer nas respectivas obras.
- Conferir o total pago diretamente das linhas exibidas, sem multiplicar medições por linhas da situação contratual. Conferir aditado, medido e saldo na granularidade de obra.
- Testar protocolo e pagamento ausentes, diferenças entre valor protocolado e pago, portaria ausente ou divergente, contrato concluído com pagamentos históricos e obra sem medições.
- Decidir com o usuário se o primeiro lançamento será também no Android e se PDF será um formato além do Excel.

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
