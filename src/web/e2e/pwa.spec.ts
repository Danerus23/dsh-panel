import { expect, test } from "@playwright/test";

// t22: PWA-фундамент — manifest, иконки, SW, офлайн-страница и приглашение установки.
// Приглашение в автоматическом браузере молчит (иначе модальное окно накрывает все проверки);
// здесь webdriver выключается ЯВНО, чтобы проверить именно поведение приглашения.

test("manifest и иконки: /assets, поля standalone, PNG байтами", async ({ request }) => {
  const manifest = await request.get("/assets/app.webmanifest");
  expect(manifest.status()).toBe(200);
  expect(manifest.headers()["content-type"]).toContain("application/manifest+json");
  const body = await manifest.json();
  expect(body.name).toBeTruthy();
  expect(body.short_name).toBeTruthy();
  expect(body.start_url).toBe("/");
  expect(body.scope).toBe("/");
  expect(body.display).toBe("standalone");
  expect(body.theme_color).toBeTruthy();
  expect(body.background_color).toBeTruthy();
  // D2 (DEF-264): цвета манифеста под тёмную тему, не синие.
  expect(body.theme_color).toBe("#16161a");
  expect(body.background_color).toBe("#101013");

  for (const icon of body.icons as Array<{ src: string; sizes: string; purpose: string }>) {
    const reply = await request.get(icon.src);
    expect(reply.status(), icon.src).toBe(200);
    expect(reply.headers()["content-type"], icon.src).toBe("image/png");
    const bytes = await reply.body();
    expect([...bytes.subarray(0, 8)], icon.src).toEqual([137, 80, 78, 71, 13, 10, 26, 10]);
  }
  expect((body.icons as Array<{ sizes: string }>).some((icon) => icon.sizes === "192x192")).toBe(
    true,
  );
  expect((body.icons as Array<{ sizes: string }>).some((icon) => icon.sizes === "512x512")).toBe(
    true,
  );
  expect(
    (body.icons as Array<{ purpose: string }>).some((icon) => icon.purpose === "maskable"),
  ).toBe(true);

  const shell = await (await request.get("/")).text();
  expect(shell).toContain('rel="manifest"');
  expect(shell).toContain("/assets/app.webmanifest");
  expect(shell).toContain('name="theme-color"');
});

// DEF-269: нижняя системная nav-полоса WebAPK красится ОС из theme_color, зашитого в APK
// при минте/обновлении; runtime <meta theme-color> перекрашивает только полосу приложения сверху.
// Наш вклад: манифест всегда на свежем адресе и НЕ закреплён cache-first копией в SW — иначе
// WebAPK сверяет theme_color со старой копией и синяя полоса живёт, пока APK не переустановят.
// Мутация W24: вернуть манифест в PRECACHE — тест обязан упасть.
test("DEF-269: манифест не закреплён в SW-кэше, адрес фиксирован", async ({ request }) => {
  const sw = await (await request.get("/sw.js")).text();
  const list = /const PRECACHE = (\[[^\]]*\]);/u.exec(sw)?.[1] ?? "[]";
  const precache = JSON.parse(list) as string[];
  expect(precache.length).toBeGreaterThan(4);
  expect(precache.some((path) => path.endsWith(".webmanifest"))).toBe(false);

  // Адрес манифеста не меняем (web.dev «How Chrome handles updates…»: смена имени/места
  // не даёт WebAPK обновиться), но и SW не должен держать его старую копию.
  const shell = await (await request.get("/")).text();
  expect(shell).toContain('rel="manifest" href="/assets/app.webmanifest"');
  const manifest = await (await request.get("/assets/app.webmanifest")).json();
  expect(manifest.theme_color).toBe("#16161a");
});
// DEF-283: МАНИФЕСТ ЧИТАЕТСЯ СВЕЖИМ при каждом минте/обновлении WebAPK (годовой immutable
// держал старый theme_color → синюю полосу даже после переустановки); sw и оболочка — no-cache;
// хэш-ассеты — immutable. ВАЖНО: это контракт СТЕНДА, зеркалящего продукт
// (`PhoneWeb.CacheControlForAsset`); заголовки самого продукта стережёт C#-тест
// `DEF283_манифест_no_store_sw_и_оболочка_свежие` в PhoneGateTests.
test("DEF-283: заголовки кэша — манифест no-store, sw/оболочка свежие, хэш-ассет immutable", async ({
  request,
}) => {
  const manifest = await request.get("/assets/app.webmanifest");
  expect(manifest.headers()["cache-control"]).toBe("no-store");

  const sw = await request.get("/sw.js");
  expect(sw.headers()["cache-control"]).toBe("no-cache");

  const shell = await request.get("/");
  expect(shell.headers()["cache-control"]).toMatch(/no-store|no-cache/);

  const html = await shell.text();
  const asset = /src="([^"]*\/assets\/main-[^"]+\.js)"/.exec(html)?.[1];
  expect(asset, "хэшированный скрипт в оболочке").toBeTruthy();
  const script = await request.get(asset!);
  expect(script.headers()["cache-control"]).toBe("public, max-age=31536000, immutable");
});

// D2 (DEF-264, слово владельца 11.12): системная полоса следует теме — meta theme-color
// обновляется при переключении (светлая #f4f5f7, тёмная #16161a). Мутация W5: убрать
// обновление meta — тест обязан упасть.
test("D2: meta theme-color следует теме", async ({ page }) => {
  await page.emulateMedia({ colorScheme: "light" });
  await page.goto("/");
  const meta = page.locator('meta[name="theme-color"]');
  await expect(meta).toHaveAttribute("content", "#f4f5f7");
  await page.emulateMedia({ colorScheme: "dark" });
  await expect(meta).toHaveAttribute("content", "#16161a");
  await page.emulateMedia({ colorScheme: "light" });
  await expect(meta).toHaveAttribute("content", "#f4f5f7");
});

test("service worker: /sw.js без immutable, кэш только статики, офлайн-страница на месте", async ({
  request,
}) => {
  const sw = await request.get("/sw.js");
  expect(sw.status()).toBe(200);
  expect(sw.headers()["content-type"]).toContain("text/javascript");
  expect(sw.headers()["cache-control"]).toBe("no-cache");
  expect(sw.headers()["service-worker-allowed"]).toBe("/");

  const text = await sw.text();
  expect(text).toContain('const PRECACHE = ["/assets/');
  expect(text).toContain("/assets/offline.html");
  const list = /const PRECACHE = (\[[^\]]*\]);/u.exec(text)?.[1] ?? "[]";
  const precache = JSON.parse(list) as string[];
  expect(precache.length).toBeGreaterThan(4);
  expect(precache).not.toContain("/");
  expect(precache.some((path) => path.startsWith("/api/"))).toBe(false);
  expect(text).toContain("caches.delete");

  const offline = await request.get("/assets/offline.html");
  expect(offline.status()).toBe(200);
  expect(await offline.text()).toContain("offline.js");
  expect((await request.get("/assets/offline.css")).status()).toBe(200);
});

// D1 + DEF-268 (слово владельца 13.12): автопоказ НЕ зависит от bip — Яндекс его не шлёт;
// Esc ставит паузу 7 дней, поэтому перезагрузка молчит.
test("мастер: автопоказ без bip (DEF-268); Esc — пауза, перезагрузка молчит", async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
    // DEF-268: beforeinstallprompt НЕ посылаем — автопоказ должен сработать и так.
  });

  await page.goto("/");
  const title = page.getByRole("heading", { name: "Установка приложения", exact: true });
  await expect(title).toBeVisible({ timeout: 5_000 });
  // R3/DEF-268: «visible» может опередить подписку keydown — Esc с повтором (retry исчерпается и уронит тест, если продукт не закроется).
  await expect(async () => {
    await page.keyboard.press("Escape");
    await expect(title).toBeHidden({ timeout: 1000 });
  }).toPass({ timeout: 5000 });

  await page.reload();
  await page.waitForTimeout(1_500);
  await expect(title).toBeHidden();
});

test("на входе приглашения нет", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { authed: false } });
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
  });
  await page.goto("/?logout=1");
  await page.waitForTimeout(2_000);
  await expect(
    page.getByRole("heading", { name: "Установка приложения", exact: true }),
  ).toHaveCount(0);
  await expect(
    page.getByRole("heading", { name: "Установка приложения", exact: true }),
  ).toHaveCount(0);
  await request.post("/__mock/scenario", { data: { authed: true } });
});
