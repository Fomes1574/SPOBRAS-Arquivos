# Medições

O relatório de medições (aba Medições da Base) está pronto: ver `ARQUITETURA.md`, seção 13.8. Aqui fica só o estudo ainda não implementado.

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
