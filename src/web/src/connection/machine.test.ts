// DEF-309: машина соединения — матрица §5 юнитом. Без сети, диска и сна: чистая функция.
// Тест обязан краснеть на мутациях: «один провал = PANEL_LOST» (гистерезис) и «вернуть
// onLine-детект» (L1 заменяет L2) — обе ломают эти переходы, а не только e2e.

import { describe, expect, it } from "vitest";
import {
  LOST_BACKOFF_MS,
  ONLINE_ACTIVE_DELAY_MS,
  ONLINE_HIDDEN_DELAY_MS,
  PANEL_LOST_AFTER_FAILURES,
  PROBING_RETRY_MS,
  initialConnectionState,
  nextProbeDelayMs,
  reduceConnection,
  writesAllowed,
  type ConnectionSnapshot,
  type ConnectionStatus,
} from "./machine";

const NOW = 1_765_000_000_000;

function state(
  status: ConnectionStatus,
  network: boolean,
  failures = 0,
  lastConnectedAt: number | null = null,
): ConnectionSnapshot {
  return { status, network, failures, lastConnectedAt };
}

describe("DEF-309: матрица состояний §5", () => {
  it("1/3: сеть есть + проба OK → ONLINE и запоминает время отклика", () => {
    const next = reduceConnection(initialConnectionState(true, null), {
      type: "probe",
      ok: true,
      at: NOW,
    });
    expect(next.status).toBe("ONLINE");
    expect(next.lastConnectedAt).toBe(NOW);
    expect(next.failures).toBe(0);
  });

  it("2/4: мобильная сеть/домашняя сеть без панели — 2 провала подряд → PANEL_LOST (не ONLINE)", () => {
    let next = initialConnectionState(true, null);
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW });
    expect(next.status).toBe("PROBING");
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW });
    expect(next.status).toBe("PANEL_LOST");
    expect(next.network, "L1 есть — сеть устройства не пропала").toBe(true);
  });

  it("5: сети нет (L1=false) → OFFLINE сразу, без проб и без гистерезиса", () => {
    const next = reduceConnection(state("ONLINE", true, 0, NOW), { type: "l1", online: false });
    expect(next.status).toBe("OFFLINE");
    expect(next.network).toBe(false);
  });

  it("6: ONLINE → панель пропала → PANEL_LOST после порога провалов", () => {
    let next = state("ONLINE", true, 0, NOW);
    for (let i = 0; i < PANEL_LOST_AFTER_FAILURES; i += 1) {
      next = reduceConnection(next, { type: "probe", ok: false, at: NOW });
    }
    expect(next.status).toBe("PANEL_LOST");
  });

  it("7: PANEL_LOST + один успешный отклик → ONLINE сразу (без второго подтверждения)", () => {
    const next = reduceConnection(state("PANEL_LOST", true, 2, NOW - 60_000), {
      type: "probe",
      ok: true,
      at: NOW,
    });
    expect(next.status).toBe("ONLINE");
    expect(next.lastConnectedAt).toBe(NOW);
    expect(next.failures).toBe(0);
  });

  it("8: OFFLINE + сеть вернулась → PROBING, затем ONLINE по успеху пробы", () => {
    let next = reduceConnection(state("OFFLINE", false), { type: "l1", online: true });
    expect(next.status).toBe("PROBING");
    expect(next.network).toBe(true);
    next = reduceConnection(next, { type: "probe", ok: true, at: NOW });
    expect(next.status).toBe("ONLINE");
  });

  it("13: панель перезапустилась — краткий провал не роняет ONLINE, успех возвращает сразу", () => {
    let next = state("ONLINE", true, 0, NOW - 10_000);
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW });
    expect(next.status, "один провал — ещё не потеря").toBe("ONLINE");
    next = reduceConnection(next, { type: "probe", ok: true, at: NOW + 4_000 });
    expect(next.status).toBe("ONLINE");
    expect(next.failures).toBe(0);
  });

  it("поздний ответ пробы в OFFLINE ничего не меняет", () => {
    const offline = state("OFFLINE", false, 0, NOW);
    expect(reduceConnection(offline, { type: "probe", ok: true, at: NOW })).toBe(offline);
    expect(reduceConnection(offline, { type: "probe", ok: false, at: NOW })).toBe(offline);
  });

  it("последнее соединение переживает провалы (не стирается)", () => {
    let next = state("ONLINE", true, 0, NOW);
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW + 1 });
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW + 2 });
    expect(next.status).toBe("PANEL_LOST");
    expect(next.lastConnectedAt).toBe(NOW);
  });
});

describe("DEF-309: гистерезис", () => {
  it("один провал при ONLINE НЕ переводит в PANEL_LOST (флак не мигает значком)", () => {
    const next = reduceConnection(state("ONLINE", true, 0, NOW), {
      type: "probe",
      ok: false,
      at: NOW,
    });
    expect(next.status).toBe("ONLINE");
    expect(next.failures).toBe(1);
  });

  it("второй провал подряд переводит ONLINE→PANEL_LOST", () => {
    const first = reduceConnection(state("ONLINE", true, 0, NOW), {
      type: "probe",
      ok: false,
      at: NOW,
    });
    const second = reduceConnection(first, { type: "probe", ok: false, at: NOW + 4_000 });
    expect(second.status).toBe("PANEL_LOST");
  });

  it("успех между провалами сбрасывает счётчик — флак не копится", () => {
    let next = reduceConnection(state("ONLINE", true, 0, NOW), {
      type: "probe",
      ok: false,
      at: NOW,
    });
    next = reduceConnection(next, { type: "probe", ok: true, at: NOW + 1_000 });
    expect(next.failures).toBe(0);
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW + 5_000 });
    expect(next.status, "после успеха снова нужны два провала").toBe("ONLINE");
  });

  it("PROBING: первый провал оставляет PROBING, второй даёт PANEL_LOST", () => {
    let next = initialConnectionState(true, null);
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW });
    expect(next.status).toBe("PROBING");
    expect(next.failures).toBe(1);
    next = reduceConnection(next, { type: "probe", ok: false, at: NOW + 2_000 });
    expect(next.status).toBe("PANEL_LOST");
  });

  it("уход в OFFLINE сбрасывает счётчик провалов", () => {
    const next = reduceConnection(state("PANEL_LOST", true, 5, NOW), { type: "l1", online: false });
    expect(next.status).toBe("OFFLINE");
    expect(next.failures).toBe(0);
  });
});

describe("DEF-309: каденс heartbeat (вердикт 5)", () => {
  it("ONLINE: активный экран 4 с, скрытый 15 с", () => {
    const online = state("ONLINE", true, 0, NOW);
    expect(nextProbeDelayMs(online, false)).toBe(ONLINE_ACTIVE_DELAY_MS);
    expect(nextProbeDelayMs(online, true)).toBe(ONLINE_HIDDEN_DELAY_MS);
    expect(ONLINE_ACTIVE_DELAY_MS).toBeGreaterThanOrEqual(3_000);
    expect(ONLINE_ACTIVE_DELAY_MS).toBeLessThanOrEqual(5_000);
    expect(ONLINE_HIDDEN_DELAY_MS).toBe(15_000);
  });

  it("PANEL_LOST: отступ 2 → 5 → 10 с и дальше 10 с", () => {
    expect(nextProbeDelayMs(state("PANEL_LOST", true, 2), false)).toBe(LOST_BACKOFF_MS[0]);
    expect(nextProbeDelayMs(state("PANEL_LOST", true, 3), false)).toBe(LOST_BACKOFF_MS[1]);
    expect(nextProbeDelayMs(state("PANEL_LOST", true, 4), false)).toBe(LOST_BACKOFF_MS[2]);
    expect(nextProbeDelayMs(state("PANEL_LOST", true, 99), false)).toBe(10_000);
    expect([...LOST_BACKOFF_MS]).toEqual([2_000, 5_000, 10_000]);
  });

  it("OFFLINE — таймера нет (ждём событие сети), PROBING — повтор через 2 с", () => {
    expect(nextProbeDelayMs(state("OFFLINE", false), false)).toBeNull();
    expect(nextProbeDelayMs(state("PROBING", true), false)).toBe(PROBING_RETRY_MS);
    expect(PROBING_RETRY_MS).toBe(2_000);
  });
});

describe("DEF-309: запись в панель только при ONLINE", () => {
  it("ONLINE — можно; PANEL_LOST/OFFLINE/PROBING — нельзя", () => {
    expect(writesAllowed("ONLINE")).toBe(true);
    expect(writesAllowed("PANEL_LOST")).toBe(false);
    expect(writesAllowed("OFFLINE")).toBe(false);
    expect(writesAllowed("PROBING")).toBe(false);
  });
});
