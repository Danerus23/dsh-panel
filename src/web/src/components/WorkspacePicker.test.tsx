// S6, t16: ПОДПИСЬ «ПО УМОЛЧАНИЮ» В ШТОРКЕ ВЫБОРА ПРОСТРАНСТВА.
//
// Что проверяется и почему именно здесь: подпись — СВЕДЕНИЯ, а не украшение. Поэтому она
// (1) стоит у того пространства, которое подставит правило (первое в порядке реестра), а не у
// «выбранного»; (2) читается как ТЕКСТ — не `aria-hidden` (в отличие от декоративной галочки
// выбора); (3) исчезает вместе со списком, когда пространств нет вовсе.
//
// Проверка unit, а не только e2e: в браузере подпись видно и по кадру, а `aria-hidden` на глаз не
// отличить от обычного текста — здесь ошибку видно сразу.

import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { WorkspacePicker } from "./WorkspacePicker";
import { makeT } from "../words";
import type { WorkspaceItem } from "../model/list";

const t = makeT({
  PhoneWebWorkspacesTitle: "Рабочие пространства",
  PhoneWebWorkspaceDefault: "по умолчанию",
  PhoneWebWorkspacesEmptyTitle: "Пространств нет",
  PhoneWebWorkspacesEmpty: "Создайте пространство в DSH на компьютере.",
  PhoneWebRenameCancel: "Отмена",
});

function space(id: string, title: string): WorkspaceItem {
  return { id, title, since: 0, sessions: 0, running: 0, waiting: 0, queued: 0 };
}

const SPACES = [
  space("ws-harness", "Harness"),
  space("ws-audit", "Аудит"),
  space("ws-empty", "Пустое"),
];

let host: HTMLDivElement;
let root: Root;

function render(
  workspaces: readonly WorkspaceItem[],
  selectedId: string | null,
  defaultId: string | null,
): void {
  act(() => {
    root.render(
      <WorkspacePicker
        t={t}
        workspaces={workspaces}
        selectedId={selectedId}
        defaultId={defaultId}
        from={null}
        onClose={() => undefined}
        onPick={() => undefined}
      />,
    );
  });
}

/** Строка списка по имени пространства (кнопка целиком — в ней имя, подпись и галочка). */
function row(title: string): HTMLElement {
  const found = [...document.querySelectorAll<HTMLElement>(".dp-pick-row")].find((node) =>
    node.textContent?.includes(title),
  );
  if (found === undefined) throw new Error(`ряд «${title}» не найден`);
  return found;
}

beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  // jsdom без `pretendToBeVisual` не даёт rAF, а лист возвращает фокус следующим кадром.
  window.requestAnimationFrame = ((callback: FrameRequestCallback) =>
    window.setTimeout(() => callback(0), 0)) as typeof window.requestAnimationFrame;
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
});

afterEach(() => {
  act(() => root.unmount());
  host.remove();
  document.body.innerHTML = "";
});

describe("S6 t16: подпись «по умолчанию» в шторке выбора", () => {
  it("стоит у ПЕРВОГО в реестре и читается текстом (не aria-hidden)", () => {
    render(SPACES, "ws-harness", "ws-harness");

    const labels = document.querySelectorAll<HTMLElement>(".dp-pick-default");
    expect(labels, "подпись ровно одна").toHaveLength(1);
    expect(labels[0]!.textContent).toBe("по умолчанию");
    expect(labels[0]!.hasAttribute("aria-hidden"), "это сведения, а не украшение").toBe(false);
    expect(row("Harness").contains(labels[0]!)).toBe(true);
    expect(row("Аудит").querySelector(".dp-pick-default")).toBeNull();
  });

  it("остаётся у умолчания, даже когда человек выбрал другое пространство", () => {
    render(SPACES, "ws-audit", "ws-harness");

    // Галочка выбора — у «Аудит», подпись умолчания — у «Harness»: это разные сведения.
    expect(row("Аудит").querySelector(".dp-pick-mark")).not.toBeNull();
    expect(row("Аудит").querySelector(".dp-pick-default")).toBeNull();
    expect(row("Harness").querySelector(".dp-pick-default")?.textContent).toBe("по умолчанию");
  });

  it("пространств нет — подписи нет, а причина сказана словами", () => {
    render([], null, null);

    expect(document.querySelector(".dp-pick-default")).toBeNull();
    expect(document.body.textContent).toContain("Пространств нет");
    expect(document.body.textContent).toContain("Создайте пространство в DSH на компьютере.");
  });
});
