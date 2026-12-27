// DEF-188 (волна долгов, t5): ПОСЛЕ «СОХРАНИТЬ» ПРАВКИ ФОТО-ПУНКТА ВИДНО ОЖИДАНИЕ.
//
// Почему проверка здесь, а не только e2e: слово ожидания — DOM-состояние панели очереди. В e2e
// медленный prompt пришлось бы изображать задержкой стенда, а здесь ожидание задаётся ровно тем
// состоянием, в котором его показывает хук (`edit.savingId`), и мутация «убрать строку» видна сразу.
//
// Что закреплено:
//   1) ПОКА дверь не ответила — в панели очереди стоит слово t2 `PhoneWebQueueSaving` («Сохранение…»),
//      `role="status"` (60-states.md §8: ARIA22) и `data-queue-saving` с id пункта; старый фото-пункт
//      при этом НА МЕСТЕ — очередь не пустеет и не теряет пункт до успеха prompt;
//   2) ответ — исход на том же месте, слово ожидания снято (пустого места нет ни до, ни после);
//   3) отказ калитки (`savingId` снят, очередь не тронута): старый пункт остаётся — то же время, тот
//      же кадр; отказа под очередью нет, его слова лист показывает в своём слоте.
//
// Мутация «убрать ожидание» (снять блок `edit.savingId !== null` в QueueSection.tsx) роняет первый
// named-тест: `data-queue-saving` не находится.

import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { QueueSection } from "./QueueSection";
import { makeT } from "../words";
import type { QueueItem, QueueView } from "../model/queue";
import type { QueueApi } from "../hooks/useQueue";
import type { EditApi, RemoveApi, SteerApi } from "../hooks/useQueueRemove";

const t = makeT({
  PhoneWebQueueTitle: "Очередь",
  PhoneWebQueueNext: "Следующее",
  PhoneWebQueuePhoto: "Фото",
  PhoneWebQueueChip: "В очереди",
  PhoneWebInboxFormat: "В очереди: {0}",
  PhoneWebQueueRemove: "Убрать",
  PhoneWebQueueEdit: "Изменить",
  PhoneWebSteer: "Отправить в текущий ход",
  PhoneWebPhotoCounterFormat: "{0} из {1}",
  PhoneWebQueueSaving: "Сохранение…",
});

/** id вложения в форме двери (`sha256:` + 64 hex) — иначе модель отбросила бы фото. */
const PHOTO_ID = `sha256:${"a".repeat(64)}`;

function photoItem(): QueueItem {
  return {
    id: "item-photo",
    text: "",
    chars: 0,
    placement: null,
    createdAt: 1_700_000_000_000,
    attachments: [{ id: PHOTO_ID, mediaType: "image/jpeg", bytes: 1234 }],
  };
}

function queueApi(view: QueueView): QueueApi {
  return { view, refresh: () => undefined, drop: () => undefined, replaceText: () => undefined };
}

const removeApi: RemoveApi = {
  asking: null,
  removing: null,
  outcome: { kind: "none" },
  ask: () => undefined,
  keep: () => undefined,
  confirm: () => undefined,
  retry: () => undefined,
};

const steerApi: SteerApi = {
  busy: false,
  steerId: null,
  outcome: { kind: "none" },
  clear: () => undefined,
  steer: () => undefined,
  retry: () => undefined,
};

function editApi(over: Partial<EditApi> = {}): EditApi {
  return {
    busy: false,
    savingId: null,
    outcome: { kind: "none" },
    clear: () => undefined,
    save: () => undefined,
    retry: () => undefined,
    ...over,
  };
}

let host: HTMLDivElement;
let root: Root;
let fetchBefore: typeof globalThis.fetch;

/** Пункт рендерится с фото — дверь вложения здесь не нужна: запрос «висит», как медленный prompt. */
function render(item: QueueItem, edit: EditApi): void {
  const view: QueueView = {
    status: "ok",
    items: [item],
    total: 1,
    shown: 1,
    hasMore: false,
  };
  act(() => {
    root.render(
      <QueueSection
        t={t}
        lang="ru"
        sessionId="session-test"
        queue={queueApi(view)}
        remove={removeApi}
        steer={steerApi}
        edit={edit}
        canSteer={false}
        onEditRequest={() => undefined}
        idPrefix="dp-test"
        open
        onOpenChange={() => undefined}
        onCopy={() => undefined}
      />,
    );
  });
}

function savingWord(): HTMLElement | null {
  return document.querySelector<HTMLElement>(".dp-queue-panel [data-queue-saving]");
}

beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  // Миниатюра фото читает дверь вложения — в проверке она не отвечает: ждём, как медленный prompt.
  fetchBefore = globalThis.fetch;
  globalThis.fetch = (() => new Promise<Response>(() => undefined)) as typeof globalThis.fetch;
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
});

afterEach(() => {
  act(() => root.unmount());
  host.remove();
  document.body.innerHTML = "";
  globalThis.fetch = fetchBefore;
});

describe("DEF-188: ожидание после «Сохранить» правки фото-пункта", () => {
  it("после «Сохранить» видно ожидание до ответа двери, затем на его месте исход", () => {
    const item = photoItem();
    render(item, editApi({ busy: true, savingId: item.id }));

    const saving = savingWord();
    expect(saving, "слово ожидания стоит на месте строки исхода").not.toBeNull();
    expect(saving!.textContent).toBe("Сохранение…");
    expect(saving!.getAttribute("role"), "читалка слышит ожидание без фокуса (ARIA22)").toBe(
      "status",
    );
    expect(
      saving!.getAttribute("data-queue-saving"),
      "слово называет пункт, который сохраняется",
    ).toBe(item.id);
    // Пока prompt не ответил, очередь НЕ пуста: старый пункт на месте (его уберёт только успех).
    expect(document.querySelector(`.dp-queue-item[data-item="${item.id}"]`)).not.toBeNull();
    expect(document.body.textContent).toContain("Фото");

    // Ответ пришёл — слово ожидания снято, в том же месте исход (пустого места нет).
    render(item, editApi({ outcome: { kind: "done", words: "Пункт поставлен заново." } }));
    expect(savingWord(), "после ответа ожидания нет").toBeNull();
    expect(document.querySelector(".dp-queue-panel .dp-status")?.textContent).toBe(
      "Пункт поставлен заново.",
    );
  });

  it("отказ: старый пункт остаётся в очереди, ожидание снято, под очередью отказа нет", () => {
    const item = photoItem();
    render(item, editApi({ busy: true, savingId: item.id }));
    const time = document
      .querySelector(`.dp-queue-item[data-item="${item.id}"] .dp-queue-time`)
      ?.textContent?.trim();
    expect(time, "у старого пункта есть время").toBeTruthy();

    // Отказ калитки: хук снимает savingId и НЕ трогает очередь — старый пункт на месте.
    // Слова отказа живут в слоте листа (его держит экран), а не под очередью.
    render(item, editApi());
    expect(savingWord(), "ожидание снято").toBeNull();
    const row = document.querySelector<HTMLElement>(`.dp-queue-item[data-item="${item.id}"]`);
    expect(row, "старый фото-пункт на месте").not.toBeNull();
    expect(row!.querySelector(".dp-queue-time")?.textContent?.trim(), "его время не тронуто").toBe(
      time,
    );
    expect(
      row!.querySelector(".dp-queue-thumb")?.getAttribute("aria-label"),
      "кадр пункта тот же",
    ).toBe("1 из 1");
    expect(document.querySelectorAll(".dp-queue-item"), "очередь не изменилась").toHaveLength(1);
    expect(
      document.querySelector(".dp-queue-panel .dp-status"),
      "отказ не дублируется под очередью",
    ).toBeNull();
  });
});
