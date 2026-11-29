---
description: Auditoria completa de segurança, JWT/Cookies, pacotes LTS e invariantes do Easy Frete
---

Execute uma auditoria rigorosa no repositório sem alterar comportamento funcional ainda. Gere um relatório estruturado com Severidade (Crítica, Alta, Média) e arquivo/linha exata para cada falha encontrada:

1. **Auditoria de Autenticação, Sessão e Cookies:**
   - Verifique se algum token JWT está sendo exposto no JSON de resposta ou salvo em `localStorage`/`sessionStorage` no `frontend/`.
   - Verifique o tempo de expiração (`Expires`) do Access Token JWT.
   - Confirme se os cookies de autenticação possuem `HttpOnly = true`, `Secure = true` e `SameSite` configurado, e se o `fetch` no front-end usa `credentials: 'include'`.
   - Verifique se existe algum estado de usuário armazenado em memória (`ISession`, variáveis estáticas) que torne o back-end _stateful_.

2. **Auditoria de Hardcoded e Segredos:**
   - Vasculhe `backend/`, `frontend/` e `Dockerfile*` em busca de chaves JWT, `X-Api-Key`, senhas, strings de conexão ou tabelas de frete/tarifas fixas no código.
   - Verifique se `ApiSettings` valida no startup (Fail-Fast) todas as variáveis de ambiente obrigatórias.

3. **Auditoria de Endpoints e Banco de Dados:**
   - Verifique se algum endpoint `MapPost` ou `MapPut` recebe entidades do EF Core diretamente (risco de Mass Assignment) em vez de DTOs.
   - Verifique se endpoints autenticados validam o `UsuarioId` do token para evitar IDOR.
   - Confirme que nenhuma migration existente em `backend/EasyFrete.Api/Data/Migrations` foi editada de forma destrutiva.

4. **Verificação de Ferramentas e Pacotes LTS:**
   - Rode `dotnet list backend/EasyFrete.Api/EasyFrete.Api.csproj package --outdated` e `bun outdated` (na pasta `frontend/`) pelo terminal para identificar pacotes obsoletos ou com vulnerabilidades conhecidas.
   - Confirme que não existem arquivos `package-lock.json`, `yarn.lock`, `tailwind.config.js` ou referências a `Newtonsoft.Json`.

Ao final, apresente o plano de correção e aguarde minha aprovação antes de aplicar os diffs.
