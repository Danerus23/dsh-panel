// DEF-188 (волна долгов, t5): СЛОВО ОЖИДАНИЯ ВИДНО В ЛИСТЕ ПРАВКИ ПОСЛЕ «СОХРАНИТЬ».
//
// Почему именно лист: портал листа (`.dp-sheet-root`, z-index 40) со скримом закрывает панель
// очереди, пока человек ждёт ответа двери на «Сохранить». Видимая поверхность ожидания — слот
// исхода этого же листа (`role="status"`): пока `panel.saving`, там `PhoneWebQueueSaving` («Сохранение…»),
// а после ответа/отказа слово уступает место исходу. До t5 единственным признаком была погашенная
// кнопка «Сохранить» — слов ожидания не было вовсе (`60-states.md` §2а).
//
// Мутация «убрать слово из листа» (снять ветку `panel.saving` в слоте QueueEditSheet) роняет
// named-тест: слот пуст, `Сохранение…` не находится.

import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { TaskComposer, type EditPanel } from "./TaskComposer";
import { makeT } from "../words";
import type { DraftApi } from "../hooks/useDraft";

const t = makeT({
  PhoneWebQueueEditLabel: "Правка пункта",
  PhoneWebTaskCounterFormat: "{0} / 4000",
  PhoneWebQueueCancel: "Отмена",
  PhoneWebQueueSave: "Сохранить",
  PhoneWebQueueSaving: "Сохранение…",
  PhoneWebTaskTitle: "Задача агенту",
  PhoneWebTaskSend: "Отправить задачу",
  PhoneWebPhotoCounterFormat: "{0} из {1}",
  PhoneWebEditDiscardAsk: "Выйти без сохранения?",
  PhoneWebEditDiscardYes: "Выйти",
});

/** id вложения в форме двери (`sha256:` + 64 hex) — фото-пункт правки, как на экране. */
const PHOTO_ID = `sha256:${"b".repeat(64)}`;

/** Композер в режиме правки до тела не доходит — доводы нужны только чтобы типы сошлись. */
function draftApi(): DraftApi {
  return {
    text: "",
    setText: () => undefined,
    requestId: "",
    restored: false,
    unavailable: false,
    discard: () => undefined,
    takeAttempt: () => ({ text: "", requestId: "" }),
    renewAttempt: () => undefined,
    clearOnAccepted: () => undefined,
    holdAttempt: () => undefined,
    restoreAttempt: () => undefined,
  };
}

function editPanel(over: Partial<EditPanel> = {}): EditPanel {
  return {
    sessionId: "session-test",
    itemId: "item-photo",
    text: "Старый текст фото-пункта.",
    photos: [{ id: PHOTO_ID, mediaType: "image/jpeg" }],
    refusal: "",
    saving: false,
    onSave: () => undefined,
    onCancel: () => undefined,
    ...over,
  };
}

let host: HTMLDivElement;
let root: Root;
let fetchBefore: typeof globalThis.fetch;

/** Лист правки рендерится тем же путём, что на экране: `TaskComposer` с доводом `edit`. */
function render(panel: EditPanel): void {
  act(() => {
    root.render(
      <TaskComposer
        t={t}
        idPrefix="dp-session"
        headingLevel={2}
        headingKey="PhoneWebTaskTitle"
        note={null}
        draft={draftApi()}
        sending={false}
        status={{ words: "", tone: "quiet", inbox: null }}
        onSend={() => undefined}
        primaryLabel="PhoneWebTaskSend"
        stop={null}
        photo={null}
        edit={panel}
      />,
    );
  });
}

function slot(): HTMLElement | null {
  return document.querySelector<HTMLElement>(".dp-edit-sheet .dp-composer-slot");
}

beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  // jsdom без `pretendToBeVisual` не даёт rAF — лист ставит фокус в поле следующим кадром.
  window.requestAnimationFrame = ((callback: FrameRequestCallback) =>
    window.setTimeout(() => callback(0), 0)) as typeof window.requestAnimationFrame;
  window.cancelAnimationFrame = ((handle: number) =>
    window.clearTimeout(handle)) as typeof window.cancelAnimationFrame;
  // Кадры фото читает дверь вложения; здесь она не отвечает — ждёт, как медленный prompt.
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

describe("DEF-188: слово ожидания в листе правки фото-пункта", () => {
  it("после «Сохранить» видно ожидание до ответа двери; по ответу слово снято", () => {
    render(editPanel({ saving: true }));

    const status = slot();
    expect(status, "слот исхода листа на месте").not.toBeNull();
    expect(status!.textContent, "слово ожидания из t2 — в видимой поверхности листа").toBe(
      "Сохранение…",
    );
    expect(status!.getAttribute("role"), "читалка слышит смену состояния без фокуса").toBe(
      "status",
    );
    expect(status!.classList.contains("dp-composer-slot-danger"), "ожидание — не отказ").toBe(
      false,
    );
    // Пока ждём, «Сохранить» погашена (второе нажатие не шлёт вторую правку) — и слово стоит рядом.
    const save = [...document.querySelectorAll<HTMLButtonElement>(".dp-edit-sheet button")].find(
      (button) => button.textContent === "Сохранить",
    );
    expect(save?.getAttribute("aria-disabled"), "органы погашены на время ожидания").toBe("true");

    // Ответ пришёл (лист в этот миг закрывается): ожидания в слоте больше нет — пустого слова нет.
    render(editPanel({ saving: false }));
    expect(slot()?.textContent, "после ответа слово ожидания снято").toBe("");
  });

  it("отказ в том же слоте приоритетнее ожидания; текст человека не затёрт", () => {
    render(editPanel({ saving: true, refusal: "Поставить пункт заново не удалось." }));

    const status = slot();
    expect(status?.textContent, "отказ не вытесняется словом ожидания").toBe(
      "Поставить пункт заново не удалось.",
    );
    expect(status?.classList.contains("dp-composer-slot-danger"), "отказ — опасный тон").toBe(true);
    expect(
      document.querySelector<HTMLTextAreaElement>(".dp-edit-sheet textarea")?.value,
      "набранный текст цел",
    ).toBe("Старый текст фото-пункта.");
  });
});
