# Arquivos SPOBRAS: arquitetura final

Versão 3.2, 04/12/2026. Este arquivo diz **como construir** e é o contexto do projeto: as melhorias implementadas estão na seção 13. O que o app faz está em `docs/ESPECIFICACAO.md` (revisão 2.3). Onde os dois divergirem, vale este.

## 1. Decisões que mudam a especificação 2.3

1. **Aprovação:** nada na especificação está "já autorizado". O usuário aprova cada entrega.
2. **Ordem de entrega:** primeiro o **Teste de Ambiente** (seção 9), validado pelo usuário no PC do trabalho. Depois o app é construído **inteiro**, e o usuário testa só o app completo. As "fases" da especificação viram **ordem interna de construção** (seção 10), não entregas.
3. **Testes:** quem testa durante a construção é o Claude Code, de forma automática (seção 8). O usuário não testa fase por fase.
4. **Proporção:** app de uso individual. Aplicar as regras de segurança da especificação (prévia, histórico, nunca apagar, mestra só leitura), sem criar infraestrutura além do que a seção 3 descreve.
5. **Fontes de dados:** definidas na seção 5 deste arquivo, com os nomes reais das planilhas.

## 2. Plataforma

- C# 13, **.NET 10 (LTS)**, WPF, publicação **autocontida win-x64** (o PC não tem .NET nem Python instalados).
- Excel instalado no PC de destino (Microsoft 365). Arquitetura 32/64 bits confirmada pelo Teste de Ambiente.
- Banco local **SQLite** em `%LOCALAPPDATA%\ArquivosSPOBRAS\` (fora de Downloads e do OneDrive).
- Sem servidor, sem conta, sem internet, sem IA dentro do app.

## 3. Estrutura da solução

```
ArquivosSpobras.sln
├─ src/
│  ├─ Spobras.Core/        net10.0          regras de negócio puras (sem Windows, sem Excel)
│  ├─ Spobras.Dados/       net10.0          SQLite, importadores Open XML, consultas
│  ├─ Spobras.Documentos/  net10.0          gerar/ler xlsx (Open XML), PDF, imagens, zip
│  ├─ Spobras.Excel/       net10.0-windows  automação do Excel instalado (COM), isolada
│  ├─ Spobras.App/         net10.0-windows  WPF (MVVM): telas, bandeja, fila de tarefas
│  └─ Spobras.TesteAmbiente/ net10.0-windows  programa mínimo da seção 9
├─ tests/
│  ├─ Spobras.Core.Tests/        net10.0   roda em Linux e Windows
│  ├─ Spobras.Dados.Tests/       net10.0   roda em Linux e Windows
│  ├─ Spobras.Documentos.Tests/  net10.0   roda em Linux e Windows
│  └─ Spobras.Excel.Tests/       net10.0-windows  só no runner Windows com Excel (ou manual)
├─ modelos/        NÃO versionado (.gitignore): modelos oficiais e logo ficam só no PC do usuário
├─ amostras/       dados de teste SINTÉTICOS com a mesma estrutura das planilhas reais
├─ docs/           ESPECIFICACAO.md, ARQUITETURA.md, PROGRESSO.md
└─ .github/workflows/build.yml
```

**Regra central:** tudo que puder ser lógica pura fica em `Core`, `Dados` e `Documentos` (multiplataforma). Assim o Claude Code compila e testa quase tudo no ambiente dele (Linux). `Excel` e `App` ficam finos: só chamam as outras camadas.

Dependências permitidas: `App → Excel, Documentos, Dados, Core` · `Excel → Core` · `Documentos → Core` · `Dados → Core`. `Core` não depende de ninguém.

## 4. Responsabilidade de cada projeto

| Projeto | Contém |
| --- | --- |
| Core | Modelos de domínio; renomeação (3 modos, ordem natural, colisões, troca A↔B); plano de organização (regras, sugestão, motivo); plano de zip por limite; paginação do relatório fotográfico (encaixe horizontal/vertical/quadrada, 1/2/4/6/8 por página, fonte mínima 11 pt); validação do cronograma; normalização de portaria e dotação; fila de tarefas e estados; histórico e regras de Desfazer. Interfaces `IArquivos`, `IRelogio`, `IExcel` para testar sem disco nem Excel. |
| Dados | Esquema SQLite e migrações; importadores das fontes (seção 5); detecção de mudança das fontes; consultas com filtros vinculados; consultas salvas; perfis, regras, rascunhos, configurações. |
| Documentos | Leitura de tabelas xlsx por nome de tabela (Open XML SDK, sem abrir o Excel); geração do relatório fotográfico em xlsx; preenchimento de modelo por cópia + edição restrita; PDF (juntar, separar, fotos em PDF, reduzir, carimbo de logo/numeração, extração de texto e tabelas); imagens (EXIF, orientação, miniaturas, redução); zip. |
| Excel | Uma instância do Excel **criada pelo app e invisível**, usada em fila (uma chamada por vez): recalcular, exportar PDF, rodar macro cadastrada. Nunca toca na instância do usuário, nunca mata `EXCEL.EXE` que não criou, sempre restaura o que alterar. |
| App | WPF + MVVM (CommunityToolkit.Mvvm). Telas da especificação seção 7. Ícone na bandeja para o modo automático. Trabalho pesado sempre fora da thread da interface. |

Bibliotecas: Open XML SDK (xlsx), Microsoft.Data.Sqlite, CommunityToolkit.Mvvm, xUnit. Para PDF e imagem, escolher após prova com os arquivos de `amostras/` e conferir a licença antes de fixar (registrar a escolha em `docs/PROGRESSO.md`).

## 5. Fontes de dados

O app tem uma tela **Fontes de dados** com uma linha por fonte. Cada fonte é um arquivo Excel que o usuário mantém **fora do app**; o app só lê.

### 5.0 Duas pastas, dois papéis

| Pasta | Papel | Valor inicial |
| --- | --- | --- |
| **Pasta de trabalho** | Onde o usuário organiza, renomeia, compacta e onde os arquivos gerados são salvos por padrão | `%USERPROFILE%\Downloads` |
| **Pasta das planilhas base** | Onde o app procura as fontes de dados (planilha mestra, Dotações Completas e complementares). O app só lê desta pasta | `%USERPROFILE%\Planilhas Relacionadas\rede.sp\SPOBRASPlanilhas relacionadas - Documentos` |

Na primeira execução o app sugere esses dois valores e procura as fontes pelo **nome do arquivo** na pasta das planilhas base (`Escolas_Contratos_Com_Relatorio.xlsx`, `Dotações Completas.xlsx`). Ambos são configurações, nunca constantes no código, e podem ser trocados em Configurações. A pasta das planilhas base fica fora do organizador: o app nunca move, renomeia ou altera o que está nela.

### 5.1 Como a atualização funciona

1. O usuário aponta o arquivo uma vez. O app guarda o caminho e o mapeamento das colunas.
2. O usuário edita a planilha no Excel, como já faz hoje, e salva.
3. O app percebe a mudança (vigia o arquivo e confere também ao abrir), espera a gravação terminar e **relê sozinho em segundo plano**.
4. A importação é validada inteira antes de substituir a anterior. Se falhar (arquivo aberto, coluna faltando), o app mantém a última versão válida e mostra a data dela e o motivo.
5. Botão **Reler agora** em cada fonte. Se o arquivo sumir, o app procura pelo **nome do arquivo** nas pastas configuradas e pede confirmação antes de trocar.

Edição dentro do app: só para a base de portarias e dotações (5.3), com o botão **Exportar para o Excel** para devolver as mudanças à planilha. As outras fontes são somente leitura.

### 5.2 Fonte A: planilha mestra `Escolas_Contratos_Com_Relatorio.xlsx`

Somente leitura, sempre. Atualizada pelo próprio Excel (Power Query). Ler por **nome de tabela**, nunca por nome de aba.

| Tabela ou aba | Uso | Colunas já vistas no arquivo |
| --- | --- | --- |
| `contratos_VW_ESCOLAS_CONTRATOS_MEDIDOS_PAGOS` | Contratos, escolas/empreendimentos, valores | INÍCIO EXECUÇÃO, INICIO, VALOR MEDIDO, VALOR PAGO, SALDO A MEDIR, SALDO A PAGAR, DOTACAO, FONTE DE RECURSOS, PORTARIA |
| `escola_vwSGCOE` | Escola, lote, serviço, SEI | Fonte de Recursos, Valor Portaria, Dotacao_Adao, saldo contrato |
| `contratos_VW_EMPENHOS_SOF` | Empenhos | Vl.Pago no Exercício, Vl.Pago Restos, pago total, saldo real, SALDO FINAL, PORTARIA |
| tabela da aba `preCadastro VW_RELATORIO_MEDICO…` | Medições | DATA DE INÍCIO, VALOR PAGO, ATIVIDADE DOTAÇÃO, CONTRATO RECEITA, portaria |
| aba `STATUS` | Situação das obras | coluna OS |
| aba `CONTRATADO_LIQUIDADO` | Contratado e liquidado | conferir layout |

A lista acima veio de uma busca por palavras-chave, não é o esquema completo. **Primeira tarefa do importador:** listar todas as tabelas e colunas do arquivo real e gravar em `docs/FONTES.md`.

**Decidido pelo usuário (11/11/2026):** a data oficial da Ordem de Serviço é a coluna `INÍCIO EXECUÇÃO` da tabela `contratos_VW_ESCOLAS_CONTRATOS_MEDIDOS_PAGOS`. As tabelas e colunas reais estão em `docs/FONTES.md` (a aba `STATUS` não tem coluna `OS`).

### 5.3 Fonte B: `Dotações Completas.xlsx` (base de portarias e dotações)

Arquivo pequeno, sem tabelas nomeadas. Ler por **posição dos cabeçalhos** (localizar o texto do cabeçalho, não fixar a célula).

- **Aba `Planilha2`** (fonte principal, 1 linha por vínculo). Cabeçalhos na linha 2, colunas B a F:
  `Portarias` · `Contratos de receita (Por onde vem o dinheiro para obra)` · `Dotações Completas` · `Dotação Resumida` · `Dotação Resumida + Descrição`
- **Aba `Planilha1`**: lista das dotações completas com "resumida + descrição" (cabeçalho na linha 1) e, mais abaixo, a tabela `Portarias` ↔ `Contratos de receita`. Usar só para conferir a `Planilha2`.

Conteúdo atual: 6 portarias, cada uma com 1 contrato de receita, e 12 dotações.

| Portaria | Contrato de receita |
| --- | --- |
| Portaria 2 (2024) | 016/SIURB/2026 |
| Portaria 2 (2025) | 019/SIURB/2026 |
| Portaria 3 | 015/SIURB/2025 |
| Portaria 3 (Construção Nova) | 164/SIURB/2025 |
| Portaria 4 | 301/SIURB/2022 |
| Portaria 6 | 303/SIURB/2022 |

Regras que decorrem do arquivo:

- **Uma portaria pode ter mais de um contrato de receita.** A Portaria 3 tem dois: `015/SIURB/2025` (manutenções e reformas) e `164/SIURB/2025` (construções novas). O rótulo "Portaria 3 (Construção Nova)" da planilha é a Portaria 3 com o contrato 164. Guardar a finalidade junto do vínculo portaria ↔ contrato de receita.
- **A mesma dotação se repete em várias portarias**, e isso é normal (ex.: 3362 nas Portarias 3, 4 e 6). A chave do vínculo é **portaria + contrato de receita + dotação**. A dotação resumida sozinha não identifica a portaria.
- **Forma oficial da dotação completa: sempre com pontos** (confirmado pelo usuário). Espaço no lugar do ponto (ex.: `…3390.3900 00`, `…4490 5100.00`) é erro de digitação. Na importação, trocar o espaço por ponto, guardar o texto original para conferência e avisar na tela Fontes de dados quais linhas foram corrigidas. Nos documentos gerados, usar sempre a forma com pontos.
- Códigos são **texto** (preservar zeros e pontuação).
- A variante escrita em outras planilhas ("Nº 03", "3", "3 (2025)") é ligada à portaria canônica por uma tabela de **apelidos** editável no app; ambiguidade pede escolha do usuário.

### 5.4 Outras fontes

Qualquer planilha complementar entra pela mesma tela: escolher arquivo, tabela ou aba, mapear colunas e chave uma vez. Depois atualiza sozinha como as outras.

## 6. Modelo de dados (SQLite)

Entidades principais e chaves:

- `Portaria(id, rotulo, numero, ano, complemento)` · `PortariaApelido(texto, portaria_id)`
- `ContratoReceita(id, codigo)` · `PortariaContratoReceita(id, portaria_id, contrato_receita_id, finalidade)`
- `Dotacao(id, completa, completa_original, resumida, descricao)` · `VinculoDotacao(portaria_contrato_receita_id, dotacao_id)`
- `Contrato(id, codigo, contratada, sei, …)` · `Escola(id, nome, …)`
- `Obra(id, contrato_id, escola_id, lote, portaria_id?, dotacao_id?, data_os?, origem_data_os, valores…)`: é a unidade onde contrato, escola, portaria e datas se encontram
- `Medicao`, `Empenho` (sempre ligados por chave da fonte; nunca somar após junção sem conferir a cardinalidade)
- `Fonte(id, nome, caminho, mapeamento_json, ultima_leitura, ultima_modificacao, estado)` · `ImportacaoLog`
- `Perfil`, `Regra`, `Rascunho`, `ConsultaSalva`, `Lote`, `LoteItem` (histórico por arquivo), `Config`

Toda linha importada guarda `fonte_id` e a versão da importação. Dinheiro em `decimal`, nunca ponto flutuante.

## 7. Como os módulos usam as camadas

| Módulo | Core | Dados | Documentos | Excel |
| --- | --- | --- | --- | --- |
| Organizar, Renomear, Compactar | plano + prévia + execução + histórico | regras, perfis, histórico | zip, leitura leve de conteúdo | não usa |
| Relatório fotográfico | paginação e encaixe das fotos | rascunho, dados da obra | gera o xlsx, miniaturas, EXIF | só para exportar PDF fiel |
| Cronograma | validação das linhas | portaria, dotação, data da OS | copia o modelo e preenche entradas | recalcula e confere totais |
| PDF | regras de intervalo, nomes | perfis | todas as operações | Excel → PDF em lote |
| Base de dados | filtros vinculados | importação e consultas | exportar consulta | não usa |

Fluxo único de toda operação em arquivos: **selecionar → montar plano (Core) → mostrar prévia → executar item a item gravando o histórico → resumo**. O mesmo serviço serve a todos os módulos; não duplicar lógica de nomes, colisões e destinos.

## 8. Testes (feitos pelo Claude Code)

- **Unitários em Core** para cada regra, incluindo os casos T01 a T35 da especificação que não dependem de Windows.
- **Dados:** importar as planilhas de `amostras/` e conferir contagens, vínculos, releitura e falha parcial.
- **Documentos:** gerar relatório e cronograma, reabrir o arquivo gerado e conferir células, imagens, fórmulas preservadas e número de páginas; operações de PDF e zip com arquivos reais.
- **CI:** `.github/workflows/build.yml` em `windows-latest` compila tudo, roda todos os testes multiplataforma e publica o instalador como artefato.
- **Não testável pelo Claude Code:** automação do Excel real, bandeja, OneDrive, instalação liberada pela TI. Cobrir com o Teste de Ambiente (seção 9) e com um roteiro curto de conferência entregue junto do app.
- Nenhum módulo é dado como pronto com tela fictícia ou função simulada. `docs/PROGRESSO.md` registra o que foi testado e o que não pôde ser.

## 9. Teste de Ambiente (primeira entrega, 10 minutos do usuário)

Programa `Spobras.TesteAmbiente`, autocontido, com um botão **Rodar teste**. Ele verifica e mostra **passou / falhou** para cada item, e salva `relatorio-ambiente.txt` em Downloads:

1. O programa abre no PC do trabalho (instalação liberada pela TI).
2. Versão e arquitetura do Windows; escala do monitor.
3. Excel encontrado: versão e 32/64 bits.
4. Criar uma instância invisível do Excel, abrir uma planilha de teste com fórmulas criada pelo próprio programa (e, se o usuário apontar, uma cópia do modelo do cronograma), escrever numa célula de entrada, recalcular, ler um total, exportar PDF, salvar e fechar **sem afetar o Excel do usuário**.
5. Criar, renomear, mover e remover um arquivo de teste em Downloads.
6. Ler a pasta sincronizada do OneDrive (listar, e ler um arquivo que esteja só na nuvem).
7. Gravar e ler o SQLite em `%LOCALAPPDATA%`.
8. Mostrar o ícone na bandeja e uma notificação.
9. Vigiar Downloads: detectar um arquivo novo criado pelo próprio teste.

O usuário devolve o `relatorio-ambiente.txt`. Qualquer falha ajusta esta arquitetura **antes** de construir o app.

## 10. Ordem interna de construção

1. Solução, CI e Teste de Ambiente → **parar e aguardar o relatório do usuário**.
2. Core: tarefas, histórico, arquivos, renomear, zip, organizador.
3. App: casca (menu, início, fila de tarefas, histórico, configurações, perfis) + telas dos módulos de arquivos + bandeja.
4. Documentos e tela do relatório fotográfico; PDF básico.
5. Dados: fontes A e B, base, filtros vinculados, tela Base de dados e Fontes de dados.
6. Cronograma e Modelos Excel (com `Spobras.Excel`).
7. Organizador por conteúdo, consultas salvas, ficha da obra, exportações, extras de PDF, busca, juntar planilhas, duplicados.
8. Revisão geral, instalador final e roteiro de conferência → **entrega única para o teste do usuário**.

OCR fica fora desta entrega (evolução posterior).

## 11. Regras para o Claude Code

- Ler `CLAUDE.md` sempre; ler deste arquivo e da especificação **só as seções do passo em andamento**.
- Um passo da seção 10 por sessão. Ao terminar: atualizar `docs/PROGRESSO.md`, fazer commit e parar.
- **O repositório é público.** Nunca versionar planilhas reais, modelos oficiais, o logo, nomes de usuário, caminhos do PC do trabalho, nomes de pessoas, contratos ou valores reais. Usar `amostras/` com dados sintéticos de mesma estrutura.
- Modelos e logo entram no app pelo próprio usuário (Configurações → Modelos e logo) e ficam em `%LOCALAPPDATA%\ArquivosSPOBRAS\modelos`. O instalador não os contém.
- Não inventar nomes de colunas: o que não estiver em `docs/FONTES.md` é pendência a perguntar.
- Interface e mensagens em português do Brasil. Código e nomes de arquivos sem acentos.
- **Este arquivo é o contexto do projeto.** Toda melhoria implementada entra na seção 13 (como ficou, regras e cuidados) e o plano dela é apagado. `docs/PLANO_*.md` só existe para o que ainda não foi feito.

## 12. App do celular (Android)

Decidido com o usuário em 13/11/2026: Android primeiro, APK gratuito instalado sem loja. No celular: Base (consulta), Relatório fotográfico (prioridade) e ferramentas de PDF. Sem cronograma e sem Excel para PDF.

| Projeto | O que é |
|---|---|
| `src/Spobras.Celular.Telas` (net10.0, Razor) | Telas em Blazor e serviços do celular (`AppCelular`, `BaseCelular`, `RascunhoRelatorio`, `PdfCelular`). Usa Core, Dados e Documentos; testável em Linux. |
| `src/Spobras.Celular` (net10.0-android, MAUI) | Casca fina: `BlazorWebView`, `PlataformaAndroid` (seletor de arquivos SAF com permissão guardada, salvar na pasta escolhida, galeria, compartilhar) e permissão da câmera na WebView. Fora da solução: precisa do workload `maui-android`; o CI compila no job `celular`. |
| `tests/Spobras.Celular.Navegador` | Host de **teste**: as mesmas telas num navegador, com `PlataformaDeTeste` e dados inventados (`AmostraCelular`). Não é o app. |
| `tests/Spobras.Celular.Tests` | Testes da lógica do celular. |
| `tests/celular-visual` | Teste visual (Playwright): sobe o host em quatro cenários (pronto, primeira vez, planilha movida, sem internet), passa por todas as telas em 360×760 e 412×915, confere texto cortado, coisa fora da tela, alvo de toque pequeno e erro de script, e salva as imagens (artefato `telas-celular`). |

Regras do celular:

- Só a planilha mestra. A de Dotações não é usada no celular (a ficha e o relatório não dependem dela).
- A planilha é escolhida uma vez pelo seletor do Android (`ACTION_OPEN_DOCUMENT` + `takePersistableUriPermission`, só leitura). Ao abrir e ao voltar para o app, ela é **copiada** para dentro do app e importada pelo mesmo `ImportadorMestra` do computador; se não mudou (mesmo SHA-256), não importa de novo. Sem internet ou planilha movida: vale a base da última leitura, com aviso.
- O relatório usa o mesmo `PaginadorRelatorio`: o Excel sai pelo `GeradorRelatorio` e o PDF pelo `GeradorRelatorioPdf` (desenhado direto, sem Excel). Fotos ficam numa pasta do app (rascunho em JSON) e sobrevivem a fechar o app.
- Câmera dentro do app (`getUserMedia` na WebView): formatos 4:3, 16:9, tela cheia e 1:1; flash automático, ligado, desligado e lanterna (quando o aparelho permite).
- Arquivos gerados vão para a pasta escolhida (árvore SAF), opcionalmente numa subpasta por escola, sem nunca sobrescrever (nome ganha "(2)").
- Assinatura do APK: com os segredos `ANDROID_KEYSTORE` e `ANDROID_KEYSTORE_SENHA` no GitHub, toda versão sai com a mesma chave e atualiza por cima. Sem eles, o CI usa a chave de teste.

## 13. Melhorias implementadas (como ficou)

Desde 04/12/2026, este arquivo é o contexto do projeto: toda melhoria implementada entra aqui, e o plano dela (`docs/PLANO_*.md`) deixa de existir. Planos só existem para o que ainda não foi feito. O histórico de cada entrega fica em `PROGRESSO.md` e no git.

### 13.1 Relatório: "Ficha da obra + fotos" (hoje "Ficha de Obra"), itens e ordenação (27/11/2026, PC e celular)

- **Dois modelos, um rascunho:** "Relatório fotográfico" e "Ficha da obra + fotos", escolhidos no topo da tela e guardados no rascunho (`Tipo`). A troca redesenha a tela; o que só vale para a ficha some e volta com ela, sem se perder.
- **Uma data e um texto:** o campo Data vale para todos os modelos (na ficha, "Data da vistoria"; com a chave Período, De e Até: ver 13.9). "Descrição geral" e "Observações da vistoria" são o mesmo campo (`Observacoes`, `TextoRico`): na ficha sai formatado, sem limite, continuando na página seguinte; nos outros modelos, limites e formato em 13.9.
- **Borracha em todo campo**, inclusive os da Base: o campo apagado não sai no papel (nem rótulo nem espaço) e continua apagado ao reabrir e no "Atualizar da Base". "Trazer da Base" no campo recupera.
- **Regra geral do projeto:** campo em branco não aparece no papel, nem o rótulo. Na tabela "Itens", as colunas LOCAL e PERÍODO só aparecem se algum item tiver o dado (`ColunasDosItens` em `FichaRelatorio.cs`; quem desenha usa `Colunas`, nunca posições fixas).
- **Ficha:** título "Relatório de Vistoria" com o logo à direita, nome da escola maior, identificação em 2 colunas com a foto de abertura (3 sem ela), e os blocos Objeto, Observações e Itens. Campos extras da Base só se marcados (Modalidade, Término previsto, Situação), sem valores em dinheiro. Páginas de fotos com cabeçalho curto; rodapé "Escola · data" e "Página X de Y".
- **Foto de abertura:** interruptor, tipo (Placa da obra, Fachada da escola, Outra) e borracha com Desfazer. O arquivo original nunca é tocado.
- **Editor das Observações:** negrito, itálico, três tamanhos, tópicos, lista numerada e limpar (Ctrl+B e Ctrl+I no PC). No Excel saem negrito e itálico; tópicos e tamanhos podem variar com a versão do Excel.
- **Itens:** opcionais, na etapa de fotos (nome, local e, na ficha, início, fim e descrição). Filtro, vínculo em lote, criar com Salvar/Cancelar, apagar mandando as fotos para "Sem item"; tudo com Desfazer. A câmera aberta a partir de um item põe as fotos nele.
- **Texto embaixo da foto:** sem "Foto 01" e sem referências a números de foto no papel. Linhas, cada uma só se preenchida: legenda em negrito, item (" · local"), descrição. Sem nada, não sai texto. Faixa de item opcional na ficha (começa desligada).
- **Página de fotos:** todas com o mesmo quadro, inteiras; 1, 2, 4, 6 ou 8 por página (no máximo 4 com descrição). O espaço do texto é igual em todas, pelo maior; sem texto, nada reservado.
- **Ordenar:** por legenda ou item (escolhendo a ordem dos grupos), por formato, por nome, por data ou à mão. As ordenações são estáveis e se combinam; cada uma tem Desfazer.
- **Fora, à espera do usuário:** objeto integral (coluna `OBJETO` da planilha de medições) e cronograma dos itens.
- **Cuidado no WPF:** a caixa "Item" de cada foto não pode ter as opções recriadas; use `OpcoesDeItem`, atualizando no lugar.

### 13.2 Cronograma (19/11/2026)

- **Busca de contrato:** a partir de 3 caracteres; primeiro os contratos cujo número começa com o digitado, do ano mais novo para o mais antigo, depois os que contêm o texto. O botão "Adicionar contrato" traz todas as escolas do contrato (só base Em andamento), com aviso de quantas entraram e Desfazer. Os resultados usam um estilo de item que aceita conteúdo (o `BotaoLink` só desenha texto).
- **Como o modelo antigo de fórmulas, sem os defeitos:** remuneração pelo percentual do campo; meses do primeiro ao último, com total por ano; distribuição linear ou curva S por obra (com "Usar em todas"), e ajustes por mês em % do total ou R$; arredondamento no centavo com a diferença no último mês; resumo por dotação sem limite; só sai o que tem valor.
- **Título automático:** uma obra, o nome dela; várias, "Cronograma SPOBRAS - Portaria X / Lote Y - N unidades".
- **Planilha:** uma linha por obra (agrupar por lote foi recusado). Coluna Lote do tamanho do conteúdo, altura igual pela linha mais alta, cabeçalho azul-marinho com letra branca, TOTAL destacado, totais por ano com fundo leve, paisagem com uma página de largura.
- **Tela:** valor formatado enquanto digita (R$ fixo ao lado); início livre, sem aviso de diferença da OS; obras em cartões de duas linhas; "Como fica" como miniatura da planilha.

### 13.3 Bases "Em licitação" e "A licitar" (19/11/2026; abas próprias nas Configurações em 27/11/2026)

- **Três bases que nunca se misturam:** Em andamento, Em licitação e A licitar. Cada uma com tabela própria no banco (migração 9), aba, colunas e conferência próprias nas Configurações da base. Aba renomeada ou coluna faltando avisa só daquela base, sem impedir a leitura das obras em andamento (`ImportadorLicitacoes`).
- **Leitura:** as abas não são tabelas nomeadas; o cabeçalho é achado pelo nome das colunas (espaços no fim ignorados). Colunas em `FONTES.md`. `Processo` em A licitar é opcional.
- **Não juntar pela escola:** a mesma escola aparece em mais de uma base e até mais de uma vez na mesma aba. A ficha mostra "Esta escola também está em: …" com atalho, sem juntar dados. O lote nunca é usado sozinho: cada grupo é **base + lote + modalidade**.
- **"Contrato Receita" não é o contrato da obra:** é o contrato de receita com a SIURB. A ficha mostra "Contrato de receita: …" separado.
- **Valores (regra confirmada nas fórmulas da planilha):** a coluna com os 10% é a outra × 1,1. O valor da obra é sempre a coluna **antes** dos 10% (`Valor do Contrato com ADM` em Em licitação, apesar do nome; `Valor do Contrato` em A licitar), e o cronograma soma a remuneração uma vez. A coluna com os 10% só confere: se não bater, a conferência avisa e o app não adivinha. A ficha mostra "Valor da obra" e "Com os 10% (recursos)".
- **Onde aparecem:** Base (PC e celular, com seletor, filtros, ficha e selo por base), exportação com modelo por base e cronograma (obra sem datas pede início e término). Relatório fotográfico e resumo por contrato: só Em andamento.
- **Vista "escola vwSGCOE":** só para ligar a mesma escola entre as bases (`idEmpreendimento`); a situação dela nunca sobrescreve a das abas. As abas de resumo são ignoradas.

### 13.4 Celular: câmera, arquivos e leveza (18/11/2026)

- **Carimbo nas fotos e endereço pelo GPS foram retirados do app** a pedido do usuário (18/11/2026).
- **Regra de ouro das otimizações:** nada pode mexer no que guarda o trabalho. "Guardar também na galeria" continua e pode ser desligado; fechar o app não apaga nada; só "Novo relatório" apaga o rascunho; a foto original nunca é alterada. Só pode ser limpo o que o app refaz (miniaturas, preparadas, temporários; miniaturas sem uso há 30 dias saem).
- **Testes de segurança dos arquivos** em toda otimização: hash das fotos e texto do rascunho antes e depois de fechar e reabrir, gerar, fechar no meio do preparo, limpar miniaturas e atualizar o app por cima.
- **Leveza:** um APK por processador (64 e 32 bits, mesma chave e pacote, instala por cima); fonte do relatório reduzida às letras aceitas pelo `TextoMedido`, com o nome "SPOBRAS Relatorio" exigido pela licença; 1 ou 2 fotos preparadas por vez em celular com pouca memória (até 4 nos outros); foto lida já reduzida e preparada uma vez só. Corte de código fica de fora (quebraria Excel e PDF sem aviso).
- **Câmera com fotos seguidas:** a foto entra na lista no toque, com a imagem do visor e "Salvando…"; contador "Salvando N…" e "✓ Salvas" na câmera; os toques não esperam (espera só com 6 salvando, 3 em celular com pouca memória). Enquanto salva, a foto não gira, não move e não recebe legenda. Falha deixa a foto com borda vermelha e "Não salva · toque" (Tentar de novo ou Tirar da lista); nunca some sem aviso. Gerar espera as fotos terminarem. O lugar reservado só existe na memória: não sobra foto fantasma ao reabrir.

### 13.5 PDF para Excel (04/12/2026)

`TabelaPdf.Ler` lê página por página e `GravadorTabela` grava a planilha. Estudado como fazem Adobe (exportar para Excel), ABBYY (áreas de texto e tabela), Camelot e Tabula (com linhas e sem linhas).

- **Três caminhos por página:**
  1. **Com grade** (linhas desenhadas): as células vêm da grade. A palavra fica na célula onde **começa**, então um valor escrito por cima do traço não se parte.
  2. **Sem grade:** análise do alinhamento, abaixo.
  3. **Escaneada:** OCR (quando houver), com as posições convertidas de pixels para pontos (pela largura da imagem na página), e a mesma análise do alinhamento.
- **Desenho técnico (planta, prancha) fica de fora com aviso:** grade com mais de 100 colunas, ou mais de 400 células com menos de 5% preenchidas, ou mais de 50 colunas pelo alinhamento. PDF só de desenho dá a mensagem "só tem desenho técnico".
- **Página sem grade, texto e tabela separados:**
  - **Cortes de coluna** pela cobertura vertical, contando só as linhas com vão largo (espaço maior que 1,2 vez a letra). Parágrafo não entra na conta, senão esconderia a tabela no meio do texto. Um corte só vale se pelo menos 2 linhas o usam (texto dos dois lados, nada atravessando), então uma linha sozinha (rodapé) não cria coluna.
  - **Linha de tabela:** tem vão largo, palavras em 2 ou mais colunas e nenhuma atravessando um corte. Espaço comum que cai por acaso sobre um corte não conta.
  - **Linha sozinha entre linhas de tabela** (nome que quebrou, total só com o valor) continua na tabela.
  - **O resto é texto:** linhas seguidas viram um parágrafo numa célula da largura da página, com quebra de linha (`wrapText`) e alinhado em cima. Juntam se têm o mesmo tamanho de letra, espaçamento coerente, mesma margem ou recuo de primeira linha, não começam com tópico ou número de lista e a primeira palavra da seguinte não caberia na linha de cima. Hífen no fim da linha junta a palavra sem espaço. Negrito diferente só separa quando uma linha é toda negrito e a outra não tem nenhum.
- **Formatação mantida sem grade:** negrito (por trechos, em texto rico no Excel), tamanho, cor e alinhamento (pela margem do texto; em página com menos de 4 linhas, pela folha; linha que começa junto da vizinha fica à esquerda).
- **Altura:** a maior entre as linhas do PDF e a estimativa do Excel (caracteres × tamanho × 0,5 / largura). Parágrafo com mais de 25 linhas vai em pedaços. Nenhuma linha passa de 409 pontos, o máximo do Excel (inclusive a linha alta de foto na grade).
- **Espaços e páginas:** vão maior que a letra vira linha em branco (`Espaco`, que não sai em `Linhas` do resultado). Quebra de página na planilha (`rowBreaks`) entre páginas do PDF quando há texto (`QuebrasDePagina`).
- **Texto:** ligaduras (ﬀ, ﬁ, ﬂ, ﬃ, ﬄ, ﬅ, ﬆ) viram letras comuns e o hífen invisível sai (`TextoPdf.Normalizar`), em PDF e em OCR. Cor em padrão (`PatternColor`) é ignorada sem erro.
- **Avisos na tela (`PdfVm`):** páginas de texto que saíram em parágrafos, páginas lidas pelo alinhamento ("confira") e páginas de desenho que ficaram de fora.
- **Testes:** `PdfParaExcelTextoTests` com PDFs sintéticos: ofício (cabeçalho centralizado e negrito, parágrafos, negrito no meio, lista, assinatura, rodapé cinza, página 2 só com rodapé), tabela sem grade no meio do texto, assinaturas lado a lado, prancha, valor sobre o traço da grade, OCR em pixels, ligaduras, estresse (200 páginas com `SPOBRAS_ESTRESSE=1`) e a planilha validada pelo `OpenXmlValidator`.
- **Opções (05/12/2026, ver 13.6):** "página como está" (padrão) ou "só as tabelas", tudo numa aba ou uma por página, imagens no lugar e área marcada à mão.

### 13.6 Ver e editar PDF; prévia nas ferramentas; opções do PDF para Excel (05/12/2026, só PC)

Decisões do usuário: só no PC; sem assinatura digital (no lugar, um carimbo de identificação); tudo fica fixo (achatado) ao salvar; texto existente não é editado (só "corrigir trecho" por cima, com aviso); página em branco só é marcada, nunca apagada sozinha; todo tipo de PDF; o original nunca muda e a saída é "nome (editado).pdf", com prévia antes e sem sobrescrever; aviso de documento oficial não bloqueia; Desfazer e Refazer em tudo; sem logo SPOBRAS em documento de terceiros. Converter PDF para Word fica como ideia futura.

- **Motor de desenho:** PDFium (pacotes `bblanchon.PDFium.Win32` no app e `.Linux` nos testes, licença BSD/Apache), com ligação própria e pequena em `Spobras.Documentos/Pdf/MotorPdf.cs` (`DocumentoVisualizado`). Uma trava global (o PDFium não é seguro entre threads); o PDF fica na memória (não prende o arquivo). Desenha em BGRA (sem a opção de inverter cores), mede páginas com o giro do próprio PDF, letras e texto por página, tinta (para página em branco) e busca com retângulos. Não muda o SkiaSharp do celular.
  - Medido em PDFs reais (só local): escaneado de 97 páginas abre em 0,3 s; medições de 15 a 38 MB editadas e salvas em 0,1 a 1,1 s.
- **Página quase em branco (`PaginasEmBranco`):** tinta abaixo de 0,6% (texto ≥ 3%, escaneado ≥ 1,2%, página só com número ≈ 0,4%). Só seleciona para revisar.
- **Prévia (`VisualizadorVm` + `VisualizadorPdf.xaml`):** miniaturas proporcionais ao tamanho real (A1 maior que A4), página grande com zoom de 10% a 800%, ajustar à largura ou à página, uma página ou rolagem contínua, ir para a página, busca com destaque (PDF escaneado avisa que não há texto) e Ctrl+roda, Page Up/Down, Ctrl+F. Desenha em segundo plano só a página atual e as vizinhas; solta as distantes.
  - **Nas ferramentas:** "Ver páginas" mostra os PDFs da lista (Juntar na ordem do resultado); em Separar, clicar nas miniaturas preenche os intervalos ("1-3, 5"); em Logo e numeração e em Reduzir, "Ver como fica" faz uma cópia de teste na pasta temporária do app (nada vai para o destino).
- **Editar (`EditorPdf.Gravar` + `EditorPdfVm` + `EditorPdfTela.xaml`):**
  - **Páginas:** girar ±90 e 180, inverter (seleção ou todas), apagar (nunca todas), duplicar, mover arrastando as miniaturas, extrair para PDF novo, inserir página em branco (do tamanho da vizinha), outro PDF (também soltando o arquivo) ou fotos, e achar páginas quase em branco.
  - **Por cima:** texto (tamanho, cor, negrito, alinhamento), data de hoje, ✓ ✗ ●, retângulo, elipse, linha, seta, realce, desenho à mão, imagem e corrigir trecho (branco com texto, com aviso de que o texto antigo continua no PDF digital). Encaixe nas margens de 36 pt, nas bordas e no centro (6 pt). Itens ficam presos à página (seguem quando ela muda de lugar; somem quando ela é apagada; giram com ela, com texto, marcas, carimbo e imagem continuando em pé).
  - **Carimbo de identificação (`CarimboIdentificacao`):** nome (negrito), cargo, rótulo e número (ex.: "RF: 000.000-0"), moldura, linha para assinar, centralizado e letra P/M/G; linha vazia não aparece. "Só nesta", "na última" ou "em todas as páginas" (`EditorPdf.TodasAsPaginas`). "Meus carimbos" em `carimbos.json` na pasta de dados (`ServicoCarimbos`), só neste computador; arquivo estragado não trava.
  - **Formulários (`FormulariosPdf`):** lê campos de texto, escolha, caixa e botão de opção (um lugar por opção, pelo nome do estado ligado da aparência), preenche e muda o lugar; ao salvar, o PDFium fixa tudo (`FPDFPage_Flatten`) e as anotações sem aparência saem.
  - **Desfazer/Refazer:** o estado (páginas, itens e campos) é imutável; cada ação guarda o anterior (até 200). Arrastar e digitar contam como um passo só.
  - **Avisos de documento oficial (`AvisosPdf`):** assinatura digital no arquivo, texto "assinado eletronicamente" e código verificador (SEI); perguntam, não bloqueiam.
  - **Salvar:** grava numa temporária, mostra a prévia do arquivo novo e só então copia para "nome (editado).pdf" (nome livre, nunca sobrescreve), registrado no histórico como arquivo criado.
  - **Geometria:** o PDFsharp desenha ignorando /Rotate e a origem da caixa; `Geometria` converte entre a página como aparece (origem no alto a esquerda) e o espaço do PDF para todos os giros e caixas deslocadas.
- **PDF para Excel, opções (`OpcoesExcel`, `AreaPdf`, `ImagensPdf`):** "página como está" (padrão) ou "só as tabelas" (o texto em volta vai para a aba "Texto" ou fica de fora; PDF sem tabela avisa); tudo numa aba ou uma aba por página; logo, selo e fotos vão sempre, recortados da página desenhada pelo PDFium e postos na linha da planilha que começa logo acima deles (`LinhaTabela.Topo`), menos em página escaneada, girada ou de desenho; área marcada a mão na prévia lê só o que está dentro (letras, palavras e traços da grade).
- **Testes:** `MotorPdfTests`, `EdicaoPdfTests` (giros × caixa deslocada, formulários e botão de opção, carimbo, avisos, imagem, estresse de 500 páginas), `PdfParaExcelOpcoesTests`, `EditorPdfVmTests` e `PdfPreviaTests` no Linux; telas do editor e da prévia fotografadas no CI (`TelasDeVerdadeTests`). Os testes fixam A4 (no Windows dos EUA o PDFsharp cria Carta).


### 13.7 PDF com texto ilegível e formulários no PDF para Excel (07/12/2026)

Caso real do usuário (notas de reserva geradas por sistema, analisadas só fora do repositório): na tela o texto aparece certo, mas a fonte (Type 3, sem tabela de letras) não diz qual letra é cada desenho. Ao copiar ou extrair, sai embaralhado ("M*N*O)+O.P(QQ"), inclusive em outros programas. A planilha saía com esse lixo e tudo numa coluna.

- **Detecção (`LegibilidadePdf.Ilegivel`):** proporção de símbolos que quase não aparecem em documento (`! " # & * + < = > ? @ [ \ ] ^ _ ` { | } ~`), caractere de controle ou de uso privado. Texto comum fica perto de 1%; o embaralhado, de 15%. Limite: 8%, com pelo menos 40 caracteres na página.
- **Leitura:** a página embaralhada é desenhada pelo PDFium (288 dpi) e lida pelo OCR do Windows (`LegibilidadePdf.LerPeloDesenho`), com as posições voltando para pontos. Vale no PDF para Excel (`TabelaPdf.Ler`, também com área marcada) e em `TextoPdf.Extrair` (busca nos arquivos). Sem OCR, a página não entra com lixo: fica sem texto e, se nada sobrar, a mensagem explica que o texto não é legível e só o OCR do Windows lê. Logo e selo dessa página continuam indo para a planilha (ela não é escaneada). `TabelaLida.PaginasIlegiveis` diz quais eram; a tela avisa ("o PDF tem texto ilegível").
- **Tamanho da letra no OCR (`ComFonte`):** cada linha leva a altura mediana das palavras; linhas a até 25% do tamanho mais comum da página ficam com ele (acento não aumenta mais a letra); título e rodapé mantêm o seu.
- **Formulário (nota, requisição, ficha):** rótulo e valor com espaço largo, mas cada seção põe o valor num lugar, então não há colunas que atravessem a página e o rótulo caía junto do valor. A página é formulário quando pelo menos 3 linhas com espaço largo (e 25% delas) perderiam esse espaço na tabela pelo alinhamento. Aí as colunas saem dos lugares onde os trechos começam, **nas páginas todas juntas** (inícios a até 4 pt são a mesma coluna; com várias páginas, só os que se repetem), e cada trecho vai para a coluna onde começa, mesclado até o próximo: "Órgão:" | "01.00 - Secretaria Alfa" | "SEC", igual em todas as páginas. Tabela alinhada comum continua como antes.
- **Testes:** `PdfIlegivelTests` (PDF sintético com fonte Type 3 sem tabela de letras, `tests/Compartilhado/PdfEmbaralhado.cs`, que o PDFium desenha certo; OCR falso que confere a página desenhada; sem OCR; `Extrair`; PDF comum não passa pelo OCR), `PdfFormularioTests` (colunas iguais em duas páginas, mesclas, tabela alinhada sem mudança), teste da tela em `RelatorioEPdfTests` e o OCR do Windows de verdade no CI (`OcrWindowsTests`). Conferido também no PDF real com um OCR de teste no Linux e a planilha aberta no LibreOffice (só local).

### 13.8 Relatório de medições (08/12/2026; versão 2 em 09/12/2026, só PC)

Aba **Medições** na tela Base (ao lado de Em andamento, Em licitação e A licitar). Um relatório por contratada, para fiscais e gestores de contrato. A versão 2 (tabela **Contratos**, "opção B") foi escolhida pelo usuário entre dois protótipos em PDF; o modelo de referência agora é o próprio PDF gerado pelos testes (`SPOBRAS_MEDICOES_TESTE=<pasta>`). `docs/interface/Medicoes.dc.html` e `MedicoesExcel.dc.html` são da versão 1 (filtros e prévia continuam valendo).

- **Modelo (`Spobras.Core/Base/RelatorioMedicoes.cs`):** recebe as obras da contratada e as medições dos contratos delas. A medição entra pela obra (contrato + escola) e o nome da escola vem sempre da obra. Portaria da medição (coluna opcional `portaria`, em `MedicaoLida.Portaria`) e, sem ela, a da obra.
- **Portaria resumida:** a Dotações ganhou as colunas `Portaria Completa` e `Portaria Resumida` (opcionais no importador; migração 10 guarda `completa` e `resumida` em `Portaria`). `PortariasResumidas` (Core) converte o texto da mestra para a forma curta ("3", "2 (2025)"): apelido → portaria da base; igual a completa, rótulo ou resumida (sem caixa e acento); pelo número quando único; por número e ano. Sem resposta da Dotações (ainda não relida, ou portaria que ela não tem), fica só o número lido do texto ("Nº 03 (2021)" → "3"); o texto completo nunca sai no relatório. Identificação: "Portarias: 2 (2025), 3 e 4".
- **Identificação:** com mais de um contrato, só Contratada, Contratos, Escolas e Portaria(s); Data da OS, Término, Status do contrato e Prazo só aparecem com um contrato (ou uma escola).
- **Medições** (antes "Histórico de medições"): ordem portaria → contrato → número da medição, com comparação numérica (3 → 0003C → 4) e escola. Valor da medição = considerado + reajuste. `PAGAMENTO EFETUADO` aparece como **Pago**; os outros status exatamente como no sistema. Pagas = esse status; em trâmite = as outras, de contrato em andamento. Medição não paga de contrato concluído e "sob gestão da SIURB" não entram. **Protocolo:** com data, a data; sem data e paga (contrato antigo, de antes do sistema) "—" em cinza; sem data e não paga, **Análise fiscal** em laranja (ainda não subiu para a GEC). A coluna Status do PDF e do Excel tem a largura do status mais comprido do recorte.
- **Contratos** (uma linha por escola, agrupadas por contrato; não depende do recorte, exceto Em trâmite): Contrato (célula mesclada em três linhas: número, "Portaria 3", "Lote 12"), Escola, Valor P0, Aditado, adit %, Valor Total (contratado c/ aditamento), **Pago** (coluna `VALOR PAGO` da mestra), **Saldo a pagar** (calculado: Valor Total − Pago), **Em trâmite** (soma das medições não pagas da escola no histórico filtrado; última coluna de valor), Término, Prazo ("N dias", "Vence hoje", "Vencido há N dias" em vermelho, "Encerrado") e Status do contrato. Término, Prazo e Status ficam mesclados no contrato quando iguais. Sem subtotais; só a linha **Total** no fim. Um grupo só quebra de página se não couber numa página inteira; sem "(continuação)".
- **Execução financeira:** Valor Total, Pago, Saldo a pagar, % pago e Em trâmite (laranja).
- **Filtros:** contratada (obrigatória, com busca por parte do nome sem acento, as que começam com o trecho primeiro: `BuscaPorTrecho`), escola, portaria, contrato, status da medição, período (início da medição) e Todas / Pagas / Em trâmite.
- **PDF (`GeradorMedicoesPdf`):** A4 paisagem; cabeçalho com logo, título, recorte, "Posição em" e contratada; Identificação, Execução financeira, Contratos, Histórico; tudo centralizado; cabeçalho de coluna em até duas linhas e nunca mais estreito que sua palavra mais longa; nada é cortado nem vira "…": o texto diminui até 6,5 pt e, se ainda não couber, quebra em quantas linhas precisar e a linha da tabela cresce (valor em reais só diminui, não quebra); tabela longa continua na página seguinte com o cabeçalho repetido; rodapé com recorte, "Gerado em" e "Página X de Y". Uma escola → PDF por escola; um contrato → por contrato; senão, da contratada.
- **Excel (`ExportacaoMedicoes`):** uma aba, paisagem ajustada à largura; seção Contratos (Contrato, Portaria e Lote mesclados por grupo; adit % e saldo com fórmula; Total com `SOMA`) e depois o Histórico; valores e datas nativos, número da medição como texto. Nunca sobrescreve.
- **Tela (`MedicoesVm`, `MedicoesPainel`):** contratada em caixa editável com sugestões; prévia com as mesmas tabelas do PDF, botões Gerar PDF e Gerar Excel (pasta de destino da Base), "Mostrar na pasta".
- **Desempenho (09/12/2026):** na tela, leitura da base e montagem rodam em segundo plano (`MedicoesVm.EmSegundoPlano`, ligado pelo `BaseVm` quando a interface não é a direta dos testes) e só o último pedido entra; espera de 250 ms depois do último clique ou tecla; a prévia troca cada lista inteira (uma notificação só); "Atualizando…" enquanto calcula; exportar espera o relatório pronto. A tabela de Medições tem rolagem própria e virtualização (altura máxima = área visível da prévia). `RelatorioMedicoes.Montar` indexa as medições por contrato + escola e normaliza filtros e status uma vez (1.536 medições: de 39 para cerca de 10 ms no Linux).
- **Testes:** `RelatorioMedicoesTests` (ordem, valores, pago, saldo, em trâmite por recorte, prazo, recortes, contrato concluído, banco, portaria resumida e importação da Dotações), `PortariasResumidasTests` (resolvedor e busca), `MedicoesExportacaoTests` (PDF por contrato, escola e contratada, status comprido inteiro, contrato com 45 escolas, quebra de página, Excel com mesclas e fórmulas), `MedicoesVmTests` (busca, uma notificação por lista, cliques seguidos em segundo plano), `RelatorioMedicoesPesoTests` (160 escolas e 4.800 medições; o dobro com estresse) e a foto da tela em `TelasDeVerdadeTests` (Windows).
- **Fica para depois:** a aba no celular.

### 13.9 Relatório Simplificado, período e editor de tópicos (11/12/2026, PC e celular)

Aprovado pelo usuário a partir de um protótipo (fora do repositório). O que está em branco não aparece no papel.

- **Três modelos**, nesta ordem no seletor: **Relatório Simplificado** (`TipoRelatorio.Simplificado = 2`), **Relatório Fotográfico** (`Fotografico = 0`) e **Ficha de Obra** (`Ficha = 1`). Os números antigos continuam (rascunhos abrem iguais). Nome sugerido: "Relatório Simplificado - …" ou "Relatório Fotográfico - …" (`CabecalhoRelatorio.NomeSugerido(dados, tipo)`), com a data final.
- **Simplificado:** cabeçalho completo e descrição (até 700 caracteres, `OpcoesRelatorio.MaximoDoTexto`) só na página 1; nela, 6, 4 (padrão), 2 ou nenhuma foto (`FotosNaPrimeira`, `CapacidadesNaPrimeira`). Nas outras, sem cabeçalho, fotos a partir da margem de cima, 6 (padrão) ou 8 (`CapacidadesSimplificado`). Só legenda e item embaixo da foto (`ModoEfetivo`: o modo "Legenda e descrição do serviço" não existe nele; a descrição de cada foto fica guardada). Rodapé em todas ("Escola · período" e "Página X de Y"); assinaturas no fim. Se a descrição não deixa caber as fotos escolhidas na página 1 (quadro menor que 40 mm), o app impede e diz quantas cabem.
- **Paginador (`PaginadorRelatorio`):** `Layout` guarda topo, linhas e quadro da página 1 e das outras (iguais fora do Simplificado). Encolher para as assinaturas mexe só no quadro da página da última foto. A altura de cada linha é recalculada depois de virar a página (o quadro da página 2 do Simplificado é outro).
- **Data | Período (três modelos):** chave Período liga "De" (`DadosRelatorio.Inicio`) e "Até" (`Data`). No papel, "Período: 07/12/2026 a 11/12/2026" (`CabecalhoRelatorio.LinhaDaData`, `TextoDaData`); na ficha, "PERÍODO DA VISTORIA"; o rodapé usa o período. De depois de Até, ou De sem Até, impede gerar. Rascunhos: PC `Periodo`, `InicioTexto`; celular `Periodo`, `Inicio`.
- **Relatório Fotográfico:** descrição até 450 caracteres (contando só o texto, `TextoRico.Caracteres`), em todas as páginas, com as linhas, tópicos e negrito escritos (campo rico `LinhaDoCampo` desenhado por `DesenhoRelatorio`; no Excel, uma célula com uma linha por bloco, marcador e negrito/itálico). Se a descrição deixa as fotos com menos de 85% do tamanho sem ela, aviso "Conferir" sugerindo o Simplificado.
- **Colagem (`Colagem.Montar`, Core, a mesma regra no PC e no celular):** uma linha por parágrafo, quebras de qualquer sistema (inclusive U+2028), sem invisíveis e linhas vazias. Com duas ou mais linhas com marcador ("- ", "• ", "* ", "1. ", "1) "…), vira lista: marcador sai, ";" do fim fica, números viram lista numerada, e a linha sem marcador que termina com ":" (ou sem ";" quando os itens têm) vira título em negrito. O primeiro Desfazer volta ao texto como veio; o segundo desfaz a colagem.
- **Editor do PC (`EditorTopicos`, `EditorRico`):** barra sem foco (`Focusable=False`) e o texto não é recarregado ao sair (antes, o recarregamento quebrava os tópicos e o Desfazer); colar pelo `DataObject.AddPastingHandler` com texto puro; tópicos e numerada ligam em todas as linhas escolhidas ou tiram de todas (remonta o documento; o WPF não desfaz isso de forma confiável, então cada operação guarda as linhas de antes, em XAML, e o Ctrl+Z do editor volta a elas: `EditorTopicos.Desfazer`; o resto usa o Desfazer do WPF); Enter em tópico vazio e Backspace no começo do tópico saem da lista; Shift+Enter abre linha sem marcador; "- " no começo vira tópico ("1. " numerada); Ctrl+Shift+L; botão "+ Itens" (itens como "Nome · Local", sem título). `LineBreak` vira parágrafo ao gravar.
- **Editor do celular (`editor.js`, `EditorRico.razor`):** listas e Desfazer próprios (botão ↶, Ctrl+Z e `historyUndo`), sem `execCommand` de lista; `beforeinput` para Enter, apagar, Shift+Enter e "- " (nada durante a composição do teclado); colar chama `Colar` no C# (`Colagem`); `defaultParagraphSeparator = p`; botão "+ Itens" quando há itens. O editor trabalha com linhas `{tipo, html}` e remonta o HTML guardando o cursor como (linha, letras).
- **Testes:** `RelatorioSimplificadoTests` (Core: colagem, período, limites, distribuição 4+8, página 1 sem fotos, aviso, assinaturas, campo vazio), `RelatorioSimplificadoDocumentosTests` (PDF lido com PdfPig: tópicos em linhas, cabeçalho só na 1ª, rodapé com período; Excel válido; 200 fotos com 8 por página), `RelatorioFichaVmTests` (limites 450/700, período, Simplificado no PC), `EditorTopicosTests` (RichTextBox real no Windows: colar com dois desfazer, tópicos em todas as linhas, Enter, Backspace, Shift+Enter, "- ", itens), `RascunhoFichaTests` (celular) e o teste visual do celular (colar, ↶ duas vezes, tópicos, Simplificado com período).

