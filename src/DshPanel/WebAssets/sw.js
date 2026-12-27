// Service worker телефонного пульта (t22; DEF-303 — офлайн-ядро).
// Кэшируется ТОЛЬКО статика сборки и оболочка приложения `/` (она нужна для холодного старта без
// сети). `/api/*` — живые личные данные: НЕ кэшируется и не перехватывается. Фото/вложения не
// кэшируются. Офлайн = READ-ONLY: Background Sync и офлайн-отправок здесь НЕТ (вердикт DEF-303).
//
// Список PRECACHE и имя кэша подставляет сборка (`vite.config.ts`): имена ассетов содержат хеш,
// поэтому новый выпуск получает новый кэш, а activate убирает старый.
//
// Навигация (DEF-309, часть 2): CACHE-FIRST. Кэшированная оболочка `/` отдаётся СРАЗУ, сеть
// обновляет её в фоне (revalidate); нет оболочки — сеть, затем offline-страница (DEF-258).
// Оболочка `/` НЕ входит в PRECACHE (её нет на диске: её собирает калитка с boot), манифест
// остаётся вне PRECACHE (DEF-269/283), `/api/*` не кэшируется и не перехватывается.

const CACHE = "dsh-phone-774b664851c4b4bd";
const PRECACHE = ["/assets/icon-192.png","/assets/icon-512.png","/assets/icon-maskable-512.png","/assets/main-DlAkGI8T.js","/assets/main-Dvcliljl.css","/assets/offline.css","/assets/offline.html","/assets/offline.js"];
const OFFLINE = "/assets/offline.html";
/** Ключ оболочки: один и тот же для `/`, `/?session=…`, `/?new=1` — boot даёт калитка. */
const SHELL = "/";

async function cachedShell() {
  const cache = await caches.open(CACHE);
  return (await cache.match(SHELL)) || null;
}

async function offlineFallback() {
  const cache = await caches.open(CACHE);
  return (await cache.match(OFFLINE)) || Response.error();
}

/** Запомнить оболочку: только 200 и только html; ошибки кэша не ломают уже обслуженную навигацию. */
async function rememberShell(response) {
  if (!response.ok) return;
  const type = response.headers.get("content-type") || "";
  if (!type.toLowerCase().includes("text/html")) return;
  try {
    const copy = response.clone();
    const cache = await caches.open(CACHE);
    await cache.put(SHELL, copy);
  } catch {
    // Квота/приватный режим: навигация уже отдана сетью, кэш оболочки — не критичная запись.
  }
}

self.addEventListener("install", (event) => {
  event.waitUntil(
    caches
      .open(CACHE)
      .then((cache) => cache.addAll(PRECACHE).then(() => cache.add(OFFLINE)))
      .then(() => self.skipWaiting()),
  );
});

// DEF-309: страница просит обновить прекэш при online/visibilitychange; ошибки не ломают экран.
self.addEventListener("message", (event) => {
  if (event.data === null || event.data.type !== "dsh-precache") return;
  event.waitUntil(
    caches
      .open(CACHE)
      .then((cache) => cache.addAll(PRECACHE).then(() => cache.add(OFFLINE)))
      .catch(() => undefined),
  );
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    (async () => {
      const cache = await caches.open(CACHE);
      const keys = await caches.keys();
      // Новый выпуск получает новое имя кэша. Если оболочку уже кэшировали под прошлым именем,
      // переносим её в новый кэш: иначе холодный старт офлайн сразу после обновления упал бы в
      // offline.html до следующей успешной навигации.
      if ((await cache.match(SHELL)) === undefined) {
        for (const key of keys) {
          if (key === CACHE) continue;
          const old = await caches.open(key);
          const shell = await old.match(SHELL);
          if (shell !== undefined) {
            await cache.put(SHELL, shell);
            break;
          }
        }
      }
      await Promise.all(keys.filter((key) => key !== CACHE).map((key) => caches.delete(key)));
      await self.clients.claim();
    })(),
  );
});

self.addEventListener("fetch", (event) => {
  const request = event.request;
  if (request.method !== "GET") return;

  const url = new URL(request.url);
  if (url.origin !== self.location.origin) return;

  // API не кэшируем и не перехватываем: живые личные данные.
  if (url.pathname.startsWith("/api/")) return;

  // Навигация. ДО раннего return «/»: иначе «/» без сети даёт ERR_CONNECTION_REFUSED (DEF-258).
  if (request.mode === "navigate") {
    // Приложение живёт только на корне `/` (с любым `?query`). Прочие пути — offline-страница:
    // неизвестный путь онлайн — 404 калитки, и подменять его приложением нельзя.
    if (url.pathname === "/") {
      event.respondWith(navigate(request, event));
    } else {
      event.respondWith(fetch(request).catch(offlineFallback));
    }
    return;
  }

  // Оболочку `/` (не-навигационный GET) не перехватываем.
  if (url.pathname === "/") return;

  if (url.pathname.startsWith("/assets/")) {
    event.respondWith(caches.match(request).then((cached) => cached || fetch(request)));
  }
});

/**
 * Навигация на приложение (DEF-309, часть 2): CACHE-FIRST — кэшированная оболочка отдаётся СРАЗУ,
 * сеть обновляет её в фоне (revalidate). Cache-first не значит «залипнуть»: оболочка калитки
 * no-store, а фоновая перепроверка кладёт свежую копию. Нет оболочки — сеть, затем offline.html.
 */
async function revalidateShell(request) {
  try {
    const response = await fetch(request, { cache: "no-store" });
    await rememberShell(response);
  } catch {
    // Сети нет — уже отданный кэш и есть ответ; остальное скажет значок связи.
  }
}

async function navigate(request, event) {
  const cached = await cachedShell();
  if (cached !== null) {
    if (!(self.navigator && self.navigator.onLine === false)) {
      event.waitUntil(revalidateShell(request));
    }
    return cached;
  }
  if (self.navigator && self.navigator.onLine === false) return offlineFallback();
  try {
    const response = await fetch(request);
    if (!response.ok) return offlineFallback();
    await rememberShell(response);
    return response;
  } catch {
    return offlineFallback();
  }
}
