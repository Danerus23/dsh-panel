import { chromium, expect, test, type Page } from "@playwright/test";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

import { BASE_URL } from "./base";

// DEF-255: ранний перехват beforeinstallprompt модулем install.ts (до рендера),
// честный путь без события, отказ prompt() словами (НЕ краш ErrorScreen),
// мастер открывается из меню сразу после первого сопряжения без перезагрузки.
// Мутации: M1 снять модульный слушатель install.ts; M2 заморозить eligible;
// M3 снять try/catch вокруг prompt(); M4 шаг 3 тем же телом.

/** Синтетическое событие после загрузки модулей (DOMContentLoaded+0): модуль уже слушает. */
const early = (mode: "ok" | "reject" | "none") => `
  Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
  window.__promptCalls = 0;
  window.addEventListener("DOMContentLoaded", () => {
    setTimeout(() => {
      if (${JSON.stringify(mode)} === "none") return;
      const e = new Event("beforeinstallprompt");
      e.preventDefault = () => {};
      e.prompt = async () => {
        window.__promptCalls++;
        if (${JSON.stringify(mode)} === "reject") throw new Error("denied");
      };
      e.userChoice = Promise.resolve({ outcome: "accepted" });
      window.dispatchEvent(e);
    }, 0);
  });
`;

// Замер владельца 13.12.2026 (t1, `ua-echo.log` + `ua-measured.json`): «Яндекс» на Fold 3 —
// встроенный браузер приложения ru.yandex.searchplugin, а НЕ Яндекс Браузер: в UA нет «YaBrowser»,
// маркеры — YaApp_Android / YaSearchBrowser / BroPP, а бренд «Yandex» приходит в userAgentData.
const OWNER_UA =
  "Mozilla/5.0 (Linux; arm_64; Android 15; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/156.0.8078.108 YaApp_Android/26.120.1 YaSearchBrowser/26.120.1 BroPP/1.0 Mobile Safari/537.36";
const OWNER_BRANDS = [
  { brand: "Not:A-Brand", version: "8" },
  { brand: "Chromium", version: "156" },
  { brand: "Yandex", version: "26" },
];
/** Chrome с телефона владельца (reduced-UA) + его же бренды — без Яндекса. */
const CHROME_UA =
  "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/158.0.0.0 Mobile Safari/537.36";
const CHROME_BRANDS = [
  { brand: "Chromium", version: "158" },
  { brand: "Not.A/Brand", version: "24" },
  { brand: "Google Chrome", version: "158" },
];

/** Подмена браузера: UA + userAgentData.brands (второй признак Яндекса, DEF-267).
 * DEF-268: по умолчанию глушим АВТОПОКАЗ через паузу в localStorage — иначе мастер
 * закроет экран списка в тестах, которые проверяют меню/подписи. autoMaster: true — наоборот. */
async function stubBrowser(
  page: Page,
  ua: string,
  brands: ReadonlyArray<{ brand: string; version: string }>,
  options: { autoMaster?: boolean } = {},
): Promise<void> {
  await page.addInitScript(
    (data) => {
      Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
      Object.defineProperty(navigator, "userAgent", { configurable: true, get: () => data.ua });
      Object.defineProperty(navigator, "userAgentData", {
        configurable: true,
        get: () => ({ brands: data.brands }),
      });
      if (!data.autoMaster) {
        try {
          const week = 7 * 24 * 60 * 60 * 1000;
          localStorage.setItem("dsh.phone.install.snoozeUntil", String(Date.now() + week));
        } catch {
          // без localStorage — тест остаётся валидным для подписей
        }
      }
    },
    { ua, brands: brands.map((item) => ({ ...item })), autoMaster: options.autoMaster === true },
  );
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
});

test("раннее событие поймано: шаг 2 зовёт prompt(), шаг 3 своим словом", async ({ page }) => {
  await page.addInitScript(early("ok"));
  await page.goto("/?install=1");
  const install = page.getByRole("button", { name: "Установить приложение", exact: true });
  await expect(install).toBeVisible({ timeout: 10_000 });
  await install.click();
  await expect(
    page.getByRole("heading", { name: "Всё, больше ничего ставить не нужно" }),
  ).toBeVisible({ timeout: 5_000 });
  expect(
    await page.evaluate(() => (window as unknown as { __promptCalls: number }).__promptCalls),
  ).toBe(1);
});

test("без события: честное имя действия и инструкция, не no-op", async ({ page }) => {
  await page.addInitScript(early("none"));
  await page.goto("/?install=1");
  const how = page.getByRole("button", { name: "Как установить", exact: true });
  await expect(how).toBeVisible({ timeout: 10_000 });
  await how.click();
  await expect(page.getByText("Браузер пока не предложил установку")).toBeVisible();
  expect(
    await page.evaluate(() => (window as unknown as { __promptCalls: number }).__promptCalls),
  ).toBe(0);
});

test("отказ prompt(): словами и приложение живо, не ErrorScreen", async ({ page }) => {
  await page.addInitScript(early("reject"));
  await page.goto("/?install=1");
  const install = page.getByRole("button", { name: "Установить приложение", exact: true });
  await expect(install).toBeVisible({ timeout: 10_000 });
  await install.click();
  await expect(page.getByText("Не получилось показать запрос Chrome")).toBeVisible();
  // Мастер не ушёл в экран ошибки: заголовок мастера и список на месте.
  await expect(
    page.getByRole("heading", { name: "Установка приложения", exact: true }),
  ).toBeVisible();
});

test("мастер из меню сразу после первого сопряжения, без перезагрузки", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { authed: false, pair: "ok" } });
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
  });
  await page.goto("/");
  await page.getByLabel("Код из шести цифр").fill("123456");
  await page.getByRole("button", { name: "Войти" }).click();
  await expect(page.getByRole("heading", { name: "Сессии" })).toBeVisible();
  // DEF-268: после сопряжения мастер открывается сам — ждём его, затем Esc с повтором (R3).
  const master = page.getByRole("heading", { name: "Установка приложения", exact: true });
  await expect(master).toBeVisible({ timeout: 10_000 });
  await expect(async () => {
    await page.keyboard.press("Escape");
    await expect(master).toBeHidden({ timeout: 1000 });
  }).toPass({ timeout: 5000 });
  await page.getByRole("button", { name: "Приложение" }).click();
  await page
    .getByRole("button", { name: /Установить приложение/ })
    .first()
    .click();
  await expect(
    page.getByRole("heading", { name: "Установка приложения", exact: true }),
  ).toBeVisible();
});
// DEF-261: подсказка установки зависит от браузера (Яндекс ≠ Chrome) + «ярлык ≠ приложение».
// Мутация M8: убрать определение Яндекса — тест обязан упасть.
test("DEF-261: Яндекс видит свою подсказку и предупреждение про ярлык", async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
    Object.defineProperty(navigator, "userAgent", {
      configurable: true,
      get: () =>
        "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 YaBrowser/24.1.0.0 Mobile Safari/537.36",
    });
  });
  await page.goto("/?install=1");
  await expect(page.getByRole("button", { name: "Как установить", exact: true })).toBeVisible({
    timeout: 10_000,
  });
  await expect(page.getByText("Яндекс Браузер ставит приложение отдельным окном")).toBeVisible();
  await expect(page.getByText("Ярлык и приложение — разное")).toBeVisible();
});

// DEF-267 (замер 13.12.2026): на телефоне владельца «Яндекс» — встроенный браузер приложения
// searchplugin. Проверяются ОБА признака: маркеры UA и бренд «Yandex» в userAgentData.
// Мутация W8 — убрать маркеры Яндекса из UA — красная здесь (ветка уйдёт в chrome).
test("DEF-267: замеренный UA владельца — подпись меню «браузер Яндекс», не Chrome", async ({
  page,
}) => {
  await stubBrowser(page, OWNER_UA, OWNER_BRANDS);
  await page.goto("/");
  await page.getByRole("button", { name: "Приложение" }).click();
  await expect(page.getByText("браузер Яндекс (встроенный)", { exact: true })).toBeVisible({
    timeout: 10_000,
  });
  await expect(page.getByText("браузер Chrome", { exact: true })).toHaveCount(0);
});

test("DEF-267: на замеренном UA мастер не говорит Chrome-подсказкой", async ({ page }) => {
  await stubBrowser(page, OWNER_UA, OWNER_BRANDS);
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "Как установить", exact: true }).click();
  await expect(
    page.getByText("Встроенный браузер приложения Яндекс не ставит приложения"),
  ).toBeVisible({
    timeout: 10_000,
  });
  await expect(page.getByText("Яндекс Браузер ставит приложение отдельным окном")).toHaveCount(0);
  await expect(page.getByText("Chrome покажет свой запрос")).toHaveCount(0);
});

test("DEF-267: бренд Yandex в userAgentData распознаётся, когда UA — Chrome", async ({ page }) => {
  await stubBrowser(page, CHROME_UA, OWNER_BRANDS);
  await page.goto("/");
  await page.getByRole("button", { name: "Приложение" }).click();
  await expect(page.getByText("браузер Яндекс (встроенный)", { exact: true })).toBeVisible({
    timeout: 10_000,
  });
});

test("DEF-267: маркеры UA Яндекса распознаются, когда бренды — Chrome", async ({ page }) => {
  await stubBrowser(page, OWNER_UA, CHROME_BRANDS);
  await page.goto("/");
  await page.getByRole("button", { name: "Приложение" }).click();
  await expect(page.getByText("браузер Яндекс (встроенный)", { exact: true })).toBeVisible({
    timeout: 10_000,
  });
});

// DEF-266 (рекомендация A, слово владельца 12.12): китайские Chromium — до ветки Chrome,
// у каждого своя честная подсказка; неизвестный Chromium — нейтральный fallback.
// Без GMS WebAPK не минтится, поэтому установку «как в Chrome» не обещаем.
const CHROMIUM_ONLY_BRANDS = [
  { brand: "Chromium", version: "120" },
  { brand: "Not:A-Brand", version: "99" },
];
const CN_BROWSERS = [
  {
    name: "QQ",
    label: "браузер QQ",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/116.0.0.0 MQQBrowser/14.9 Mobile Safari/537.36",
  },
  {
    name: "UC",
    label: "браузер UC",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/100.0.4896.58 UCBrowser/13.8.2.1321 Mobile Safari/537.36",
  },
  {
    name: "Quark",
    label: "браузер Quark",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/116.0.0.0 Quark/6.12.0.380 Mobile Safari/537.36",
  },
  {
    name: "Baidu",
    label: "браузер Baidu",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/114.0.0.0 baidubrowser/13.30.0.10 Mobile Safari/537.36",
  },
  {
    name: "Huawei",
    label: "браузер Huawei",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/114.0.0.0 HuaweiBrowser/15.0.0.302 Mobile Safari/537.36",
  },
  {
    name: "Xiaomi",
    label: "браузер Xiaomi",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/118.0.0.0 MiuiBrowser/17.3.8-g Mobile Safari/537.36",
  },
  {
    name: "Via",
    label: "браузер Via",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/120.0.0.0 Via/4.7.3 Mobile Safari/537.36",
  },
  {
    name: "360",
    label: "браузер 360",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/108.0.0.0 QihooBrowser/10.0.0.0 Mobile Safari/537.36",
  },
  {
    name: "Sogou",
    label: "браузер Sogou",
    ua: "Mozilla/5.0 (Linux; U; Android 13; zh-CN; SM-F926B) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/110.0.0.0 SogouMobileBrowser/6.2.0 Mobile Safari/537.36",
  },
];

for (const browser of CN_BROWSERS) {
  test(`DEF-266: ${browser.name} распознаётся до Chrome — подпись «${browser.label}»`, async ({
    page,
  }) => {
    await stubBrowser(page, browser.ua, CHROMIUM_ONLY_BRANDS);
    await page.goto("/");
    await page.getByRole("button", { name: "Приложение" }).click();
    await expect(page.getByText(browser.label, { exact: true })).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText("браузер Chrome", { exact: true })).toHaveCount(0);
  });
}

test("DEF-266: QQ — честная подсказка без обещания WebAPK", async ({ page }) => {
  await stubBrowser(page, CN_BROWSERS[0]!.ua, CHROMIUM_ONLY_BRANDS);
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "Как установить", exact: true }).click();
  await expect(page.getByText("QQ не ставит приложение отдельным окном")).toBeVisible({
    timeout: 10_000,
  });
  await expect(page.getByText("Chrome покажет свой запрос")).toHaveCount(0);
});

test("DEF-266: неизвестный Chromium — нейтральный fallback без слов Chrome", async ({ page }) => {
  await stubBrowser(page, CHROME_UA, CHROMIUM_ONLY_BRANDS);
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "Как установить", exact: true }).click();
  await expect(page.getByText("Этот браузер не ставит приложение отдельным окном")).toBeVisible({
    timeout: 10_000,
  });
  await expect(page.getByText("Chrome покажет свой запрос")).toHaveCount(0);
  await expect(page.getByText("браузер Chrome", { exact: true })).toHaveCount(0);
});

// DEF-266/DEF-267 zh (вердикт владельца 13.12, t35): Z1/Z2 — в подписи/note/noEvent назван
// именно браузер («浏览器», Quark → «夸克浏览器»); Z7 — совет нейтральный, без имён Chrome/Yandex.
// Мутации W20 (вернуть «QQ 不会…» без «浏览器») и W21 (вернуть «在 Chrome 或 Yandex 浏览器中打开»)
// обязаны падать на своих утверждениях ниже.
const ZH_INSTALL = { authed: true, lang: "zh", list: "ok", pair: "ok" } as const;

test("DEF-266 zh: QQ назван браузером — «浏览器» в подсказке (Z1)", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: ZH_INSTALL });
  await stubBrowser(page, CN_BROWSERS[0]!.ua, CHROMIUM_ONLY_BRANDS);
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "如何安装", exact: true }).click();
  await expect(page.getByText("QQ 浏览器不会以独立窗口安装应用")).toBeVisible({ timeout: 10_000 });
});

test("DEF-266 zh: Quark — «夸克浏览器» в подписи меню и в подсказке (Z1+Z2)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: ZH_INSTALL });
  await stubBrowser(page, CN_BROWSERS[2]!.ua, CHROMIUM_ONLY_BRANDS);
  await page.goto("/");
  await page.getByRole("button", { name: "附录", exact: true }).click();
  await expect(page.getByText("夸克浏览器", { exact: true })).toBeVisible({ timeout: 10_000 });
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "如何安装", exact: true }).click();
  await expect(page.getByText("夸克浏览器不会以独立窗口安装应用")).toBeVisible({ timeout: 10_000 });
});

test("DEF-267 zh: in-app совет нейтральный — без имён Chrome/Yandex (Z7)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: ZH_INSTALL });
  await stubBrowser(page, OWNER_UA, OWNER_BRANDS);
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "如何安装", exact: true }).click();
  await expect(
    page.getByText(
      "Yandex 应用内置浏览器无法安装应用。请在手机上的普通浏览器中打开面板，并在那里安装应用。",
      { exact: true },
    ),
  ).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText("Chrome 或 Yandex 浏览器", { exact: false })).toHaveCount(0);
});

test("DEF-266 zh: no-event fallback нейтральный — без меню Chrome (Z7)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: ZH_INSTALL });
  await stubBrowser(page, CHROME_UA, CHROME_BRANDS);
  await page.goto("/?install=1");
  await page.getByRole("button", { name: "如何安装", exact: true }).click();
  await expect(page.getByText("浏览器尚未提供安装")).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText("请在手机上的普通浏览器中打开面板并安装应用")).toBeVisible({
    timeout: 10_000,
  });
  await expect(page.getByText("请通过 Chrome 菜单安装应用", { exact: false })).toHaveCount(0);
});

// D1 (слово владельца 11.12): автопоказ не одноразовый — пока браузер предлагает установку;
// «Позже»/Esc — пауза 7 дней; после принятой установки автопоказа нет, а строка меню установки
// скрыта (DEF-287) — установленному приложению установку не предлагают.
// Мутация W3: убрать паузу (snoozed всегда false) — тест «Позже» обязан упасть.
test("D1: «Позже» ставит паузу 7 дней — после перезагрузки мастер молчит", async ({ page }) => {
  await page.addInitScript(early("ok"));
  await page.goto("/");
  const title = page.getByRole("heading", { name: "Установка приложения", exact: true });
  await expect(title).toBeVisible({ timeout: 10_000 });
  await page.getByRole("button", { name: "Позже, к списку сессий" }).click();
  await expect(title).toBeHidden();

  const snooze = await page.evaluate(() =>
    Number(localStorage.getItem("dsh.phone.install.snoozeUntil")),
  );
  const week = 7 * 24 * 60 * 60 * 1000;
  expect(snooze).toBeGreaterThan(Date.now() + week - 60_000);
  expect(snooze).toBeLessThanOrEqual(Date.now() + week);

  // Перезагрузка: bip приходит снова (init script), но пауза держит мастер закрытым.
  await page.reload();
  await page.waitForTimeout(1_500);
  await expect(title).toHaveCount(0);
});

test("D1: пауза истекла — автопоказ снова", async ({ page }) => {
  await page.addInitScript(early("ok"));
  await page.goto("/");
  const title = page.getByRole("heading", { name: "Установка приложения", exact: true });
  await expect(title).toBeVisible({ timeout: 10_000 });
  await page.keyboard.press("Escape");
  await expect(title).toBeHidden();

  await page.evaluate(() =>
    localStorage.setItem("dsh.phone.install.snoozeUntil", String(Date.now() - 1000)),
  );
  await page.reload();
  await expect(title).toBeVisible({ timeout: 10_000 });
});

test("DEF-268: Яндекс без bip — мастер автопоказывается; «Позже» — пауза 7 дней, перезагрузка молчит", async ({
  page,
}) => {
  // DEF-268 (слово владельца 13.12): автопоказ не зависит от bip — Яндекс его не шлёт.
  await stubBrowser(page, OWNER_UA, OWNER_BRANDS, { autoMaster: true });
  await page.goto("/");
  const title = page.getByRole("heading", { name: "Установка приложения", exact: true });
  await expect(title).toBeVisible({ timeout: 10_000 });

  // «Позже» — пауза ≈ 7 дней (snoozeUntil), а не «показывать каждый заход».
  await page.getByRole("button", { name: "Позже, к списку сессий" }).click();
  await expect(title).toBeHidden();

  const snooze = await page.evaluate(() =>
    Number(localStorage.getItem("dsh.phone.install.snoozeUntil")),
  );
  const week = 7 * 24 * 60 * 60 * 1000;
  expect(snooze).toBeGreaterThan(Date.now() + week - 60_000);
  expect(snooze).toBeLessThanOrEqual(Date.now() + week);

  // Перезагрузка (bip всё равно нет) — пауза держит мастер закрытым.
  await page.reload();
  await page.waitForTimeout(1_500);
  await expect(title).toHaveCount(0);
});

test("D1: после принятой установки автопоказа больше нет", async ({ page }) => {
  await page.addInitScript(early("ok"));
  await page.goto("/");
  const title = page.getByRole("heading", { name: "Установка приложения", exact: true });
  await expect(title).toBeVisible({ timeout: 10_000 });
  const install = page.getByRole("button", { name: "Установить приложение", exact: true });
  await expect(install).toBeVisible({ timeout: 10_000 });
  await install.click();
  await expect(
    page.getByRole("heading", { name: "Всё, больше ничего ставить не нужно" }),
  ).toBeVisible({ timeout: 5_000 });

  const installedAt = await page.evaluate(() =>
    Number(localStorage.getItem("dsh.phone.install.installedAt")),
  );
  expect(installedAt).toBeGreaterThan(0);

  // Перезагрузка: bip приходит снова, но установка принята — автопоказа нет.
  await page.reload();
  await page.waitForTimeout(1_500);
  await expect(title).toHaveCount(0);
});

// D4 (слово владельца 11.12): Samsung Internet / Opera / Edge / Firefox — своя подсказка
// и свой no-event; Firefox честно: приложение не ставит, только ярлык.
// Мутация W4: убрать определение Samsung — его тест обязан упасть.
const uaInit = (ua: string) => `
  Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
  Object.defineProperty(navigator, "userAgent", { configurable: true, get: () => ${JSON.stringify(ua)} });
`;

test("D4: Samsung Internet — своя подсказка и свой no-event", async ({ page }) => {
  await page.addInitScript(
    uaInit(
      "Mozilla/5.0 (Linux; Android 14; SM-S911B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/23.0 Chrome/115.0.0.0 Mobile Safari/537.36",
    ),
  );
  await page.goto("/?install=1");
  const how = page.getByRole("button", { name: "Как установить", exact: true });
  await expect(how).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText("Samsung Internet ставит приложение отдельным окном")).toBeVisible();
  await how.click();
  await expect(page.getByText("Samsung Internet пока не предложил установку")).toBeVisible();
});

test("D4: Opera — своя подсказка и свой no-event", async ({ page }) => {
  await page.addInitScript(
    uaInit(
      "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36 OPR/79.0.4195.141",
    ),
  );
  await page.goto("/?install=1");
  const how = page.getByRole("button", { name: "Как установить", exact: true });
  await expect(how).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText("Opera ставит приложение через меню")).toBeVisible();
  await how.click();
  await expect(page.getByText("Opera пока не предложил установку")).toBeVisible();
});

test("D4: Edge — своя подсказка и свой no-event", async ({ page }) => {
  await page.addInitScript(
    uaInit(
      "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36 EdgA/120.0.0.0",
    ),
  );
  await page.goto("/?install=1");
  const how = page.getByRole("button", { name: "Как установить", exact: true });
  await expect(how).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText("Edge ставит приложение отдельным окном")).toBeVisible();
  await how.click();
  await expect(page.getByText("Edge пока не предложил установку")).toBeVisible();
});

test("D4: Firefox — честная подсказка про ярлык, приложение не ставит", async ({ page }) => {
  await page.addInitScript(
    uaInit("Mozilla/5.0 (Android 14; Mobile; rv:121.0) Gecko/121.0 Firefox/121.0"),
  );
  await page.goto("/?install=1");
  const how = page.getByRole("button", { name: "Как установить", exact: true });
  await expect(how).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText("Firefox приложение не ставит")).toBeVisible();
  await how.click();
  await expect(page.getByText("Firefox не предлагает установку приложений")).toBeVisible();
});

// DEF-287 (живая приёмка владельца 13.12 ~22:35, кадр меню в WebAPK): внутри УСТАНОВЛЕННОГО
// приложения меню предлагало «Установить приложение · браузер Chrome». Автопоказ мастера уже
// гейтился standalone (DEF-268), а строка меню — нет. Норма: в standalone и после принятой
// установки строки нет; в браузере ДО установки она есть с подписью по браузеру (DEF-267);
// «Настройки» видны всегда.
// Мутация W35 (вернуть строку безусловно) обязана уронить первый тест — и только его зовёт имя.

test("DEF-287: standalone — строки установки в меню НЕТ, настройки на месте", async () => {
  const userDataDir = mkdtempSync(join(tmpdir(), "dsh-def287-standalone-"));
  const context = await chromium.launchPersistentContext(userDataDir, {
    channel: "msedge",
    headless: true,
    viewport: { width: 360, height: 800 },
    args: [`--app=${BASE_URL}/`, "--window-size=360,800"],
  });

  try {
    const page = context.pages()[0] ?? (await context.waitForEvent("page"));
    await page.request.post(`${BASE_URL}/__mock/scenario`, {
      data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
    });
    await page.goto(`${BASE_URL}/`);
    await page.waitForSelector(".dp-page.dp-page-chats .dp-head");

    expect(
      await page.evaluate(() => matchMedia("(display-mode: standalone)").matches),
      "окно --app = standalone",
    ).toBe(true);

    await page.getByRole("button", { name: "Приложение" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();

    await expect(
      dialog.getByRole("button", { name: /Установить приложение/ }),
      "установленному приложению установку не предлагают",
    ).toHaveCount(0);
    await expect(dialog.getByText("браузер Chrome", { exact: true })).toHaveCount(0);
    await expect(dialog.getByRole("button", { name: "Настройки", exact: true })).toBeVisible();
  } finally {
    await context.close();
    rmSync(userDataDir, { recursive: true, force: true });
  }
});

test("DEF-287: браузерный путь — строка установки есть с подписью по браузеру", async ({
  page,
}) => {
  await stubBrowser(page, OWNER_UA, OWNER_BRANDS);
  await page.goto("/");
  await page.getByRole("button", { name: "Приложение" }).click();
  const dialog = page.getByRole("dialog");

  await expect(dialog.getByRole("button", { name: /Установить приложение/ })).toBeVisible({
    timeout: 10_000,
  });
  await expect(dialog.getByText("браузер Яндекс (встроенный)", { exact: true })).toBeVisible();
});

test("DEF-287: в браузере после принятой установки строки установки НЕТ", async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, "webdriver", { configurable: true, get: () => false });
    try {
      localStorage.setItem("dsh.phone.install.installedAt", String(Date.now()));
    } catch {
      // без localStorage тест не валиден — но браузер его не отказывает
    }
  });
  await page.goto("/");
  await page.getByRole("button", { name: "Приложение" }).click();
  const dialog = page.getByRole("dialog");

  await expect(dialog.getByRole("button", { name: /Установить приложение/ })).toHaveCount(0);
  await expect(dialog.getByRole("button", { name: "Настройки", exact: true })).toBeVisible();
});
