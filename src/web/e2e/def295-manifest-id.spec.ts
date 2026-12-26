import { expect, test } from "@playwright/test";

// DEF-295 (находка капитана 14.12 ~20:4x): идентичность WebAPK должна быть СТАБИЛЬНОЙ между минтами.
// Chrome выводит имя пакета WebAPK (`org.chromium.webapk.<hash>_v2`) из Manifest ID: `id` манифеста,
// применённый к `start_url` (identifiers.md Chromium, «Web Manifest ID» / «Android Package Name»).
// Если `id` / `start_url` / `scope` меняются или уезжают в хэш-адреса — установленное приложение
// владельца теряет идентичность (переминт = «второе приложение», данные и ярлык старого не наследуются).
// Здесь сторож на входы идентичности: `id` РАВЕН `/`, `start_url`/`scope` — `/`, иконки — стабильные
// не-хэшированные пути, адрес манифеста фиксирован. Сам `id: "/"` живёт в `src/web/vite.config.ts`
// (MANIFEST) с первого PWA-коммита d701877 — сторож закрепляет его и ловит удаление/подмену.
//
// Мутация W47: убрать `id` из MANIFEST → `npm run build` → этот тест обязан упасть на `id === "/"`.

const STABLE_ICONS = [
  "/assets/icon-192.png",
  "/assets/icon-512.png",
  "/assets/icon-maskable-512.png",
] as const;

test("DEF-295: id манифеста = «/», start_url/scope и пути иконок стабильны (не хэшируются)", async ({
  request,
}) => {
  const first = await request.get("/assets/app.webmanifest");
  expect(first.status()).toBe(200);
  const body = (await first.json()) as {
    id?: unknown;
    start_url?: unknown;
    scope?: unknown;
    icons?: Array<{ src?: unknown }>;
  };

  // Manifest ID: `id` — «/», start_url и scope — «/». Меняешь любое — меняется идентичность WebAPK.
  expect(body.id, "id манифеста — стабильный «/» (Manifest ID)").toBe("/");
  expect(body.start_url, "start_url — «/»").toBe("/");
  expect(body.scope, "scope — «/»").toBe("/");

  // Иконки — стабильные имена в /assets, БЕЗ хэша и БЕЗ query: хэшированный src переминчивал бы WebAPK
  // при каждой пересборке (иконки — не контент-адресные ассеты).
  const sources = (body.icons ?? []).map((icon) => icon.src);
  expect(sources, "ровно три стабильные иконки, в порядке 192 / 512 / maskable").toEqual([
    ...STABLE_ICONS,
  ]);
  for (const src of sources) {
    expect(String(src), `${src}: без хэша и query`).toMatch(/^\/assets\/icon-[a-z0-9-]+\.png$/u);
    const reply = await request.get(String(src));
    expect(reply.status(), `${src}: иконка отдаётся`).toBe(200);
  }

  // Адрес манифеста — фиксированный путь (не хэш-ассет): по нему Chrome узнаёт приложение.
  const shell = await (await request.get("/")).text();
  expect(shell, "оболочка ссылается на фиксированный адрес манифеста").toContain(
    'rel="manifest" href="/assets/app.webmanifest"',
  );

  // Два чтения подряд дают тот же документ: входы идентичности не «плывут» от минта к минту.
  const second = await request.get("/assets/app.webmanifest");
  expect(second.status()).toBe(200);
  expect(JSON.stringify(await second.json()), "манифест стабилен между чтениями").toBe(
    JSON.stringify(body),
  );
});
