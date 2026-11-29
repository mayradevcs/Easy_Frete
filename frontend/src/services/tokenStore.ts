// Armazenamento do Access Token exclusivamente em memória RAM.
// A variável é privada a este módulo (não exportada, não exposta em window/globalThis)
// e nunca é gravada em localStorage/sessionStorage. Um reload (F5) a descarta; a sessão
// é então restaurada silenciosamente via Refresh Token (cookie HttpOnly).

let accessToken: string | null = null;

export const getAccessToken = (): string | null => accessToken;

export const setAccessToken = (token: string | null): void => {
  accessToken = typeof token === "string" && token.trim() ? token : null;
};

export const clearAccessToken = (): void => {
  accessToken = null;
};

// Chaves usadas por versões antigas do front-end para guardar JWT/perfil no navegador.
const LEGACY_STORAGE_KEYS = ["ef_jwt", "ef_user"] as const;

// Limpeza defensiva: remove resquícios de tokens/perfis persistidos por versões anteriores.
export const purgeLegacyTokenStorage = (): void => {
  for (const storage of [
    () => window.localStorage,
    () => window.sessionStorage,
  ]) {
    try {
      const target = storage();
      for (const key of LEGACY_STORAGE_KEYS) {
        target.removeItem(key);
      }
    } catch {
      // Storage indisponível (modo privado/bloqueado): nada a limpar.
    }
  }
};
