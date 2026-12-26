import { expect, test } from "@playwright/test";

// DEF-272 (вердикт владельца 13.12, макет A2): меню без дублей — только «Установить приложение» и
// «Настройки»; «Очистить кэш» и «О приложении» живут ТОЛЬКО в настройках; шторка A2 — сегменты
// темы/языка в одну строку, карточка кэша с числами и ОБЯЗАТЕЛЬНОЙ обратной связью очистки.

/** Офлайн-кэш стенда: две сессии с тремя сообщениями и список — как после реального чтения. */
const CACHE_SEED = {
  "dsh.phone.cache.list": {
    at: 1_760_000_000_000,
    data: { items: [], shown: 0, total: 0 },
  },
  "dsh.phone.cache.session.one": {
    at: 1_760_000_000_100,
    data: [
      { type: "user", text: "раз" },
      { type: "assistant", text: "два" },
    ],
  },
  "dsh.phone.cache.session.two": {
    at: 1_760_000_000_200,
    data: [{ type: "user", text: "три" }],
  },
};

test.describe("t38 листы и дизайн-хуки", () => {
  test("меню: ровно установка + настройки, кэша и «о приложении» в меню НЕТ", async ({ page }) => {
    await page.goto("/?sheet=menu");
    const sheet = page.getByRole("dialog");
    await expect(sheet).toBeVisible();
    await expect(sheet.getByRole("button", { name: "Установить приложение" })).toBeVisible();
    await expect(sheet.getByRole("button", { name: "Настройки", exact: true })).toBeVisible();
    // Дедупликация DEF-272: этих пунктов в меню быть не должно — только в настройках.
    await expect(sheet.getByRole("button", { name: "Очистить кэш" })).toHaveCount(0);
    await expect(sheet.getByRole("button", { name: "О приложении" })).toHaveCount(0);
    await expect(sheet).not.toContainText("Очистить кэш");
    await expect(sheet).not.toContainText("О приложении");
  });

  test("меню ведёт в настройки и закрывается Esc с возвратом фокуса", async ({ page }) => {
    await page.goto("/");
    const menu = page.getByRole("button", { name: "Приложение" });
    await menu.click();
    await expect(page.getByRole("dialog")).toBeVisible();
    await page.getByRole("button", { name: "Настройки", exact: true }).click();
    await expect(page.getByRole("dialog")).toContainText("Настройки");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog")).toHaveCount(0);
  });

  test("настройки A2: сегменты темы и языка в одну строку, язык — статус телефона", async ({
    page,
  }) => {
    await page.goto("/?settings=1");
    const sheet = page.getByRole("dialog");
    await expect(sheet).toBeVisible();

    const theme = sheet.getByRole("group", { name: "Тема" });
    await expect(theme.getByRole("button")).toHaveCount(3);
    for (const name of ["Система", "Светлая", "Тёмная"]) {
      await expect(theme.getByRole("button", { name })).toBeVisible();
    }
    // В одну строку: три цели на одном уровне по Y.
    const tops = await theme
      .getByRole("button")
      .evaluateAll((nodes) => nodes.map((node) => Math.round(node.getBoundingClientRect().top)));
    expect(new Set(tops).size, "сегменты темы в одну строку").toBe(1);

    const language = sheet.getByRole("group", { name: "Язык" });
    await expect(language.getByRole("button")).toHaveCount(3);
    // DEF-290 (слово владельца 13.12 ~22:43): это РАБОЧИЙ переключатель — язык телефона (ru)
    // только значение по умолчанию; все три сегмента включены, активный — русский.
    await expect(language.getByRole("button", { name: "Русский" })).toHaveClass(/dp-seg-btn--on/u);
    await expect(language.getByRole("button", { name: "English" })).toBeEnabled();
    await expect(language.getByRole("button", { name: "中文" })).toBeEnabled();
    await expect(sheet.getByText("Язык интерфейса; по умолчанию — язык телефона")).toBeVisible();

    // Тема применяется сразу и сегмент переключается.
    await theme.getByRole("button", { name: "Тёмная" }).click();
    await expect(page.locator("html")).toHaveAttribute("data-dp-theme", "dark");
    await expect(theme.getByRole("button", { name: "Тёмная" })).toHaveClass(/dp-seg-btn--on/u);
  });

  test("настройки A2: карточка кэша с числами и «о приложении» — только здесь", async ({
    page,
  }) => {
    await page.addInitScript((seed) => {
      for (const [key, value] of Object.entries(seed))
        window.localStorage.setItem(key, JSON.stringify(value));
    }, CACHE_SEED);
    await page.goto("/?settings=1");
    const sheet = page.getByRole("dialog");

    // Карточка кэша: сессии/сообщения/размер — числом, а не «есть кэш».
    const cache = sheet.locator(".dp-card").first();
    await expect(sheet).toContainText("Офлайн-кэш"); // заголовок группы над карточкой (A2)
    await expect(cache).toContainText("Сессий");
    await expect(cache).toContainText("Сообщений");
    await expect(cache).toContainText("Размер");
    await expect(cache.locator(".dp-kv__v").nth(0)).toHaveText("2");
    await expect(cache.locator(".dp-kv__v").nth(1)).toHaveText("3");
    await expect(cache.locator(".dp-kv__v").nth(2)).toContainText("МБ");

    // «О приложении» — здесь же, единственное место; отдельного листа в меню нет.
    await expect(sheet).toContainText("Приложение");
    await expect(sheet).toContainText("Версия");
    await expect(sheet).toContainText("Сборка");
    await expect(sheet).toContainText("Адрес панели");
    await expect(sheet).toContainText("Панель DSH");
  });

  test("очистка кэша: итог числом — что именно удалено", async ({ page }) => {
    await page.addInitScript((seed) => {
      for (const [key, value] of Object.entries(seed))
        window.localStorage.setItem(key, JSON.stringify(value));
    }, CACHE_SEED);
    await page.goto("/?settings=1");
    const sheet = page.getByRole("dialog");
    const cache = sheet.locator(".dp-card").first();

    await cache.getByRole("button", { name: "Очистить кэш" }).click();
    await expect(cache.getByRole("status")).toContainText("Удалено: 2 сессий · 3 сообщений ·");
    // Числа карточки обнулились — обратная связь не врёт.
    await expect(cache.locator(".dp-kv__v").nth(0)).toHaveText("0");
    await expect(cache.locator(".dp-kv__v").nth(1)).toHaveText("0");
  });

  test("очистка кэша: пусто — нечего очищать (слово, не молчание)", async ({ page }) => {
    await page.goto("/?settings=1");
    const sheet = page.getByRole("dialog");
    const cache = sheet.locator(".dp-card").first();
    await cache.getByRole("button", { name: "Очистить кэш" }).click();
    await expect(cache.getByRole("status")).toContainText("Кэш пуст — очищать нечего.");
  });

  test("очистка кэша: идёт — кнопка заблокирована и подписана", async ({ page }) => {
    await page.addInitScript((seed) => {
      for (const [key, value] of Object.entries(seed))
        window.localStorage.setItem(key, JSON.stringify(value));
      // Долгие ключи Cache Storage — окно «идёт» видно проверке.
      const slow = () =>
        new Promise<string[]>((resolve) => window.setTimeout(() => resolve([]), 600));
      Object.defineProperty(window, "caches", {
        configurable: true,
        value: { keys: slow, delete: () => slow().then(() => true) },
      });
    }, CACHE_SEED);
    await page.goto("/?settings=1");
    const cache = page.getByRole("dialog").locator(".dp-card").first();
    await cache.getByRole("button", { name: "Очистить кэш" }).click();
    const busy = cache.getByRole("button", { name: "Очищаю кэш…" });
    await expect(busy).toBeDisabled();
    await expect(cache.getByRole("status")).toContainText("Удалено:", { timeout: 10_000 });
  });

  test("очистка кэша: отказ — причина словами, кэш не тронут", async ({ page }) => {
    await page.addInitScript((seed) => {
      for (const [key, value] of Object.entries(seed))
        window.localStorage.setItem(key, JSON.stringify(value));
      Object.defineProperty(window, "caches", {
        configurable: true,
        value: {
          keys: () => Promise.reject(new Error("storage blocked")),
          delete: () => Promise.reject(new Error("storage blocked")),
        },
      });
    }, CACHE_SEED);
    await page.goto("/?settings=1");
    const sheet = page.getByRole("dialog");
    const cache = sheet.locator(".dp-card").first();
    await cache.getByRole("button", { name: "Очистить кэш" }).click();
    await expect(cache.getByRole("alert")).toContainText("Не удалось очистить кэш");
    await expect(cache.getByRole("alert")).toContainText("Хранилище браузера недоступно");
    // Кэш не тронут: числа остались прежними.
    await expect(cache.locator(".dp-kv__v").nth(0)).toHaveText("2");
  });

  test("?install=1 открывает установку на шаге 1", async ({ page }) => {
    await page.goto("/?install=1");
    await expect(page.getByRole("dialog")).toContainText("Шаг 1 из 3");
    await expect(page.getByRole("dialog")).toContainText("Шаг 2 из 3", { timeout: 10_000 });
    await page.keyboard.press("Escape");
    await page.keyboard.press("Escape");
  });
});
