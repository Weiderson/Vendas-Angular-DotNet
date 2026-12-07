# Configuração de proxy

## Proxy da aplicação

O WebApp atua como backend intermediário para o navegador:

1. O navegador chama uma rota do WebApp por cookie.
2. O WebApp valida o usuário autenticado.
3. O WebApp gera o JWT.
4. O WebApp envia a requisição à WebApi com `Authorization: Bearer <token>`.

Essa arquitetura reduz a exposição do JWT ao navegador.

## Proxy reverso

Quando o WebApp ou a WebApi estiver atrás de Nginx, IIS, balanceador ou plataforma de hospedagem, habilite e configure os proxies conhecidos no respectivo serviço. Fora de Development, os cabeçalhos encaminhados só são processados quando `Proxy:TrustForwardedHeaders` está habilitado e há ao menos um proxy conhecido.

```json
{
  "Proxy": {
    "TrustForwardedHeaders": true,
    "KnownProxies": [
      "127.0.0.1"
    ]
  }
}
```

O sistema aceita os cabeçalhos `X-Forwarded-For` e `X-Forwarded-Proto` somente de proxies conhecidos e limita a cadeia a um salto.

A WebApi autentica suas chamadas para as rotas internas do WebApp com `InternalApi:Key`. Configure a mesma chave Base64 de 32 bytes nos dois serviços, distinta da chave JWT, sem colocá-la no repositório. Use HTTPS fora de Development e restrinja o acesso às rotas internas na rede.

## HTTPS em produção

Fora de Development:

- a WebApi exige URLs HTTPS;
- o WebApp aplica HSTS;
- o redirecionamento HTTPS é habilitado;
- CORS vazio é rejeitado na inicialização;
- origens CORS devem ser HTTPS.
