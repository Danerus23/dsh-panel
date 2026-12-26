import { expect, test, type Page } from "@playwright/test";

// DEF-303 (вердикт владельца «офлайн обязан жить», приоритет):
//   1) SW navigation-fallback отдаёт КЭШ ОБОЛОЧКИ (не ERR_FAILED и не offline.html, когда оболочка уже
//      кэширована) — холодный старт офлайн без долгого splash;
//   2) прекэш ассетов сборки в кэше SW;
//   3) снапшоты сессий read-only: накоплены онлайн, офлайн показывают ленту/список, не переписываются;
//   4) красный значок связи СРАЗУ при offline;
//   5) офлайн-баннер ПОД шапкой, не поверх неё (и строка обрыва в шапке не накрывает значок);
//   6) «назад» офлайн грузит кэшированный список;
//   7) офлайн = READ-ONLY: офлайн-отправок и Background Sync НЕТ.
// Security (для max-аудита): в кэше SW и снапшотах нет секретов/токенов/ключей; /api/* не
// кэшируется и не перехватывается; scope SW — корень приложения; манифест в PRECACHE не входит.

type ScenarioRequest = {
  post: (url: string, options: { data: Record<string, unknown> }) => Promise<unknown>;
};

async function scenario(request: ScenarioRequest): Promise<void> {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "ok",
    },
  });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

/** Список онлайн + SW активен и контролирует страницу + одна навигация через SW (оболочка в кэше). */
async function onlineListWithSw(page: Page): Promise<void> {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await page.evaluate(async () => {
    await navigator.serviceWorker.ready;
  });
  if (await page.evaluate(() => navigator.serviceWorker.controller === null)) {
    await page.reload();
    await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  }
  // Навигация уже под контролем SW: сеть отдаёт оболочку, SW кладёт её копию в кэш.
  await page.reload();
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
}

async function cacheInfo(page: Page): Promise<{
  names: string[];
  entries: Array<{ cache: string; origin: string; path: string; method: string }>;
}> {
  return page.evaluate(async () => {
    const names = await caches.keys();
    const entries: Array<{ cache: string; origin: string; path: string; method: string }> = [];
    for (const name of names) {
      const cache = await caches.open(name);
      for (const request of await cache.keys()) {
        const url = new URL(request.url);
        entries.push({
          cache: name,
          origin: url.origin,
          path: url.pathname + url.search,
          method: request.method,
        });
      }
    }
    return { names, entries };
  });
}

async function cachedShellText(page: Page): Promise<string | null> {
  return page.evaluate(async () => {
    for (const name of await caches.keys()) {
      const cache = await caches.open(name);
      const response = await cache.match("/");
      if (response !== undefined) return response.text();
    }
    return null;
  });
}

test("DEF-303: офлайн-холодный старт — кэш оболочки и список, не offline.html/ERR_FAILED", async ({
  page,
  context,
}) => {
  await onlineListWithSw(page);
  expect(await cachedShellText(page), "оболочка `/` в кэше SW").not.toBeNull();

  await context.setOffline(true);
  const started = Date.now();
  await page.goto("/", { waitUntil: "domcontentloaded" });
  await expect(page.locator(".dp-row.chat").first(), "список из офлайн-кэша").toBeVisible({
    timeout: 3000,
  });
  const elapsed = Date.now() - started;

  expect(elapsed, "холодный старт офлайн без долгого splash").toBeLessThan(3000);
  expect(new URL(page.url()).pathname, "адрес остался приложением").toBe("/");
  await expect(page.locator("[data-offline-title]"), "не offline.html").toHaveCount(0);
  await expect(page.locator("button.conn"), "красный значок офлайна").toHaveClass(/conn--off/);
  await context.setOffline(false);
});

test("DEF-303: прекэш ассетов — все файлы сборки в кэше SW, манифест не закреплён", async ({
  page,
  request,
}) => {
  const sw = await (await request.get("/sw.js")).text();
  const list = /const PRECACHE = (\[[^\]]*\]);/u.exec(sw)?.[1] ?? "[]";
  const precache = JSON.parse(list) as string[];
  const html = await (await request.get("/")).text();
  const js = /src="([^"]*\/assets\/main-[^"]+\.js)"/u.exec(html)?.[1];
  const css = /href="([^"]*\/assets\/main-[^"]+\.css)"/u.exec(html)?.[1];

  expect(js, "хэшированный скрипт в оболочке").toBeTruthy();
  expect(css, "хэшированный стиль в оболочке").toBeTruthy();
  expect(precache, "скрипт сборки в прекэше").toContain(js);
  expect(precache, "стиль сборки в прекэше").toContain(css);
  expect(precache, "офлайн-страница в прекэше").toContain("/assets/offline.html");
  expect(
    precache.some((path) => path.endsWith(".webmanifest")),
    "манифест NO-STORE не в прекэше",
  ).toBe(false);
  expect(
    precache.some((path) => path.startsWith("/api/")),
    "API не в прекэше",
  ).toBe(false);

  await onlineListWithSw(page);
  const info = await cacheInfo(page);
  const paths = info.entries.map((entry) => entry.path);
  for (const path of precache) expect(paths, `${path}: в кэше SW`).toContain(path);
  expect(paths, "оболочка `/` в кэше SW").toContain("/");
});

test("DEF-303: снапшоты сессий read-only — накоплены онлайн, офлайн показывают ленту, не переписываются", async ({
  page,
  context,
  request,
}) => {
  await onlineListWithSw(page);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await page.waitForTimeout(300);

  const before = await page.evaluate(() => ({
    list: localStorage.getItem("dsh.phone.cache.list"),
    session: localStorage.getItem("dsh.phone.cache.session.session-live"),
  }));
  expect(before.list, "список накоплен онлайн").toBeTruthy();
  expect(before.session, "лента сессии накоплена онлайн").toBeTruthy();

  const writes: string[] = [];
  page.on("request", (request) => {
    if (request.method() !== "GET" && request.url().startsWith("http://127.0.0.1")) {
      writes.push(`${request.method()} ${request.url()}`);
    }
  });

  await context.setOffline(true);
  // Офлайн-перезагрузка: оболочка из кэша SW, лента — из снапшота, а не из сети.
  await page.reload({ waitUntil: "domcontentloaded" });
  await expect(page.locator(".dp-feed li").first(), "лента из офлайн-снапшота").toBeVisible({
    timeout: 3000,
  });
  await expect(page.locator("button.conn"), "значок офлайна вместо полосы").toHaveClass(
    /conn--off/,
  );
  await expect(page.locator(".dp-offline-bar")).toHaveCount(0);

  const composer = await page.evaluate(() => {
    const stop = document.querySelector<HTMLButtonElement>(".dp-composer-stop-button");
    const send = document.querySelector<HTMLButtonElement>(".dp-composer-send");
    const field = document.querySelector<HTMLTextAreaElement>(".dp-composer textarea");
    const box = (node: HTMLButtonElement | null) => {
      if (node === null) return null;
      const r = node.getBoundingClientRect();
      return { w: Math.round(r.width), h: Math.round(r.height) };
    };
    return {
      htmlOffline: document.documentElement.classList.contains("dp-is-offline"),
      organs: [stop, send].filter((node): node is HTMLButtonElement => node !== null).length,
      stopDisabled: stop?.disabled ?? null,
      stopBox: box(stop),
      sendBox: box(send),
      sendDisabledEmpty: send?.disabled ?? null,
      fieldPointer: field === null ? null : getComputedStyle(field).pointerEvents,
    };
  });
  // DEF-310 (вердикт №2): в композере ОБЕ кнопки всегда — стоп и отправка (44×44). DEF-309/310:
  // старого класса офлайна на html нет; офлайн стоп погашен НАТИВНЫМ disabled, а ввод и отправка
  // активны — задача встаёт в ЛОКАЛЬНУЮ очередь (A2), не в сеть.
  expect(composer.htmlOffline, "старого класса офлайна на html нет").toBe(false);
  expect(composer.organs, "в композере обе кнопки — стоп и отправка").toBe(2);
  expect(composer.stopBox, "стоп — цель 44×44").toEqual({ w: 44, h: 44 });
  expect(composer.sendBox, "отправка — цель 44×44").toEqual({ w: 44, h: 44 });
  expect(composer.stopDisabled, "офлайн стоп погашен (нативный disabled)").toBe(true);
  expect(composer.sendDisabledEmpty, "пустое поле — отправка погашена").toBe(true);
  expect(composer.fieldPointer, "ввод офлайн не блокируется").not.toBe("none");

  // Офлайн-отправка не уходит в сеть: её отсекает не CSS, а путь задачи — локальная очередь A2.
  // Дополнительно стережём сам fetch (офлайн-сеть может погасить запрос до события `request`).
  await page.evaluate(() => {
    const w = window as unknown as { fetch: typeof fetch; __wr1Writes: string[] };
    w.__wr1Writes = [];
    const original = w.fetch.bind(window);
    w.fetch = ((input: RequestInfo | URL, init?: RequestInit) => {
      const method = (
        init?.method ?? (input instanceof Request ? input.method : "GET")
      ).toUpperCase();
      if (method !== "GET" && method !== "HEAD") {
        w.__wr1Writes.push(`${method} ${input instanceof Request ? input.url : String(input)}`);
      }
      return original(input, init);
    }) as typeof fetch;
  });
  const field = page.locator(".dp-composer textarea");
  await field.fill("офлайн-отправка не должна уйти");
  const sendButton = page.locator(".dp-composer-send");
  await expect(sendButton, "с текстом отправка активна и офлайн").toBeEnabled();
  await sendButton.click();
  await expect
    .poll(
      () =>
        page.evaluate(() => {
          const raw = localStorage.getItem("dsh.phone.offlineQueue");
          if (raw === null) return "";
          const parsed = JSON.parse(raw) as { items?: Array<{ text?: string }> };
          return (parsed.items ?? []).map((item) => item.text ?? "").join("|");
        }),
      { message: "офлайн-задача встала в локальную очередь" },
    )
    .toContain("офлайн-отправка не должна уйти");
  expect(await field.inputValue(), "поле очищено после постановки в локальную очередь").toBe("");

  // Погашенный стоп офлайн не исполняется даже программным кликом.
  await page.evaluate(() => {
    document.querySelector<HTMLButtonElement>(".dp-composer-stop-button")?.click();
  });
  await page.waitForTimeout(400);
  const stats = (await (await request.get("/__mock/s3")).json()) as { stopCalls: number };
  expect(stats.stopCalls, "стоп офлайн не исполняется").toBe(0);
  const attemptedWrites = await page.evaluate(
    () => (window as unknown as { __wr1Writes?: string[] }).__wr1Writes ?? [],
  );
  expect(attemptedWrites, "API-сторож: не-GET офлайн не начат").toEqual([]);

  await page.waitForTimeout(700);
  const after = await page.evaluate(() => ({
    list: localStorage.getItem("dsh.phone.cache.list"),
    session: localStorage.getItem("dsh.phone.cache.session.session-live"),
  }));
  expect(after, "снапшоты не переписаны офлайн-просмотром/локальной очередью").toEqual(before);
  expect(writes, "офлайн-отправок нет: ни одного POST/PUT/DELETE").toEqual([]);
});

test("DEF-309: красный значок связи СРАЗУ при offline; плашек/кнопок связи нет; живой обрыв — без строки в шапке", async ({
  page,
  context,
  request,
}) => {
  await onlineListWithSw(page);

  const started = Date.now();
  await context.setOffline(true);
  await expect(page.locator("button.conn")).toHaveClass(/conn--off/, { timeout: 1000 });
  expect(Date.now() - started, "красный значок — сразу, без задержки").toBeLessThan(600);

  const shape = await page.evaluate(() => {
    const conn = document.querySelector("button.conn") as HTMLElement;
    const probe = document.createElement("span");
    probe.style.color = "var(--dp-danger)";
    document.body.append(probe);
    const danger = getComputedStyle(probe).color;
    probe.remove();
    const box = conn.getBoundingClientRect();
    const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
    const retries = [...document.querySelectorAll("button")].filter((button) =>
      /Повторить|Переподключиться/u.test(button.textContent ?? ""),
    ).length;
    return {
      color: getComputedStyle(conn).color,
      danger,
      label: conn.getAttribute("aria-label"),
      hitIsConn: hit === conn || (hit?.closest("button.conn") ?? null) === conn,
      bars: document.querySelectorAll(".dp-offline-bar").length,
      retries,
    };
  });
  expect(shape.color, "цвет значка = --dp-danger (красный)").toBe(shape.danger);
  expect(shape.label, "доступное имя офлайна").toBe("Нет сети");
  expect(shape.hitIsConn, "значок не накрыт").toBe(true);
  expect(shape.bars, "плашки офлайна больше нет").toBe(0);
  expect(shape.retries, "кнопок «Повторить/Переподключиться» больше нет").toBe(0);

  // Сессия офлайн: тот же единый значок, без полосы и без отдельной строки обрыва в шапке.
  await context.setOffline(false);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await context.setOffline(true);
  await expect(page.locator("button.conn")).toHaveClass(/conn--off/);
  await expect(page.locator(".dp-offline-bar")).toHaveCount(0);
  await expect(page.locator(".dp-head > .dp-status")).toHaveCount(0);
  const sessionHit = await page.evaluate(() => {
    const conn = document.querySelector("button.conn") as HTMLElement;
    const box = conn.getBoundingClientRect();
    const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
    return { hitIsConn: hit === conn || (hit?.closest("button.conn") ?? null) === conn };
  });
  expect(sessionHit.hitIsConn, "сессия: значок не накрыт").toBe(true);

  // Живой обрыв при ДОСТУПНОЙ сети: панель на связи (значок зелёный), отдельной строки
  // «Связь с панелью оборвалась» и кнопки «Переподключиться» в шапке больше нет.
  await context.setOffline(false);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);
  const cut = await request.post("/__mock/cut-live");
  expect((await cut.json()) as { cut?: number }).toHaveProperty("cut");
  await page.waitForTimeout(1500);
  await expect(page.locator("button.conn"), "значок остаётся зелёным").toHaveClass(/conn--on/);
  await expect(page.locator(".dp-head > .dp-status")).toHaveCount(0);
  await expect(page.locator(".dp-head .dp-reconnect")).toHaveCount(0);
});

test("DEF-303: «назад» офлайн грузит кэшированный список", async ({ page, context }) => {
  await onlineListWithSw(page);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await page.waitForTimeout(300);

  await context.setOffline(true);
  // Холодная офлайн-навигация в сессию — оболочка из кэша, лента из снапшота.
  await page.goto("/?session=session-live", { waitUntil: "domcontentloaded" });
  await expect(page.locator(".dp-feed li").first(), "сессия офлайн из снапшота").toBeVisible({
    timeout: 3000,
  });

  // Системная «назад» — это настоящая навигация на `/`, а не только popstate SPA.
  await page.goBack();
  await expect(page.locator(".dp-row.chat").first(), "список из офлайн-кэша").toBeVisible({
    timeout: 3000,
  });
  await expect(page.locator("[data-offline-title]"), "не offline.html").toHaveCount(0);
  await context.setOffline(false);
});

test("DEF-303: security — в кэше SW и снапшотах нет секретов; scope ограничен; Background Sync нет", async ({
  page,
  request,
}) => {
  await onlineListWithSw(page);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await page.waitForTimeout(300);

  const info = await cacheInfo(page);
  expect(info.names.length, "кэш SW есть").toBeGreaterThan(0);
  const origin = new URL(page.url()).origin;
  for (const name of info.names) {
    expect(name, "имя кэша — только наш префикс").toMatch(/^dsh-phone-[0-9a-f]{16}$/u);
  }
  for (const entry of info.entries) {
    expect(entry.origin, "только свой origin").toBe(origin);
    expect(entry.method, "в кэше только GET").toBe("GET");
    // В кэше SW — только оболочка `/` и статика `/assets/*`: ни API, ни /pair, ни чужих адресов.
    expect(entry.path, "в кэше только оболочка и ассеты").toMatch(/^\/(assets\/.*)?$/u);
  }

  const shell = await cachedShellText(page);
  expect(shell, "кэшированная оболочка есть").not.toBeNull();
  expect(shell).toContain("data-boot");
  for (const forbidden of [
    "/api/",
    "Authorization",
    "Bearer ",
    "token=",
    "BEGIN PRIVATE KEY",
    "Set-Cookie",
  ]) {
    expect(shell ?? "", `в кэше оболочки нет «${forbidden}»`).not.toContain(forbidden);
  }

  // Заголовки кэшированной оболочки: никаких Set-Cookie/Authorization.
  const headerNames = await page.evaluate(async () => {
    for (const name of await caches.keys()) {
      const cache = await caches.open(name);
      const response = await cache.match("/");
      if (response !== undefined) return [...response.headers.keys()];
    }
    return [];
  });
  for (const name of headerNames) {
    expect(name.toLowerCase(), "в кэше оболочки нет секретных заголовков").not.toMatch(
      /^(set-cookie|authorization)$/u,
    );
  }

  // data-boot кэшированной оболочки: только известные поля (слова/язык/вход/устройство), без токенов.
  const bootKeys = await page.evaluate(() => {
    const node = document.getElementById("root");
    const raw = node?.dataset.boot ?? "";
    try {
      return Object.keys(JSON.parse(raw) as Record<string, unknown>);
    } catch {
      return null;
    }
  });
  expect(bootKeys, "data-boot разобран").not.toBeNull();
  for (const key of bootKeys ?? []) {
    expect(key, "поле boot — известное, без секретов").toMatch(
      /^(lang|authed|device|version|build|words|wordsByLang)$/u,
    );
  }

  const snapshots = await page.evaluate(() =>
    Object.fromEntries(
      Object.keys(localStorage)
        .filter((key) => key.startsWith("dsh.phone.cache."))
        .map((key) => [key, localStorage.getItem(key) ?? ""]),
    ),
  );
  expect(Object.keys(snapshots).length, "снапшоты есть").toBeGreaterThan(0);
  for (const [key, value] of Object.entries(snapshots)) {
    expect(key, "ключ снапшота — только наш кэш").toMatch(
      /^dsh\.phone\.cache\.(list|session\.|queue\.|limit)/u,
    );
    for (const forbidden of [
      "Authorization",
      "Bearer ",
      "token=",
      "BEGIN PRIVATE KEY",
      '"token"',
      '"password"',
      '"secret"',
    ]) {
      expect(value, `${key}: нет «${forbidden}»`).not.toContain(forbidden);
    }
  }

  const swText = await (await request.get("/sw.js")).text();
  expect(swText, "SW игнорирует чужой origin").toContain("url.origin !== self.location.origin");
  expect(swText, "SW не трогает /api/").toContain('url.pathname.startsWith("/api/")');
  expect(swText, "Background Sync НЕТ").not.toMatch(/addEventListener\(\s*["']sync["']/u);
  expect(swText, "Periodic Background Sync НЕТ").not.toContain("periodicsync");

  const scope = await page.evaluate(async () => {
    const registration = await navigator.serviceWorker.getRegistration();
    return registration?.scope ?? null;
  });
  expect(scope, "scope SW — корень приложения").toBe(`${origin}/`);
});
