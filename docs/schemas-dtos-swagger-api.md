# Uso do Swagger

Este documento descreve como utilizar o Swagger da API. Os schemas são gerados pelo próprio código e não devem ser duplicados manualmente nesta documentação.

## Abrir o Swagger

Em Development, acesse `http://localhost:5152/swagger`.

## Autenticar

1. Obtenha um token pelo endpoint `POST /api/v1/auth/login`.
2. Clique em **Authorize** no Swagger.
3. Informe somente o `access_token`.
4. O Swagger adiciona o prefixo `Bearer` automaticamente.

## Consultar endpoints

- Escolha uma rota versionada.
- Confira os parâmetros exigidos.
- Execute a requisição.
- Verifique o código de resposta e o JSON retornado.

Os schemas mostrados em **Schemas** são gerados a partir das classes de contratos, das entidades e das propriedades anotadas nos controllers. Qualquer alteração no código pode atualizá-los automaticamente.
