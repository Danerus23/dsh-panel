import { expect, test } from "@playwright/test";

// ВОЛНА 8, 5.3 (PROPOSAL: shortcuts манифеста — ОДИН ожидаемый переминт WebAPK):
// Ярлык «Новая задача» ведёт на существующий маршрут `/?new=1`. Входы идентичности WebAPK
// (id/start_url/scope/иконки) НЕ меняются — сторож def295 остаётся зелёным.
// Мутация: убрать shortcuts из MANIFEST — тест обязан упасть.

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", question: "none", steady: false },
  });
});

test("5.3: shortcuts манифеста — «New task» → /?new=1; id/start_url/scope/иконки не тронуты", async ({
  request,
  page,
}) => {
  const reply = await request.get("/assets/app.webmanifest");
  expect(reply.status()).toBe(200);
  const manifest = (await reply.json()) as {
    id?: unknown;
    start_url?: unknown;
    scope?: unknown;
    icons?: Array<{ src?: unknown }>;
    shortcuts?: Array<{
      name?: unknown;
      short_name?: unknown;
      description?: unknown;
      url?: unknown;
      icons?: Array<{ src?: unknown; sizes?: unknown; type?: unknown }>;
    }>;
  };

  // Идентичность WebAPK — та же, что сторожит def295.
  expect(manifest.id, "id манифеста не менялся").toBe("/");
  expect(manifest.start_url, "start_url не менялся").toBe("/");
  expect(manifest.scope, "scope не менялся").toBe("/");
  expect(
    (manifest.icons ?? []).map((icon) => icon.src),
    "три стабильные иконки в прежнем порядке",
  ).toEqual(["/assets/icon-192.png", "/assets/icon-512.png", "/assets/icon-maskable-512.png"]);

  // Ярлык — один, ведёт на маршрут, который уже умеет App.readRoute.
  expect(manifest.shortcuts, "shortcuts появились").toHaveLength(1);
  const shortcut = manifest.shortcuts![0]!;
  expect(shortcut.name).toBeTruthy();
  expect(shortcut.short_name).toBeTruthy();
  expect(shortcut.description).toBeTruthy();
  expect(shortcut.url, "ярлык новой задачи").toBe("/?new=1");
  expect(shortcut.icons, "иконка ярлыка — стабильный путь (без хэша)").toEqual([
    { src: "/assets/icon-192.png", sizes: "192x192", type: "image/png" },
  ]);
  const icon = await request.get("/assets/icon-192.png");
  expect(icon.status(), "иконка ярлыка отдаётся").toBe(200);

  // Маршрут ярлыка открывает экран «Новая задача» (не 404 и не список).
  await page.goto(String(shortcut.url));
  await expect(page.getByRole("heading", { name: "Новая задача" })).toBeVisible();
});
