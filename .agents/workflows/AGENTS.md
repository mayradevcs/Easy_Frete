# Contrato de Arquitetura, Segurança e Qualidade — Easy Frete

Este documento define as regras inegociáveis deste repositório. Nenhuma tarefa pode ser considerada concluída se violar qualquer item abaixo.

---

## 1. Stack Oficial e Política Strict-LTS / Zero Legado

- **Back-end:** C# / .NET 10 (LTS) com **Minimal APIs** (organizadas via Extension Methods retornando `void`, nunca Controllers), Entity Framework Core, SQLite e NUnit (`backend/EasyFrete.Api.Tests`).
- **Front-end:** React, TypeScript (`strict: true`), Tailwind CSS v4, Vite e **Bun** (`bun.lock`, `bun install`, `bun run build`, `bun x oxlint`).
- **Proibição de Ferramentas Legadas:**
  - **Nunca** use `npm`, `yarn` ou `pnpm`, nem gere `package-lock.json` ou `yarn.lock`.
  - **Nunca** instale `Newtonsoft.Json` (use exclusivamente `System.Text.Json`), `AutoMapper` (faça mapeamento explícito via métodos de extensão/DTOs) ou bibliotecas obsoletas/sem manutenção.
  - No Tailwind CSS v4, **não** crie `tailwind.config.js` ou `postcss.config.js` legados; use configuração CSS-first (`@import "tailwindcss";` e `@theme`).
  - No C#/.NET 10, use recursos modernos da plataforma (`Guid.CreateVersion7()`, `DateTimeOffset.UtcNow`, `TypedResults` nas Minimal APIs, Primary Constructors quando fizer sentido).
  - Antes de adicionar qualquer dependência nova (`dotnet add package` ou `bun add`), verifique a compatibilidade com .NET 10 / React atual e priorize pacotes oficiais ou estáveis amplamente mantidos.

---

## 2. Invariantes de Banco de Dados, Migrations e Contratos de API

- **Chave Primária de `Usuario`:** Sempre `Guid` gerado via `Guid.CreateVersion7()`. **Nunca** reverta para `int` ou `Guid.NewGuid()`.
- **Migrations EF Core:**
  - Todas as migrations e o `AppDbContextModelSnapshot.cs` ficam **exclusivamente** em `backend/EasyFrete.Api/Data/Migrations` (sempre execute com `-o Data/Migrations`).
  - **Nunca** altere ou apague arquivos de migrations já existentes no repositório; qualquer mudança de schema exige uma nova migration incremental.
  - **Nunca** use `Database.EnsureCreated()` em código de aplicação; use `Database.MigrateAsync()` controlado na inicialização.
- **Performance e Integridade SQLite:**
  - Queries de leitura (`GET`) devem usar `.AsNoTracking()`.
  - Garanta `Foreign Keys = ON` e modo `WAL` habilitados na conexão SQLite.
- **Proteção de Contratos Externos (Google Apps Script):**
  - Endpoints consumidos via `X-Api-Key` (ingestão de tarifas Magalu, Amazon, regras de cubagem e SKUs) são contratos externos críticos. **Nunca** renomeie ou remova campos JSON desses payloads sem atualizar explicitamente os DTOs, testes de contrato e avisar sobre o impacto nos scripts `.gs`.
- **Zero Dados Dinâmicos Hardcoded:**
  - **Nunca** insira tabelas de preços, faixas de CEP, tarifas de marketplaces ou medidas de SKUs fixas no código-fonte. Tudo deve ser persistido e lido dinamicamente do SQLite.

---

## 3. Segurança Ativa e Prevenção de Hardcoded

- **Zero Segredos e Zero Magic Values:**
  - **Nunca** coloque senhas, chaves JWT, `X-Api-Key`, connection strings de produção ou arquivos `.db` em código-fonte, `HasData()`, Dockerfiles ou imagens Docker. Tudo deve vir de variáveis de ambiente tipadas via `ApiSettings` (com validação _Fail-Fast_ no startup se alguma variável obrigatória estiver ausente).
  - **Nunca** espalhe _magic strings_ ou _magic numbers_ (nomes de Roles, status `"Pendente"/"Aprovado"/"Rejeitado"`, URLs internas, headers customizados) pelo código; centralize em constantes ou `enums`.
- **Blindagem de Endpoints (OWASP API Top 10):**
  - **Anti-Mass Assignment:** Nunca receba entidades do EF Core (`Usuario`, etc.) diretamente como parâmetro nos endpoints `MapPost`/`MapPut`. Use sempre DTOs específicos de entrada (`Request`) e saída (`Response`).
  - **Anti-IDOR / Controle de Acesso:** Todo endpoint autenticado deve validar explicitamente se o `UsuarioId` extraído do token JWT tem permissão para acessar/alterar o recurso solicitado (ou se possui Role administrativa).
  - **Autenticação e RBAC:** JWT (HMAC-SHA256) com `RoleClaimType = ClaimTypes.Role`, `PasswordHasher<Usuario>` e bloqueio de login/uso para contas com status diferente de `"Aprovado"`.
  - **Sanitização de Erros:** Nunca exponha `Exception.Message` ou stack traces completos nas respostas HTTP de produção; use `ProblemDetails` padronizado.
  - **Arquitetura Stateless e Cookies Seguros (Proibido `localStorage` e User State):**
  - **Zero User State no Servidor:** O back-end deve ser 100% _stateless_. **Nunca** armazene estado de sessão de usuário em memória (`ISession`, dicionários estáticos ou cache em RAM do container), garantindo que reinicializações do container na VPS não quebrem sessões ativas.
  - **Cookies `HttpOnly` Obrigatórios:** **Nunca** retorne o JWT no corpo JSON para o front-end salvar em `localStorage` ou `sessionStorage`. O back-end deve gravar o token diretamente via `Response.Cookies.Append` com as flags `HttpOnly = true`, `Secure = true` (HTTPS obrigatório atrás da Cloudflare), `SameSite = SameSiteMode.Lax` (ou `Strict`) e `Path = "/"`.
  - **CORS Compatível com Cookies:** No `Program.cs` e no `nginx_master`, configure CORS com origem explícita (`https://easyfrete.mayradev.me` em produção e `http://localhost:5173` em dev) e `.AllowCredentials()`. **Nunca** use `AllowAnyOrigin()` junto com cookies. No front-end (`fetch`), envie sempre `credentials: 'include'`.
  - **Expiração Curta de JWT (TTL Estrito):** O Access Token JWT deve ter vida curta: **mínimo de 15 minutos e máximo de 60 minutos** (`Expires = DateTime.UtcNow.AddMinutes(30)`). **Nunca** gere tokens JWT com expiração em dias ou semanas.
  - **Refresh Token com Rotação no SQLite:** Para manter o usuário logado sem comprometer a segurança, implemente Refresh Token opaco (gerado com `RandomNumberGenerator.GetBytes(64)`), armazenado como hash no SQLite, enviado em um cookie `HttpOnly` separado (`Path = "/api/auth/refresh"`), com rotação a cada uso e revogação imediata caso o usuário tenha o status alterado para `"Rejeitado"` ou troque a senha.

---

## 4. Topologia de Infraestrutura (Local vs. Produção Oracle VPS)

- **Ambiente Local:** `compose.dev.yml` (porta `5000` para API, `5173` para Vite). **Nunca** altere `compose.dev.yml` ao configurar ou ajustar produção.
- **Produção (`https://easyfrete.mayradev.me`):**
  - Atrás da Cloudflare (Proxy / Nuvem Laranja) e do proxy reverso existente `nginx_master` na rede Docker externa `main_network` (`172.18.0.0/16`).
  - Containers de produção (`easyfrete-api` e `easyfrete-web`) **nunca** publicam `ports:` no host; comunicam-se apenas via `main_network` na porta interna `8080`.
  - O container .NET roda como usuário não-root `app` (UID `1654`), com volume persistente `./data:/app/data`.

---

## 5. Definition of Done (Portão de Saída Obrigatório)

Antes de encerrar qualquer tarefa ou declarar conclusão, o agente **deve** executar e validar:

1. **Cobertura de Testes (NUnit):** Toda nova regra de negócio, cálculo de frete, migration ou endpoint criado/alterado no back-end exige testes unitários ou de integração correspondentes em `backend/EasyFrete.Api.Tests` cobrindo o caminho feliz, casos de borda e tentativas de acesso não autorizado (`401`/`403`).
2. **Suíte Back-end:** Rodar `dotnet test` dentro de `backend/` e garantir 100% de aprovação sem warnings críticos de compilação.
3. **Qualidade Front-end:** Se houver alteração em `frontend/`, rodar `bun x oxlint` e `bun run build` para garantir tipagem estrita e bundle sem erros.
4. **Auditoria Rápida de Diff:** Revisar os arquivos modificados (`git diff`) antes de concluir para confirmar ausência de segredos hardcoded, `console.log` esquecidos ou alterações acidentais em `compose.dev.yml`.
