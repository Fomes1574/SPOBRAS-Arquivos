# Plano: aba Medições sem travar nos filtros

Revisão de 09/12/2026, feita depois que o usuário relatou travamentos ao filtrar. Ainda não implementado.

## O que acontece hoje (a cada filtro)

1. **Tudo roda na tela.** `MedicoesVm` lê o banco (`DadosDeMedicoes`) ao trocar de contratada e remonta o relatório (`RelatorioMedicoes.Montar`) a cada marca de filtro, na mesma linha de execução da interface. Enquanto isso, a janela não responde.
2. **A prévia é refeita linha por linha.** `Montar` limpa `Historico`, `Situacao` e `Indicadores` e adiciona item por item. Cada item adicionado avisa a tabela, que se mede e se desenha de novo. Com 300 medições, são 300 avisos por clique.
3. **As tabelas não são virtuais.** As duas `DataGrid` ficam dentro de um `ScrollViewer` da página, então o WPF cria todas as linhas e células, até as que não aparecem na tela: 300 medições × 12 colunas são 3.600 células, recriadas a cada filtro. Agora, com a quebra de linha (nada de "…"), cada linha tem altura própria e medir fica mais caro.
4. **Filtro de marcar várias opções remonta a cada clique.** Marcar 5 escolas são 5 remontagens seguidas, cada uma com os itens 1 a 3.
5. **O cálculo repete trabalho.** `Montar`, para cada escola, percorre todas as medições do contrato e tira os acentos do nome da escola de novo em cada comparação. Medido no Linux, com 64 escolas e 1.536 medições: 39 ms por remontagem. Não é a maior causa, mas soma com as outras e cresce rápido com contratadas grandes.

O filtro de opções (`FiltroMultiplo`) já junta as mudanças da lista numa atualização só; não precisa mexer.

## Melhorias propostas (nesta ordem)

1. **Trocar as listas de uma vez.** A VM monta as linhas novas numa lista comum e troca a coleção inteira (uma notificação só), em vez de `Clear` + `Add` item por item. É a maior economia e a mais simples.
2. **Calcular fora da tela.** Leitura do banco e `Montar` vão para segundo plano (`Task.Run`). Só o resultado do último pedido entra na tela (pedido antigo que terminar depois é descartado). Enquanto calcula, a prévia mostra "Atualizando…" e os filtros continuam respondendo. Exportar PDF e Excel usa o relatório já pronto.
3. **Esperar o usuário terminar de clicar.** Remontar 250 ms depois do último clique ou da última tecla (nas datas também). Marcar 5 escolas seguidas vira uma remontagem só.
4. **Tabela de medições virtual.** A tabela de medições ganha rolagem própria e virtualização (`VirtualizingPanel.IsVirtualizing`, modo `Recycling`, rolagem por pixel): só as linhas visíveis existem. A página continua com Identificação, Execução financeira e Contratos em cima; Medições ocupa o resto da altura. A tabela de contratos é pequena e fica como está.
5. **Cálculo indexado.** `Montar` agrupa as medições por contrato e escola uma vez (nome sem acento calculado uma vez por medição) e as comparações de filtro usam conjuntos já normalizados. Meta: menos de 10 ms para 1.500 medições.
6. **Teste de peso.** Contratada sintética grande (por exemplo, 20 contratos, 150 escolas, 5.000 medições): `Montar` abaixo de um limite fixo no CI e a VM aplicando um filtro sem refazer as coleções item a item.

## Como conferir

- Testes de VM: troca de filtro gera uma notificação por coleção; pedidos sobrepostos ficam com o último; o atraso junta cliques seguidos.
- Teste de peso no Core (com `SPOBRAS_ESTRESSE=1`, contratada ainda maior).
- No PC do usuário: a contratada do relatório real deve filtrar sem a janela parar.
