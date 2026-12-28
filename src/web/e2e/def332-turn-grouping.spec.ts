import { expect, test } from "@playwright/test";

// DEF-332 (волна 27.12): открытие/переподключение в середине длинного хода. Снимок может прийти
// БЕЗ записи `turn` (окно движка/обрезка отрезали шапку) — тогда размышления и вызовы всё равно
// идут в ОДИН «ход-продолжение», а не сыплются одиночными «Выполняет:…» и одиночным
// ReasoningBlock. Синтетическая шапка `partial:true` (C#-часть t1) говорит «начало не загружено»,
// `turn:0` не показывается как «Ход 0»; `turn-end` закрывает продолжение и даёт номер.
//
// Снимок и переподключение подаём сами (route) — так известен порядок: стенд `session-empty`
// отдаёт пустой снимок, а нам нужен именно снимок с середины хода и второй поток-переподключение.

const T = 1766700000000;
const HEADERS = {
  "Content-Type": "text/event-stream; charset=utf-8",
  "Cache-Control": "no-store",
};
const sse = (event: string, data: unknown): string =>
  `event: ${event}\ndata: ${JSON.stringify(data)}\n\n`;
const snapshot = (records: unknown[]) => ({
  header: { id: "session-empty", createdAt: T, title: "Середина хода" },
  cursor: 15,
  hasMore: false,
  records,
  assistantDraft: null,
});

/** Записи середины хода: шапки `turn` нет — только размышление и вызов с исходом. */
const MID_TURN = [
  { type: "reasoning", seq: 11, time: T + 1000, text: "Сверяю дубли после переподключения." },
  { type: "tool-call", seq: 12, time: T + 2000, name: "pwsh", callId: "c1" },
  { type: "tool-result", seq: 13, time: T + 3000, callId: "c1", failed: false },
];

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
});

test("DEF-332: переподключение посреди хода — один ход-продолжение, размышления и вызовы внутри", async ({
  page,
}) => {
  let connections = 0;
  // Второе соединение (переподключение) держим до конца проверок первого снимка.
  const gate: { release: (() => void) | null } = { release: null };
  await page.route("**/api/phone/live**", async (route) => {
    connections += 1;
    if (connections === 1) {
      await route.fulfill({
        status: 200,
        headers: HEADERS,
        body: sse("snapshot", snapshot(MID_TURN)),
      });
      return;
    }
    await new Promise<void>((resolve) => {
      gate.release = resolve;
    });
    // Переподключение: калитка шлёт синтетическую шапку `partial:true` с номером хода,
    // те же записи середины хода, готовый отчёт и конец хода.
    await route.fulfill({
      status: 200,
      headers: HEADERS,
      body: sse(
        "snapshot",
        snapshot([
          { type: "turn", seq: 10, time: T, turn: 7, partial: true },
          ...MID_TURN,
          {
            type: "assistant",
            seq: 14,
            time: T + 4000,
            text: "Готовый отчёт после переподключения.",
          },
          { type: "turn-end", seq: 15, time: T + 42000, turn: 7, ok: true, reason: "completed" },
        ]),
      ),
    });
  });

  await page.goto("/?session=session-empty");

  // Первый снимок — БЕЗ записи `turn`: ОДИН блок (ход-продолжение), а не одиночные чипы.
  await expect(page.locator(".dp-turn-block")).toHaveCount(1);
  await expect(page.locator(".dp-turn-name")).toHaveText("Ход-продолжение");
  await expect(page.locator(".dp-turn-details")).toHaveAttribute("open", "");
  // Размышления — свёрнутый блок ВНУТРИ хода (не одиночная строка).
  await expect(page.locator(".dp-turn-block .dp-think")).toHaveCount(1);
  await expect(page.locator(".dp-think")).not.toHaveAttribute("open", "");
  await expect(page.locator(".dp-think-name")).toHaveText("Размышления");
  // Вызовы — группа, а не сырой чип «Выполняет: …».
  await expect(page.locator(".dp-tg-name")).toHaveText("pwsh ×1");
  await expect(page.locator(".dp-tg-state")).toHaveText("готово");
  await expect(page.locator(".dp-feed .dp-tool")).toHaveCount(0);
  expect(await page.locator(".dp-feed").innerText()).not.toContain("Выполняет:");

  // Отпускаем переподключение.
  await expect.poll(() => gate.release !== null, { timeout: 10_000 }).toBe(true);
  gate.release!();

  // partial-шапка → «Ход 7» с пометкой «Начало не загружено»; turn-end закрыл ход, отчёт снаружи.
  await expect(page.locator(".dp-turn-name")).toHaveText("Ход 7");
  await expect(page.locator(".dp-turn-partial")).toHaveText("Начало не загружено");
  await expect(page.locator(".dp-turn-details")).not.toHaveAttribute("open", "");
  await expect(page.locator(".dp-think")).toHaveCount(1);
  await expect(page.locator(".dp-think")).not.toHaveAttribute("open", "");
  await expect(page.getByText("Готовый отчёт после переподключения.")).toBeVisible();
  await expect(page.locator(".dp-feed .dp-tool")).toHaveCount(0);
  // Механика хода — внутри свёртки: раскрываем и видим группу.
  await page.locator(".dp-turn-sum").click();
  await expect(page.locator(".dp-tg-name")).toHaveText("pwsh ×1");
});
