import { afterEach, beforeEach, describe, expect, mock, test } from "bun:test";
import { createApiClient } from "../src/services/api";
import {
  clearAccessToken,
  getAccessToken,
  purgeLegacyTokenStorage,
  setAccessToken,
} from "../src/services/tokenStore";

type Call = { url: string; init: RequestInit };

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });

const usuario = {
  id: "u1",
  nome: "Admin",
  email: "admin@easyfrete.test",
  role: "Master",
  status: "Aprovado",
};

const authHeader = (call: Call) =>
  (call.init.headers as Record<string, string> | undefined)?.Authorization;

let calls: Call[] = [];
const originalFetch = globalThis.fetch;

const installFetch = (
  handler: (url: string, init: RequestInit) => Promise<Response> | Response,
) => {
  globalThis.fetch = mock(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const reqInit = init ?? {};
    calls.push({ url, init: reqInit });
    return handler(url, reqInit);
  }) as unknown as typeof fetch;
};

beforeEach(() => {
  calls = [];
  clearAccessToken();
});

afterEach(() => {
  globalThis.fetch = originalFetch;
  clearAccessToken();
});

describe("access token em memória", () => {
  test("login guarda o token só em memória e o envia como Bearer", async () => {
    installFetch((url) => {
      if (url.endsWith("/auth/login")) {
        return json(200, { usuario, accessToken: "jwt-login" });
      }
      return json(200, { ok: true });
    });

    const api = createApiClient(() => {});
    const result = await api.authLogin("admin@easyfrete.test", "x");
    expect(result.ok).toBe(true);
    expect(getAccessToken()).toBe("jwt-login");

    await api.getConfigMagalu();
    const last = calls.at(-1)!;
    expect(authHeader(last)).toBe("Bearer jwt-login");
    expect(last.init.credentials).toBe("include");
  });

  test("token não é exposto globalmente", () => {
    setAccessToken("segredo");
    const g = globalThis as Record<string, unknown>;
    expect(Object.values(g).includes("segredo")).toBe(false);
    expect(g.accessToken).toBeUndefined();
  });

  test("logout limpa o token da memória", async () => {
    setAccessToken("jwt");
    installFetch(() => json(200, { message: "ok" }));
    const api = createApiClient(() => {});
    await api.authLogout();
    expect(getAccessToken()).toBeNull();
    const logoutCall = calls.at(-1)!;
    expect(logoutCall.url).toEndWith("/auth/logout");
    expect(logoutCall.init.credentials).toBe("include");
  });
});

describe("renovação silenciosa", () => {
  test("401 dispara refresh e refaz a requisição original com o novo token", async () => {
    setAccessToken("expirado");
    installFetch((url, init) => {
      if (url.endsWith("/auth/refresh")) {
        return json(200, { usuario, accessToken: "novo" });
      }
      const auth = (init.headers as Record<string, string>).Authorization;
      return auth === "Bearer novo" ? json(200, { itens: [] }) : json(401, {});
    });

    const onUnauthorized = mock(() => {});
    const api = createApiClient(onUnauthorized);
    const result = await api.listNotificacoes();

    expect(result.ok).toBe(true);
    expect(getAccessToken()).toBe("novo");
    expect(onUnauthorized).not.toHaveBeenCalled();
    expect(calls.map((c) => c.url.split("/api/v1")[1])).toEqual([
      "/admin/notificacoes",
      "/auth/refresh",
      "/admin/notificacoes",
    ]);
    const refreshCall = calls[1];
    expect(refreshCall.init.credentials).toBe("include");
    expect(refreshCall.init.method).toBe("POST");
  });

  test("várias requisições 401 simultâneas fazem um único refresh (fila)", async () => {
    setAccessToken("expirado");
    let resolveRefresh!: (r: Response) => void;
    installFetch((url, init) => {
      if (url.endsWith("/auth/refresh")) {
        return new Promise<Response>((resolve) => {
          resolveRefresh = resolve;
        });
      }
      const auth = (init.headers as Record<string, string>).Authorization;
      return auth === "Bearer novo" ? json(200, {}) : json(401, {});
    });

    const api = createApiClient(() => {});
    const pending = Promise.all([
      api.getConfigMagalu(),
      api.getConfigAmazon(),
      api.listNotificacoes(),
      api.listAdminUsuarios(),
    ]);

    // aguarda as 4 requisições receberem 401 e entrarem na fila
    for (let i = 0; i < 20 && !resolveRefresh; i++) {
      await new Promise((r) => setTimeout(r, 0));
    }
    await new Promise((r) => setTimeout(r, 10));
    resolveRefresh(json(200, { usuario, accessToken: "novo" }));

    const results = await pending;
    expect(results.every((r) => r.ok)).toBe(true);
    expect(calls.filter((c) => c.url.endsWith("/auth/refresh")).length).toBe(1);
  });

  test("refresh falho encerra a sessão local e limpa o token", async () => {
    setAccessToken("expirado");
    installFetch((url) =>
      url.endsWith("/auth/refresh") ? json(401, {}) : json(401, {}),
    );

    const onUnauthorized = mock(() => {});
    const api = createApiClient(onUnauthorized);
    const result = await api.getConfigMagalu();

    expect(result.ok).toBe(false);
    expect(result.ok === false && result.unauthorized).toBe(true);
    expect(onUnauthorized).toHaveBeenCalledTimes(1);
    expect(getAccessToken()).toBeNull();
    // não tenta refazer a requisição nem repetir o refresh
    expect(calls.length).toBe(2);
  });

  test("restauração no F5 usa o refresh e devolve o usuário", async () => {
    installFetch(() => json(200, { usuario, accessToken: "restaurado" }));
    const api = createApiClient(() => {});

    // StrictMode monta o efeito duas vezes: deve haver um único refresh
    const [a, b] = await Promise.all([
      api.authRestoreSession(),
      api.authRestoreSession(),
    ]);
    expect(a.ok && a.data.usuario?.id).toBe("u1");
    expect(b.ok).toBe(true);
    expect(getAccessToken()).toBe("restaurado");
    expect(calls.length).toBe(1);
    expect(calls[0].url).toEndWith("/auth/refresh");
  });

  test("restauração sem sessão retorna não autorizado", async () => {
    installFetch(() => json(401, { error: "Sessão expirada." }));
    const api = createApiClient(() => {});
    const result = await api.authRestoreSession();
    expect(result.ok).toBe(false);
    expect(getAccessToken()).toBeNull();
  });

  test("401 tardio após outro request já ter renovado o token refaz direto sem novo refresh", async () => {
    setAccessToken("antigo");
    let gateResolve!: () => void;
    const gate = new Promise<void>((resolve) => {
      gateResolve = resolve;
    });

    installFetch(async (url, init) => {
      if (url.endsWith("/auth/refresh")) {
        return json(200, { usuario, accessToken: "novo" });
      }
      const auth = (init.headers as Record<string, string>).Authorization;
      if (url.endsWith("/tarifas/amazon/config") && auth === "Bearer antigo") {
        // Simula requisição que demorou e só recebeu 401 depois do refresh de outra requisição
        await gate;
        return json(401, {});
      }
      return auth === "Bearer novo" ? json(200, { ok: true }) : json(401, {});
    });

    const api = createApiClient(() => {});
    const lateCall = api.getConfigAmazon();
    const firstCall = await api.getConfigMagalu();
    expect(firstCall.ok).toBe(true);
    expect(getAccessToken()).toBe("novo");

    gateResolve();
    const lateResult = await lateCall;
    expect(lateResult.ok).toBe(true);
    expect(calls.filter((c) => c.url.endsWith("/auth/refresh")).length).toBe(1);
  });

  test("logout durante refresh em andamento impede que o token antigo volte para a memória", async () => {
    setAccessToken("expirado");
    let resolveRefresh!: (r: Response) => void;
    installFetch((url) => {
      if (url.endsWith("/auth/refresh")) {
        return new Promise<Response>((resolve) => {
          resolveRefresh = resolve;
        });
      }
      if (url.endsWith("/auth/logout")) {
        return json(200, { message: "ok" });
      }
      return json(401, {});
    });

    const api = createApiClient(() => {});
    const pendingCall = api.getConfigMagalu();

    for (let i = 0; i < 20 && !resolveRefresh; i++) {
      await new Promise((r) => setTimeout(r, 0));
    }

    await api.authLogout();
    expect(getAccessToken()).toBeNull();

    resolveRefresh(json(200, { usuario, accessToken: "zumbi" }));
    const res = await pendingCall;
    expect(res.ok).toBe(false);
    expect(getAccessToken()).toBeNull();
  });

  test("erro de rede no refresh retorna status 0 e não aciona onUnauthorized", async () => {
    setAccessToken("expirado");
    installFetch((url) => {
      if (url.endsWith("/auth/refresh")) {
        return Promise.reject(new Error("network down"));
      }
      return json(401, {});
    });

    const onUnauthorized = mock(() => {});
    const api = createApiClient(onUnauthorized);
    const result = await api.getConfigMagalu();

    expect(result.ok).toBe(false);
    expect(result.status).toBe(0);
    expect(onUnauthorized).not.toHaveBeenCalled();
    expect(getAccessToken()).toBe("expirado");
  });

  test("login falho não grava token em memória", async () => {
    installFetch(() => json(401, { error: "Credenciais inválidas." }));
    const api = createApiClient(() => {});
    const result = await api.authLogin("admin@easyfrete.test", "errada");

    expect(result.ok).toBe(false);
    expect(getAccessToken()).toBeNull();
  });
});

describe("limpeza defensiva de storage", () => {
  test("remove chaves antigas de localStorage e sessionStorage", () => {
    const makeStorage = () => {
      const data = new Map<string, string>();
      return {
        data,
        getItem: (k: string) => data.get(k) ?? null,
        setItem: (k: string, v: string) => void data.set(k, v),
        removeItem: (k: string) => void data.delete(k),
      };
    };
    const local = makeStorage();
    const session = makeStorage();
    local.setItem("ef_jwt", "old");
    local.setItem("ef_user", "{}");
    local.setItem("outra", "mantida");
    session.setItem("ef_jwt", "old");

    const g = globalThis as Record<string, unknown>;
    const previousWindow = g.window;
    g.window = { localStorage: local, sessionStorage: session };
    try {
      purgeLegacyTokenStorage();
    } finally {
      g.window = previousWindow;
    }

    expect(local.getItem("ef_jwt")).toBeNull();
    expect(local.getItem("ef_user")).toBeNull();
    expect(local.getItem("outra")).toBe("mantida");
    expect(session.getItem("ef_jwt")).toBeNull();
  });

  test("não quebra quando o storage está indisponível", () => {
    const g = globalThis as Record<string, unknown>;
    const previousWindow = g.window;
    g.window = {
      get localStorage(): Storage {
        throw new Error("blocked");
      },
      get sessionStorage(): Storage {
        throw new Error("blocked");
      },
    };
    try {
      expect(() => purgeLegacyTokenStorage()).not.toThrow();
    } finally {
      g.window = previousWindow;
    }
  });
});
