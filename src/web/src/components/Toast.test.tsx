// ВОЛНА 7 (трек C): единый тост и бейдж копии — разметка, роли и слова.
//
// Structure-only: живой вид (поток нижнего стека, ширина, зазор) проверяет e2e. Здесь важно,
// что тост ОДИН и роль объявлена, а бейдж копии говорит время существующим ключом.

import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { Toast, ToastStack } from "./Toast";
import { CopyBadge, copyClock } from "./CopyBadge";
import { makeT } from "../words";

const t = makeT({
  PhoneWebOfflineAtFormat: "Данные на {0}",
  PhonePageTaken: "Вопрос уже отвечен",
});

let host: HTMLDivElement;
let root: Root;

beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
});

afterEach(() => {
  act(() => root.unmount());
  host.remove();
});

describe("единый тост", () => {
  it("контейнер один и помечен data-toast-container; тост — status + polite + atomic", () => {
    act(() => {
      root.render(
        <ToastStack>
          <Toast className="dp-toast-answer">Сообщение</Toast>
        </ToastStack>,
      );
    });

    const stack = host.querySelectorAll("[data-toast-container]");
    expect(stack).toHaveLength(1);
    const toast = stack[0]!.querySelector(".dp-toast");
    expect(toast).not.toBeNull();
    expect(toast!.getAttribute("role")).toBe("status");
    expect(toast!.getAttribute("aria-live")).toBe("polite");
    expect(toast!.getAttribute("aria-atomic")).toBe("true");
    expect(toast!.classList.contains("dp-toast-answer")).toBe(true);
    expect(toast!.textContent).toBe("Сообщение");
  });

  it("пустой контейнер остаётся в разметке (его гасит CSS :empty, а не отсутствие узла)", () => {
    act(() => {
      root.render(<ToastStack>{null}</ToastStack>);
    });
    expect(host.querySelectorAll("[data-toast-container]")).toHaveLength(1);
    expect(host.querySelector(".dp-toast")).toBeNull();
  });
});

describe("бейдж копии", () => {
  it("говорит время существующим ключом и несёт момент копии числом", () => {
    const at = new Date(2026, 11, 15, 9, 5).getTime();
    act(() => {
      root.render(<CopyBadge t={t} at={at} />);
    });
    const badge = host.querySelector(".dp-copy-badge")!;
    expect(badge.getAttribute("data-copy-at")).toBe(String(at));
    expect(badge.textContent).toBe(`Данные на ${copyClock(at)}`);
    expect(copyClock(at)).toMatch(/^\d{2}:\d{2}$/u);
  });
});
