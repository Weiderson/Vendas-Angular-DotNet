WebApp · DataTables · Web API

# Inativação e reativação sem recarregar a página

Este guia descreve como as ações de inativar e reativar atualizam o grid e os indicadores do
painel usando a API e uma resposta Ajax, preservando a página aberta.

## Resultado

As mudanças de estado são enviadas à API autenticada e persistidas no banco de negócio
compartilhado. Depois de salvar, o WebApp devolve os dados atualizados em JSON; o navegador
redesenha as linhas do DataTable, atualiza os indicadores e redesenha o gráfico sem solicitar
uma nova página.

A opção **Exibir inativos** continua enviando um GET para mudar o conjunto de
vendedores exibido. As confirmações de inativação e reativação evitam o reload da página.

## Fluxo da operação

1. O usuário escolhe **Inativar** ou **Reativar** e confirma no modal.
2. O JavaScript envia um POST Ajax protegido por antifalsificação, com o identificador e o filtro atual.
3. O controller emite um JWT para o usuário e envia um PATCH autenticado à API.
4. A API altera `Situacao`, `DtExclusao` e `DtAlteracao` no banco compartilhado, sem modificar as vendas.
5. O controller consulta novamente os vendedores e os totais e retorna os dados atualizados em JSON.
6. O DataTable redesenha as linhas; os cards e o gráfico também são atualizados na página atual.

O PATCH da API é idempotente: repetir o mesmo estado não altera a data de exclusão já gravada.
Após o POST do WebApp não há um GET de redirecionamento.

## Métodos do servidor

| Método | Responsabilidade |
| --- | --- |
| `Index(bool incluirInativos = false)` | Monta a primeira renderização da página, configura os valores usados pelos cards e passa ao grid vendedores ativos ou, quando solicitado, também os inativos. |
| `PainelVendedoresService.ObterAsync(...)` | Centraliza a consulta usada pela página e pela ação Ajax. Conta os vendedores ativos, lê a projeção do ano e calcula os totais de vendas não excluídas. Os totais do painel continuam considerando apenas vendedores ativos. |
| `Delete(...)` e `Reactivate(...)` | As ações chamam `AtualizarStatusAsync`, que gera o JWT do usuário e chama `PATCH /api/v1/vendedor/{id}/status`. Após a API responder, o controller consulta o banco compartilhado e devolve o JSON do grid e do painel. |
| `VendedorController.UpdateStatus(...)` | Atualiza `Situacao`, `DtExclusao` e `DtAlteracao`, preservando os registros de venda. Retorna `204 No Content` quando o estado foi aplicado ou já estava correto. |

O método `Details` não foi alterado para esta funcionalidade.

## Atualização no navegador

### Confirmação e requisição

O handler delegado do DataTables abre um modal configurado para a ação. Ao confirmar, o botão
é desabilitado durante o POST para evitar envios repetidos. A requisição inclui o token
antifalsificação, `id` e `incluirInativos`, para que a resposta respeite
o filtro atual.

### Linhas do DataTable

`createVendedorRow()` cria as células e os controles da linha usando elementos DOM.
O nome, e-mail e demais valores vindos do servidor são inseridos com `textContent`;
os trechos de HTML são apenas ícones fixos da interface. A API do DataTables
`clear()` e `rows.add()` substitui os dados, e `draw(false)`
redesenha sem reiniciar a página atual. Se a alteração deixar a página atual fora do intervalo,
o código seleciona a última página disponível.

### Indicadores e gráfico

`updateDashboard()` atualiza o total anual, a lista de melhores desempenhos e a
projeção individual. Também atualiza os dados do gráfico Chart.js: vendas anuais, diferença
entre vendas e projeção e a cor correspondente à diferença positiva ou negativa.

O filtro da caixa **Exibir inativos** é enviado por GET quando alternado; após a
nova renderização, a caixa permanece marcada conforme o parâmetro recebido pelo controller.

## Dados e regras preservadas

- A inativação é lógica: o registro do vendedor permanece no banco.
- As vendas existentes não são excluídas junto com o vendedor.
- Com o filtro desligado, o vendedor inativado desaparece do grid atualizado.
- Com o filtro ligado, vendedores inativos exibem a ação **Reativar**.
- Reativar limpa `DtExclusao` e altera `Situacao` para `Ativo`.
- Os indicadores e melhores desempenhos excluem vendedores inativos.
- A ordenação, a busca e a página atual do DataTable são mantidas quando ainda válidas.

## Recursos utilizados

- ASP.NET Core MVC e Razor para a página e as ações do controller.
- Entity Framework Core na API para persistir o estado e no WebApp para reler o painel.
- JWT e `IHttpClientFactory` para a chamada autenticada do WebApp à API.
- jQuery Ajax e antifalsificação para enviar o POST e receber o JSON.
- DataTables para redesenhar as linhas sem reinicializar o componente.
- Chart.js para atualizar o gráfico sem recriar a página.
- Bootstrap Modal para confirmar a ação.

A implementação reutiliza as dependências já presentes no projeto. O endpoint versionado
usa o banco compartilhado e não requer coluna ou migração.

## Validação

- `dotnet build .\WebApi\WebApi.csproj --no-restore`: concluído sem avisos ou erros.
- `dotnet build .\WebApp\WebApp.csproj --no-restore`: concluído sem avisos ou erros.
- `git diff --check`: concluído sem problemas de formatação.
- Teste de integração isolado do endpoint PATCH: inativação, reativação e repetição idempotente confirmadas.

A compilação verifica o controller e as views Razor. O teste de integração usou um banco
temporário; a interface ainda não foi validada visualmente em um navegador.

## Arquivos relacionados

- Controller VendedorApp
- View do painel e do DataTable
- Estilos do DataTable
- API de vendedores v1
- Contrato de estado do vendedor
- README do projeto
