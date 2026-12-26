// Очередь: разбор D4 по белому списку, лимит 20, метки места, «пусто ≠ не прочиталась ≠ не открыта».

import { describe, expect, it } from "vitest";
import { QUEUE_LIMIT } from "../config";
import {
  isAttachment,
  isTruncated,
  parseQueue,
  parseQueueItem,
  placementKey,
  withoutItem,
  withText,
  queueScreen,
  queueDoorOrder,
  formatQueueTime,
  hasPhotos,
} from "./queue";

function item(over: Record<string, unknown> = {}) {
  return { id: "item-1", text: "первое", chars: 6, placement: "queued", ...over };
}

describe("пункт очереди", () => {
  it("id не по форме — пункт отбрасывается (это поломка, а не пункт)", () => {
    expect(parseQueueItem(item({ id: "с пробелом" }))).toBeNull();
    expect(parseQueueItem(item({ id: "" }))).toBeNull();
    expect(parseQueueItem(item())).not.toBeNull();
  });

  it("чужие поля не читаются: в модели только id, text, chars, placement, createdAt, attachments", () => {
    const parsed = parseQueueItem(
      item({ source: { kind: "user" }, role: "user", content: [{ type: "text" }], rpcId: "rpc-9" }),
    );
    expect(Object.keys(parsed!).sort()).toEqual([
      "attachments",
      "chars",
      "createdAt",
      "id",
      "placement",
      "text",
    ]);
    expect(JSON.stringify(parsed)).not.toContain("rpc-9");
  });

  it("неизвестное место — без метки, а не выдуманная", () => {
    expect(parseQueueItem(item({ placement: "later" }))!.placement).toBeNull();
    expect(placementKey(null)).toBeNull();
    expect(placementKey("queued")).toBe("PhoneWebPlacementQueued");
    expect(placementKey("steering")).toBe("PhoneWebPlacementSteering");
  });

  it("превью не удлиняется и не режется повторно: «…» с конца видно", () => {
    const long = `${"я".repeat(299)}…`;
    expect(parseQueueItem(item({ text: long, chars: 1500 }))!.text).toBe(long);
    expect(isTruncated(parseQueueItem(item({ text: long, chars: 1500 }))!)).toBe(true);
  });

  it("пункт без текста — вложение, и его длина 0", () => {
    const attachment = parseQueueItem(item({ text: "", chars: 0 }))!;
    expect(isAttachment(attachment)).toBe(true);
    expect(isTruncated(attachment)).toBe(false);
  });
});

describe("ответ D4", () => {
  it("ok: числа и пункты, порядок — как отдала дверь (steering первый)", () => {
    const view = parseQueue({
      ok: true,
      state: "ok",
      sessionId: "session-1",
      total: 2,
      shown: 2,
      hasMore: false,
      items: [
        item({ id: "s-1", placement: "steering", text: "в текущий ход" }),
        item({ id: "q-1", placement: "queued", text: "следующим ходом" }),
      ],
    });
    expect(view.status).toBe("ok");
    if (view.status !== "ok") return;
    expect(view.items.map((entry) => entry.id)).toEqual(["s-1", "q-1"]);
    expect(view.total).toBe(2);
    expect(view.hasMore).toBe(false);
  });

  it("больше 20 пунктов не берём и честно говорим «показаны первые N из M»", () => {
    const items = Array.from({ length: 25 }, (_, index) => item({ id: `item-${index}` }));
    const view = parseQueue({ state: "ok", total: 45, shown: 25, hasMore: true, items });
    expect(view.status).toBe("ok");
    if (view.status !== "ok") return;
    expect(view.items).toHaveLength(QUEUE_LIMIT);
    expect(view.hasMore).toBe(true);
    expect(view.total).toBe(45);
  });

  it("пусто, «не открыта» и «не прочиталась» — три разных ответа", () => {
    const empty = parseQueue({ state: "ok", total: 0, shown: 0, hasMore: false, items: [] });
    expect(empty.status).toBe("ok");

    const noLive = parseQueue({ state: "no-live", message: "Сессия сейчас не открыта" });
    expect(noLive.status).toBe("no-live");
    expect(noLive.status === "no-live" && noLive.message).toBe("Сессия сейчас не открыта");

    expect(parseQueue({ state: "unreadable" }).status).toBe("unreadable");
    expect(parseQueue(null).status).toBe("unreadable");
  });

  it("ok без items — это пустая очередь, а не «не прочиталась»", () => {
    expect(parseQueue({ state: "ok", total: 0, shown: 0, hasMore: false }).status).toBe("ok");
  });
});

describe("убрали пункт (без ожидания D4)", () => {
  const view = parseQueue({
    state: "ok",
    total: 2,
    shown: 2,
    hasMore: false,
    items: [item({ id: "a" }), item({ id: "b" })],
  });

  it("пункт исчез, «в очереди» уменьшилось на один", () => {
    const next = withoutItem(view, "a");
    expect(next.status).toBe("ok");
    if (next.status !== "ok") return;
    expect(next.items.map((entry) => entry.id)).toEqual(["b"]);
    expect(next.total).toBe(1);
    expect(next.shown).toBe(1);
  });

  it("чужой id и не-ok состояние ничего не меняют", () => {
    expect(withoutItem(view, "чужой")).toBe(view);
    const noLive = parseQueue({ state: "no-live" });
    expect(withoutItem(noLive, "a")).toBe(noLive);
  });
});

// ── S3b-UI (t9): время с секундами, порядок экрана, правка ─────────────────────────────────────

const photo = (n: number) => ({
  id: `sha256:${n.toString(16).padStart(64, "0")}`,
  mediaType: "image/jpeg",
  bytes: 1024,
});

describe("время, порядок и правка пункта", () => {
  it("время с СЕКУНДАМИ: ru/en/zh и пустая строка, если времени нет", () => {
    // 14.11.2026 21:31:07 MSK = 1794655867000 мс.
    const at = 1794655867000;
    expect(formatQueueTime(at, "ru")).toContain(":07");
    expect(formatQueueTime(at, "en")).toMatch(/\d{2}:\d{2}:07/u);
    expect(formatQueueTime(at, "zh")).toMatch(/\d{2}:\d{2}:07/u);
    // Год в строке не печатается (очередь живёт часы, а строка узкая — t4 §2.2).
    expect(formatQueueTime(at, "ru")).not.toContain("2026");
    // Времени нет — строки НЕТ: выдуманное время запрещено.
    expect(formatQueueTime(null, "ru")).toBe("");
    expect(formatQueueTime(0, "ru")).toBe("");
    expect(formatQueueTime(Number.NaN, "ru")).toBe("");
  });

  it("createdAt из двери: число → время, null/мусор → null", () => {
    expect(parseQueueItem(item({ createdAt: 1794655867000 }))!.createdAt).toBe(1794655867000);
    expect(parseQueueItem(item({ createdAt: null }))!.createdAt).toBeNull();
    expect(parseQueueItem(item({}))!.createdAt).toBeNull();
    expect(parseQueueItem(item({ createdAt: -5 }))!.createdAt).toBeNull();
    expect(parseQueueItem(item({ createdAt: "вчера" }))!.createdAt).toBeNull();
  });

  it("фото пункта: годный id берётся, мусор и лишнее — нет", () => {
    const parsed = parseQueueItem(
      item({ attachments: [photo(1), { id: "не-id" }, null, photo(2)] }),
    )!;
    expect(parsed.attachments.map((each) => each.id)).toEqual([photo(1).id, photo(2).id]);
    expect(parsed.attachments[0]?.mediaType).toBe("image/jpeg");
    expect(hasPhotos(parsed)).toBe(true);
    expect(hasPhotos(parseQueueItem(item())!)).toBe(false);
  });

  it("ПОРЯДОК: первый к отправке — внизу; он же в «Следующем» и НЕ повторяется в списке", () => {
    const door = [
      parseQueueItem(item({ id: "first" }))!,
      parseQueueItem(item({ id: "second" }))!,
      parseQueueItem(item({ id: "third" }))!,
    ];
    const screen = queueScreen(door);
    expect(screen.next!.id, "«Следующее» — первый к отправке из двери").toBe("first");
    expect(
      screen.rest.map((each) => each.id),
      "новые сверху, список убывает снизу",
    ).toEqual(["third", "second"]);
    // Обратная операция — тот же порядок, что у двери.
    expect(queueDoorOrder(screen.next, screen.rest).map((each) => each.id)).toEqual([
      "first",
      "second",
      "third",
    ]);
    expect(queueScreen([]).next).toBeNull();
  });

  it("правка меняет ТОЛЬКО текст: id, место и время остаются", () => {
    const view = parseQueue({
      state: "ok",
      total: 1,
      shown: 1,
      items: [item({ id: "item-1", text: "старое", chars: 6, createdAt: 1794655867000 })],
    });
    const next = withText(view, "item-1", "новое слово");
    if (next.status !== "ok") throw new Error("вид очереди не собрался");
    expect(next.items[0]?.text).toBe("новое слово");
    expect(next.items[0]?.chars).toBe("новое слово".length);
    expect(next.items[0]?.createdAt).toBe(1794655867000);
    expect(next.items[0]?.id).toBe("item-1");
    // Чужой id — вид не меняется вовсе (объект тот же).
    expect(withText(view, "нет-такого", "x")).toBe(view);
  });
});
