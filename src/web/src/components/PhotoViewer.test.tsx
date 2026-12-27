// t23 (F-04 ревью t12) + t27 (F-04a ревью t24): просмотр ВОЗВРАЩАЕТ фокус на орган, которым открыли.
//
// Почему unit, а не только e2e: браузер (Chromium) сам возвращает фокус на «предыдущий
// сфокусированный» узел, когда сфокусированный удаляют вместе с просмотром. В e2e это МАСКИРУЕТ
// мутацию «не возвращать фокус» — проверка зеленеет, даже если наш код ничего не делает. jsdom
// такого восстановления не делает: здесь видно ровно НАШ возврат, и мутация краснеет.
//
// F-04a — КОМПОЗЕРНЫЙ ПУТЬ: поверхность, с которой открыли (лист композера / лист правки), на время
// просмотра становится `inert`. Фокус с неё снимается, и `document.activeElement` в момент
// монтирования просмотра — НЕ плитка. Поэтому орган передаётся доводом `from` (берётся в обработчике
// нажатия). Проверка ниже повторяет именно это: открывашка ВНУТРИ инертного контейнера.
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  PhotoViewer,
  VIEWER_DOUBLE_TAP_SCALE,
  VIEWER_MAX_SCALE,
  clampZoom,
  closesAt,
  easeStandard,
  fitSize,
  gestureAxis,
  pageStep,
  panScroll,
  rubberShift,
} from "./PhotoViewer";
import type { T } from "../words";

/** Слова в этой проверке не нужны — ключ и есть ответ. */
const t = ((key: string) => key) as unknown as T;

const PHOTO = {
  id: "sha256:0000000000000000000000000000000000000000000000000000000000000001",
  src: "data:,",
  status: "ready" as const,
};

let host: HTMLDivElement;
let root: Root;
let opener: HTMLButtonElement;
let frames: number;

function renderViewer(from?: HTMLElement | null): void {
  act(() => {
    root.render(
      <PhotoViewer
        t={t}
        photos={[PHOTO]}
        index={0}
        onIndex={() => undefined}
        onClose={() => undefined}
        onSwipeDown={() => undefined}
        from={from}
      />,
    );
  });
}

beforeEach(() => {
  // React 19 требует явного признака «мы в act-окружении», иначе предупреждает в stderr.
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  frames = 0;
  // jsdom без `pretendToBeVisual` не даёт rAF — подставляем setTimeout, чтобы возврат фокуса
  // шёл тем же путём, что в браузере (следующим кадром).
  window.requestAnimationFrame = ((callback: FrameRequestCallback) => {
    frames += 1;
    return window.setTimeout(() => callback(frames), 0);
  }) as typeof window.requestAnimationFrame;
  window.cancelAnimationFrame = ((handle: number) =>
    window.clearTimeout(handle)) as typeof window.cancelAnimationFrame;

  host = document.createElement("div");
  document.body.append(host);
  opener = document.createElement("button");
  opener.textContent = "открыть";
  document.body.append(opener);
  opener.focus();
  root = createRoot(host);
});

afterEach(() => {
  act(() => root.unmount());
  host.remove();
  opener.remove();
});

describe("просмотр фото возвращает фокус", () => {
  it("после закрытия фокус снова на органе, которым открыли", async () => {
    expect(document.activeElement).toBe(opener);

    renderViewer();
    // Внутри просмотра фокус ушёл на его собственный орган (точка входа читалки) — на следующем кадре.
    await new Promise((resolve) => window.setTimeout(resolve, 25));
    expect(document.activeElement, "фокус внутри просмотра").not.toBe(opener);
    expect(document.activeElement?.getAttribute("aria-label")).toBe("PhoneWebPhotoClose");

    act(() => root.unmount());
    await new Promise((resolve) => window.setTimeout(resolve, 30));
    expect(document.activeElement, "фокус вернулся на открывшую миниатюру").toBe(opener);
  });

  it("оторванный орган не получает фокус (плитку убрали за время просмотра)", async () => {
    renderViewer();
    opener.remove();
    act(() => root.unmount());
    await new Promise((resolve) => window.setTimeout(resolve, 30));
    expect(document.activeElement).not.toBe(opener);
    expect(document.activeElement?.tagName).toBe("BODY");
  });

  // F-04a: КОМПОЗЕР. Лист становится `inert` — фокус с плитки снят, `document.activeElement` пуст.
  // Орган приходит доводом `from`, и только он возвращает фокус на плитку после закрытия.
  it("композер: opener ВНУТРИ инертного листа — фокус возвращается на плитку", async () => {
    const sheet = document.createElement("div");
    document.body.append(sheet);
    const tile = document.createElement("button");
    tile.textContent = "плитка";
    sheet.append(tile);
    tile.focus();
    expect(document.activeElement).toBe(tile);

    // Лист на время просмотра инертен: фокус с него снимается (в браузере это делает `inert`).
    sheet.inert = true;
    tile.blur();
    expect(document.activeElement, "в момент монтирования плитка НЕ активна").toBe(document.body);

    renderViewer(tile);
    await new Promise((resolve) => window.setTimeout(resolve, 25));
    expect(document.activeElement?.getAttribute("aria-label")).toBe("PhoneWebPhotoClose");

    act(() => root.unmount());
    // Лист снова живой — и фокус возвращается ИМЕННО на плитку, а не в `body`.
    sheet.inert = false;
    await new Promise((resolve) => window.setTimeout(resolve, 30));
    expect(document.activeElement, "фокус вернулся на плитку композера").toBe(tile);

    sheet.remove();
  });
});

// t4: ЧИСЛА И ОСЬ ЖЕСТА ИЗ НОРМЫ t1 (`33-gestures-photo.md` §3, Ж-25). Проверки ЧИСТЫЕ — без DOM:
// так мутация числа падает с именем своего правила, а не «где-то в браузерном прогоне».
// Поведение жестов (щипок, свайп, вниз) доказывается ПАЛЬЦЕМ в e2e (CDP touch), не здесь.

describe("просмотр по норме t1: числа и ось жеста", () => {
  it("предел зума 3× — решение владельца 15.11.2026; кламп держит границы", () => {
    expect(VIEWER_MAX_SCALE, "предел нормы").toBe(3);
    expect(VIEWER_DOUBLE_TAP_SCALE, "двойной тап ведёт сразу в предел").toBe(3);
    expect(clampZoom(9), "выше предела невозможно").toBe(3);
    expect(clampZoom(2.5), "промежуточный зум живёт").toBe(2.5);
    expect(clampZoom(0.4), "ниже 1× не уходим").toBe(1);
    expect(clampZoom(Number.NaN), "NaN — не масштаб").toBe(1);
  });

  it("Ж-25 ось жеста: вбок — листание, вниз (dy ≥ 30 и dy > 2·dx) — закрытие, диагональ/вверх — ничего", () => {
    expect(gestureAxis(10, 2), "вбок").toBe("x");
    expect(gestureAxis(-10, 2), "вбок влево").toBe("x");
    expect(gestureAxis(2, 40), "вниз").toBe("y");
    expect(gestureAxis(2, 20), "вниз, но меньше 30 dp — ось не выбрана").toBe("pending");
    expect(gestureAxis(60, 60), "диагональ — кадр не таскается").toBe("pending");
    expect(gestureAxis(2, -40), "вверх — кадр не таскается").toBe("pending");
  });

  it("«резинка» на краях серии делит смещение на 3, в середине — нет", () => {
    expect(rubberShift(90, true), "край").toBe(30);
    expect(rubberShift(90, false), "середина").toBe(90);
  });

  it("листание: уход за ширину/3 ИЛИ флик ≥ 650 dp/s; иначе возврат", () => {
    expect(pageStep(-120, 0, 328), "влево за треть — следующий").toBe(1);
    expect(pageStep(120, 0, 328), "вправо — предыдущий").toBe(-1);
    expect(pageStep(-40, 0, 328), "мало и медленно — возврат").toBe(0);
    expect(pageStep(-40, -700, 328), "флик влево").toBe(1);
    expect(pageStep(-40, 700, 328), "флик в другую сторону — не считается").toBe(0);
  });

  it("вниз закрывает по порогу высота/6, а не по прежним 64 px", () => {
    expect(closesAt(118, 708), "высота/6 = 118 — закрывает").toBe(true);
    expect(closesAt(117, 708), "на пиксель меньше — нет").toBe(false);
    expect(closesAt(64, 708), "прежние 64 px больше НЕ закрывают").toBe(false);
    expect(closesAt(10, 0), "нулевая высота — не закрываем").toBe(false);
  });

  it("contain: длинное фото вписывается целиком, прокрутка зума не выходит за кадр", () => {
    const fit = fitSize({ w: 120, h: 360 }, { w: 328, h: 708 });
    expect(fit.h, "высота — по рамке").toBe(708);
    expect(fit.w, "ширина — по пропорции").toBeCloseTo(236);
    expect(panScroll(0.5, 984, 328, 164), "точка под пальцем").toBeCloseTo(328);
    expect(panScroll(0.5, 984, 328, 0), "край кадра не отпускает").toBe(492);
    expect(panScroll(0.5, 984, 328, 328), "и с другой стороны").toBe(164);
    expect(panScroll(0.5, 300, 328, 100), "меньше окна — не прокручивается").toBe(0);
  });

  it("кривая нормы cubic-bezier(.2,0,0,1): 0 → 1 и монотонно", () => {
    expect(easeStandard(0)).toBeCloseTo(0);
    expect(easeStandard(1)).toBeCloseTo(1);
    expect(easeStandard(0.25)).toBeLessThan(easeStandard(0.5));
    expect(easeStandard(0.5)).toBeLessThan(easeStandard(0.75));
  });
});
// ── t15: ДВОЙНОЙ ТАП НА TOUCH-СОБЫТИЯХ (находка F2 ревью t12) ────────────────────────────────────
//
// Регрессия нашла: двойной тап в 1× не зумит. Причина — интервал считался от ОТПУСКАНИЙ: Chrome на
// телефоне задерживает `pointerup` для тапа (на AVD замерено 137–659 мс при касании 45 мс), и окно
// 300 мс промахивалось. Теперь интервал считается ОТ КАСАНИЯ ДО КАСАНИЯ (`start.t`).
//
// Почему именно touch: e2e двойного тапа мышью (`s3b-photo.spec.ts`) этот класс поломки не ловит —
// у мыши отпускание не задержано. Здесь события — как у пальца: `pointerType: "touch"`, а у ВТОРОГО
// тапа отпускание приходит с задержкой браузера (+650 мс).

// DEF-211 (волна долгов, t11): ЧАСЫ ИНЪЕКТИВНЫЕ. При 7 параллельных сборках реальные паузы
// 60/120/200/260 мс растягивались за окно 300 мс (218/219). Теперь время двигает сама проверка
// (`vi.useFakeTimers`, `performance.now` подменён): пауза между касаниями ровно та, что названа, —
// нагрузка машины на неё не влияет. Ассерты прежние; продукт не менялся.
describe("двойной тап: два касания (t15)", () => {
  const PHOTO = {
    id: "sha256:0000000000000000000000000000000000000000000000000000000000000001",
    src: "data:,",
    status: "ready" as const,
  };
  let host: HTMLDivElement;
  let root: Root;
  const frame = () => document.querySelector(".dp-photo-viewer-frame") as HTMLElement | null;
  /** DEF-211: время идёт только по команде проверки — `performance.now()` и таймеры подменены. */
  const wait = (ms: number) => vi.advanceTimersByTimeAsync(ms);

  /** Касание пальца: `pointerdown`/`pointerup` с типом touch (у jsdom нет `PointerEvent`). */
  const touch = (type: "pointerdown" | "pointerup", id: number, x = 100, y = 200) => {
    const event = new MouseEvent(type, { bubbles: true, cancelable: true, clientX: x, clientY: y });
    Object.defineProperty(event, "pointerId", { value: id });
    Object.defineProperty(event, "pointerType", { value: "touch" });
    Object.defineProperty(event, "isPrimary", { value: true });
    frame()!.dispatchEvent(event);
  };

  /**
   * Два тапа: между КАСАНИЯМИ `gap` мс, а второе отпускание приходит через `upDelay` мс после
   * своего касания — ровно как ведёт себя Chrome на телефоне (задержка `pointerup`).
   */
  const doubleTap = async (gap: number, upDelay = 50) => {
    // Первое касание — с человеческой длительностью 50 мс: окно нормы считается от ОТПУСКАНИЯ
    // первого тапа, и без учёта длины касания пауза 260 мс превратилась бы в 310 мс (за окном).
    act(() => {
      touch("pointerdown", 1);
    });
    await act(async () => {
      await wait(50);
    });
    act(() => {
      touch("pointerup", 1);
    });
    await act(async () => {
      await wait(gap);
    });
    act(() => {
      touch("pointerdown", 2);
    });
    await act(async () => {
      await wait(upDelay);
    });
    act(() => {
      touch("pointerup", 2);
    });
    await act(async () => {
      await wait(30);
    });
    return frame()?.getAttribute("data-zoom") ?? "none";
  };

  beforeEach(() => {
    // DEF-211: подменяем ровно то, чем меряет двойной тап (`performance.now`) и чем ждёт проверка
    // (`setTimeout`); `queueMicrotask`/промисы не трогаем — на них живёт React `act`.
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "performance"] });
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
    host = document.createElement("div");
    document.body.append(host);
    root = createRoot(host);
    act(() => {
      root.render(
        <PhotoViewer
          t={t}
          photos={[PHOTO]}
          index={0}
          onIndex={() => undefined}
          onClose={() => undefined}
          onSwipeDown={() => undefined}
        />,
      );
    });
  });

  afterEach(() => {
    act(() => root.unmount());
    host.remove();
    vi.useRealTimers();
  });

  it("паузы 60/120/200/260 мс дают зум ДАЖЕ когда отпускание задержано браузером (+650 мс)", async () => {
    // Первый тап — обычный, второй «отпус кается» с задержкой Chrome: окно 300 мс между
    // ОТПУСКАНИЯМИ было бы 650+ мс (старый код — промах), между КАСАНИЯМИ — 60/120/200 мс.
    for (const gap of [60, 120, 200, 260]) {
      const zoom = await doubleTap(gap, 650);
      expect(zoom, `пауза ${gap} мс: двойной тап сработал`).toBe("on");
      // Вернуть в 1× тем же двойным тапом (без задержки отпускания).
      const back = await doubleTap(120, 50);
      expect(back, "обратный двойной тап вернул 1×").toBe("off");
    }
  });

  it("пауза 400 мс — НЕ двойной тап (окно нормы 300 мс)", async () => {
    expect(await doubleTap(400, 50)).toBe("off");
  });

  it("тап не по кадру (сдвиг больше slop) двойным не считается", async () => {
    act(() => {
      touch("pointerdown", 5);
      touch("pointerup", 5);
    });
    await act(async () => {
      await wait(80);
    });
    act(() => {
      touch("pointerdown", 6);
      touch("pointerup", 6, 260, 200);
    });
    await act(async () => {
      await wait(30);
    });
    expect(frame()?.getAttribute("data-zoom"), "разные точки — не двойной тап").toBe("off");
  });
});
