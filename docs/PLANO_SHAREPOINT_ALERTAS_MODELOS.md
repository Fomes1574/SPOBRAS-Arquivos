# SharePoint, alertas e biblioteca de modelos

Ideias registradas em 08/12/2026. O relatório de medições já está pronto (`ARQUITETURA.md`, seção 13.8).

## Premissa de custo

Cenário de R$ 0 de custo adicional sobre a licença corporativa existente. Antes de um piloto, confirmar com a TI se o plano cobre SharePoint Online, Outlook corporativo e fluxos agendados do Power Automate com conectores padrão. O piloto também depende da política de acesso externo e da autorização para instalar uma solução interna no SharePoint.

## Versão web e arquivos em vários sites

- Abrir uma página interna do SharePoint com a conta de trabalho. Uma solução cliente no SharePoint Framework (SPFx) é candidata para usar a hospedagem existente.
- Salvar rascunhos, relatórios e documentos gerados em listas e bibliotecas autorizadas. O mesmo rascunho deve poder ser reaberto no computador ou no celular. A primeira versão pode exigir conexão para ler e gravar.
- Reunir, num painel, sites e bibliotecas compartilhadas autorizadas e o OneDrive corporativo do usuário. Mostrar site, biblioteca e pasta em cada resultado.
- Consultar e editar com as permissões delegadas da pessoa conectada. Usar as permissões mínimas. Quando a biblioteca permitir, abrir documentos do Office no navegador e salvar no local escolhido. A planilha mestra continua em somente leitura.
- A consulta web usa os dados já sincronizados, inclusive com o PC desligado. Um arquivo que esteja apenas no disco precisa chegar a uma biblioteca ou pasta sincronizada para aparecer.
- Piloto sugerido: duas bibliotecas, uma pasta privada acessível pela conta e um rascunho retomado em outro dispositivo. Conferir acesso somente leitura, versões concorrentes e a data da última atualização.

## Aviso de término da obra

- Fluxo agendado na nuvem, no horário de Brasília, consulta a data de término vigente no SharePoint. Envia e-mail pelo Outlook no dia em que a obra chega a 0 dias, com o link para o registro.
- Registrar um envio por obra e data de término. A prorrogação é uma nova data e só pode alimentar o alerta depois de constar na fonte.
- O fluxo pode rodar com o PC desligado. A data precisa estar atualizada no SharePoint.
- WhatsApp automático fica como opção futura. Um lembrete iniciado pela empresa usa modelo de mensagem na plataforma oficial e pode ser cobrado por mensagem entregue. Para o piloto de custo zero, usar e-mail e as notificações do Outlook no celular.

## Biblioteca de modelos

- Uma biblioteca de modelos com planilhas Excel, documentos Word, apresentações PowerPoint e outros formatos aceitos na biblioteca. Um modelo cadastrado pelo celular aparece na mesma biblioteca no computador, e vice-versa.
- A ação **Usar modelo** cria uma cópia em pasta de destino. Fórmulas e formatação do arquivo são preservadas pela cópia e o modelo publicado continua disponível para novos usos.
- Começar pela cópia de arquivos. Preencher automaticamente campos com a Base é uma evolução por formato. O conector Excel Online (Business) é padrão e trabalha com tabelas. A ação pronta para preencher modelo no Word Online (Business) usa conector Premium.

## Ordem sugerida quando a prioridade voltar

1. Biblioteca de modelos e cópia para pasta autorizada.
2. Piloto de e-mail de vencimento.
3. Painel web com as duas bibliotecas e teste de retomada de rascunho entre dispositivos.

## Referências

- [SharePoint Framework](https://learn.microsoft.com/en-us/sharepoint/dev/spfx/sharepoint-framework-overview) e [permissões do Microsoft Graph](https://learn.microsoft.com/graph/permissions-overview).
- [Licenciamento do Power Automate](https://learn.microsoft.com/pt-br/power-platform/admin/power-automate-licensing/faqs) e [fluxo agendado](https://learn.microsoft.com/pt-br/power-automate/run-scheduled-tasks).
- [Modelos no SharePoint](https://support.microsoft.com/en-us/sharepoint/documents-and-library/set-a-custom-template-for-a-sharepoint-library), [Excel Online (Business)](https://learn.microsoft.com/en-us/connectors/excelonlinebusiness/) e [Word Online (Business)](https://learn.microsoft.com/pt-br/connectors/wordonlinebusiness/).
- [Preços da plataforma oficial do WhatsApp](https://developers.facebook.com/documentation/business-messaging/whatsapp/pricing).
