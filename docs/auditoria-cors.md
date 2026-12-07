# Auditoria de CORS

## Resultado

A WebApi utiliza CORS explicitamente para o WebApp:

- origens configuradas em `Cors:AllowedOrigins`;
- métodos HTTP permitidos pelo uso da API;
- cabeçalhos comuns permitidos;
- nenhuma origem indiscriminada em `AllowAnyOrigin`.

O projeto é servido principalmente pelo padrão WebApp como backend intermediário. O navegador envia requisições para o WebApp na mesma origem, enquanto o servidor gera JWT e chama a WebApi.

## Configuração

Em Development, o appsettings pode utilizar `http://localhost:5085` e `https://localhost:5085`.

Em Production, a configuração deve conter somente origens HTTPS:

```json
{
  "Cors": {
    "AllowedOrigins": [
      "https://webapp.seu-dominio.example"
    ]
  }
}
```

Não use `AllowAnyOrigin` com credenciais ou autenticação por cookies. A origem deve ser definida sem barra final e sem usuário ou senha.

## Preflight

Requisições com métodos, cabeçalhos ou JSON não simples podem gerar uma solicitação `OPTIONS`. A política CORS deve estar antes da autenticação e da autorização no pipeline.

## Validação

Os testes integrados verificam:

- origem HTTP local permitida;
- origem externa não configurada rejeitada;
- presença ou ausência do cabeçalho `Access-Control-Allow-Origin`;
- autenticação continuando separada da política CORS.
