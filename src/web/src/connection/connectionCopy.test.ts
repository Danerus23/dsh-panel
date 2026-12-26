// DEF-309: текст значка и popover — ПО СОСТОЯНИЮ (постановка §6, макет icon-states.html).
// Чистая функция без DOM: подменяем только слова и момент времени.

import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { connectionCopy } from "./connectionCopy";
import type { ConnectionSnapshot } from "./machine";
import { formatClock, makeT } from "../words";

const WORDS: Record<string, string> = {
  PhoneWebConnOnlineTitle: "Соединение успешно",
  PhoneWebConnOnlineBody:
    "Панель на связи, данные обновляются в реальном времени. Отправка задач доступна.",
  PhoneWebConnLostTitle: "Панель недоступна",
  PhoneWebConnLostBody:
    "Сеть есть, но панель не отвечает. Данные из кэша. Панель в локальной сети — вне дома она недоступна. Переподключение автоматически.",
  PhoneWebConnOfflineTitle: "Нет сети",
  PhoneWebConnOfflineBody:
    "Данные из кэша. Можно читать и писать в локальную очередь. Переподключение при появлении сети.",
  PhoneWebConnProbingTitle: "Проверка соединения…",
  PhoneWebConnProbingBody: "Проверка связи с панелью. Обычно занимает несколько секунд.",
  PhoneWebConnLastReply: "Последний отклик",
  PhoneWebConnJustNow: "только что",
  PhoneWebConnLastConnected: "Последнее соединение",
  PhoneWebDayToday: "Сегодня",
};

const t = makeT(WORDS);

/** Живые словари панели — чтобы мутация текста в JSON роняла named-тест, а не только e2e. */
const DICT = join(import.meta.dirname, "../../../DshPanel/Localization");
const PANEL = {
  ru: JSON.parse(readFileSync(join(DICT, "ru.json"), "utf8")) as Record<string, string>,
  en: JSON.parse(readFileSync(join(DICT, "en.json"), "utf8")) as Record<string, string>,
  zh: JSON.parse(readFileSync(join(DICT, "zh.json"), "utf8")) as Record<string, string>,
} as const;
const NOW = new Date(2026, 11, 15, 12, 0, 0).getTime();

function snap(
  status: ConnectionSnapshot["status"],
  lastConnectedAt: number | null,
): ConnectionSnapshot {
  return { status, network: status !== "OFFLINE", failures: 0, lastConnectedAt };
}

describe("DEF-309: значок говорит СОСТОЯНИЕМ, а не одним текстом", () => {
  it("четыре состояния — четыре разных заголовка и тона", () => {
    const online = connectionCopy(snap("ONLINE", NOW), t, "ru", NOW);
    const lost = connectionCopy(snap("PANEL_LOST", NOW), t, "ru", NOW);
    const offline = connectionCopy(snap("OFFLINE", NOW), t, "ru", NOW);
    const probing = connectionCopy(snap("PROBING", null), t, "ru", NOW);

    expect(online.tone).toBe("on");
    expect(lost.tone).toBe("lost");
    expect(offline.tone).toBe("off");
    expect(probing.tone).toBe("probe");

    expect(t(online.title)).toBe("Соединение успешно");
    expect(t(lost.title)).toBe("Панель недоступна");
    expect(t(offline.title)).toBe("Нет сети");
    expect(t(probing.title)).toBe("Проверка соединения…");

    expect(new Set([online.title, lost.title, offline.title, probing.title]).size).toBe(4);
    expect(t(online.body), "у ONLINE свой текст").toContain(
      "данные обновляются в реальном времени",
    );
    expect(t(lost.body), "у PANEL_LOST свой текст").toContain("Сеть есть, но панель не отвечает");
    expect(t(offline.body), "у OFFLINE свой текст").toContain("Данные из кэша");
    expect(t(lost.body), "без первого лица").toContain("Данные из кэша");
    expect(t(lost.body)).not.toContain("Работаю");
    expect(t(probing.body), "PROBING — простое про проверку связи").toContain(
      "Проверка связи с панелью",
    );
    expect(t(probing.body)).not.toMatch(/гистерезис|Кратковременно/u);
  });

  it("доступное имя значка (aria-label) меняется вместе с состоянием", () => {
    expect(connectionCopy(snap("ONLINE", NOW), t, "ru", NOW).aria).toBe("PhoneWebConnOnlineTitle");
    expect(connectionCopy(snap("PANEL_LOST", NOW), t, "ru", NOW).aria).toBe(
      "PhoneWebConnLostTitle",
    );
    expect(connectionCopy(snap("OFFLINE", NOW), t, "ru", NOW).aria).toBe(
      "PhoneWebConnOfflineTitle",
    );
    expect(connectionCopy(snap("PROBING", null), t, "ru", NOW).aria).toBe(
      "PhoneWebConnProbingTitle",
    );
  });

  it("ONLINE: последний отклик «только что», если он моложе минуты; иначе часы:минуты", () => {
    const fresh = connectionCopy(snap("ONLINE", NOW - 10_000), t, "ru", NOW);
    expect(fresh.metaLabel).toBe("PhoneWebConnLastReply");
    expect(fresh.meta).toBe("только что");

    const old = connectionCopy(snap("ONLINE", NOW - 5 * 60_000), t, "ru", NOW);
    expect(old.metaLabel).toBe("PhoneWebConnLastReply");
    expect(old.meta).toBe(formatClock(NOW - 5 * 60_000, "ru"));
    expect(old.meta).not.toBe("только что");
    expect(old.meta).toMatch(/\d{1,2}:\d{2}/u);
  });

  it("PANEL_LOST/OFFLINE: «Последнее соединение» — сегодня словом + часы, раньше — датой", () => {
    const last = new Date(2026, 11, 15, 10, 17, 0).getTime();
    const lost = connectionCopy(snap("PANEL_LOST", last), t, "ru", NOW);
    expect(lost.metaLabel).toBe("PhoneWebConnLastConnected");
    expect(lost.meta).toBe(`Сегодня ${formatClock(last, "ru")}`);

    const old = new Date(2026, 11, 1, 10, 17, 0).getTime();
    const offline = connectionCopy(snap("OFFLINE", old), t, "ru", NOW);
    expect(offline.metaLabel).toBe("PhoneWebConnLastConnected");
    expect(offline.meta).not.toBe(`Сегодня ${formatClock(old, "ru")}`);
    expect(offline.meta).toMatch(/\d{1,2}:\d{2}/u);
  });

  it("нет ни одного успеха / PROBING — строки времени нет вовсе (не выдумываем)", () => {
    expect(connectionCopy(snap("PANEL_LOST", null), t, "ru", NOW).metaLabel).toBeNull();
    expect(connectionCopy(snap("OFFLINE", null), t, "ru", NOW).metaLabel).toBeNull();
    const probing = connectionCopy(snap("PROBING", NOW), t, "ru", NOW);
    expect(probing.metaLabel).toBeNull();
    expect(probing.meta).toBe("");
  });
  it("DEF-317: PROBING — простое безличное тело во всех трёх словарях, без техжаргона", () => {
    const expected = {
      ru: "Проверка связи с панелью. Обычно занимает несколько секунд.",
      en: "Checking connection to the panel. Usually takes a few seconds.",
      zh: "正在检查与面板的连接，通常需要几秒钟。",
    } as const;
    const banned =
      /гистерезис|Кратковременно|провал|hysteresis|Briefly|flicker|迟滞|短暂|闪烁|Работаю|Working from cache|正在使用缓存/iu;
    for (const lang of ["ru", "en", "zh"] as const) {
      const tPanel = makeT(PANEL[lang]);
      const probing = connectionCopy(snap("PROBING", null), tPanel, lang, NOW);
      expect(probing.body, `${lang}: ключ тела PROBING`).toBe("PhoneWebConnProbingBody");
      expect(tPanel(probing.body), `${lang}: простое тело PROBING`).toBe(expected[lang]);
      expect(tPanel(probing.body), `${lang}: техжаргон/первое лицо`).not.toMatch(banned);
    }
  });

  it("DEF-317: PANEL_LOST — «Данные из кэша» без первого лица во всех словарях", () => {
    const facts = {
      ru: { likely: "Данные из кэша", bad: "Работаю из кэша" },
      en: { likely: "Data comes from cache", bad: "Working from cache" },
      zh: { likely: "数据来自缓存", bad: "正在使用缓存" },
    } as const;
    for (const lang of ["ru", "en", "zh"] as const) {
      const tPanel = makeT(PANEL[lang]);
      const lost = connectionCopy(snap("PANEL_LOST", NOW), tPanel, lang, NOW);
      const body = tPanel(lost.body);
      expect(body, `${lang}: факт из кэша`).toContain(facts[lang].likely);
      expect(body, `${lang}: без первого лица`).not.toContain(facts[lang].bad);
    }
  });

  it("DEF-317: все четыре тела popover — без техжаргона и первого лица (живые словари)", () => {
    const banned =
      /гистерезис|Кратковременно|провал|hysteresis|Briefly|flicker|迟滞|短暂|闪烁|Работаю|Working from cache|正在使用缓存/iu;
    for (const lang of ["ru", "en", "zh"] as const) {
      const tPanel = makeT(PANEL[lang]);
      for (const status of ["ONLINE", "PANEL_LOST", "OFFLINE", "PROBING"] as const) {
        const body = tPanel(connectionCopy(snap(status, NOW), tPanel, lang, NOW).body);
        expect(body, `${lang}.${status}: техжаргон/первое лицо`).not.toMatch(banned);
      }
    }
  });
});
