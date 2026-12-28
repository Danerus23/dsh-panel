// DEF-353: прокрутка при догоне/переподключении не тянет ленту вниз против воли человека.
//
// Живая находка владельца 27.12 ~23:39: после паузы ленту тянуло в самый низ, вверх не пролистать,
// «потом отпускало». Здесь — named-тест решений экрана (`SessionScreen.tsx` экспортирует их, чтобы
// проверять без браузера): пачка кадров роста + жест вверх снимает `stick`, следующий пин не тянет
// вниз; возврат человека к самому низу снова взводит `stick`; собственная прокрутка в окне тишины
// по-прежнему ничего не пересчитывает.

import { describe, expect, it } from "vitest";
import {
  OWN_SCROLL_QUIET_MS,
  scrollSteerAfterGesture,
  scrollSteerAfterScroll,
  scrollSteerCanPin,
  scrollSteerGrowthPins,
  type ScrollSteer,
} from "./SessionScreen";

/** Модель прокрутки экрана: `stick/userUp` + окно тишины СВОЕЙ прокрутки + размеры страницы. */
class ScrollModel {
  steer: ScrollSteer = { stick: true, userUp: false };
  now = 1_000;
  ownUntil = 0;
  scrollY = 1_200;
  readonly innerHeight = 800;
  scrollHeight = 2_000;

  private atRealBottom(): boolean {
    return this.scrollHeight - this.scrollY - this.innerHeight <= 2;
  }

  /** Допуск автоскролла из `config.ts` (`autoscrollSlackPx` = 52 + 100) — им меряется «внизу». */
  private nearBottom(): boolean {
    return this.scrollHeight - this.scrollY - this.innerHeight <= 152;
  }

  /** `pinToBottom`: проверка намерения, окно тишины, прокрутка к низу, взвод `stick`. */
  pin(): boolean {
    if (!scrollSteerCanPin(this.steer)) return false;
    this.ownUntil = this.now + OWN_SCROLL_QUIET_MS;
    this.scrollY = this.scrollHeight - this.innerHeight;
    this.steer = { ...this.steer, stick: true };
    return true;
  }

  /** Кадр роста ленты: решение эффекта роста + сам пин. */
  growthFrame(): boolean {
    const pins = scrollSteerGrowthPins(this.steer, {
      grew: true,
      atVeryBottom: this.atRealBottom(),
    });
    return pins ? this.pin() : false;
  }

  /** Жест человека вверх (touchmove/wheel/keydown). */
  gestureUp(): void {
    this.steer = scrollSteerAfterGesture(this.steer, true);
  }

  /** Событие прокрутки после жеста: окно тишины, допуск `nearBottom`, «самый низ». */
  setScroll(y: number): void {
    this.scrollY = y;
    const next = scrollSteerAfterScroll(this.steer, {
      ownQuiet: this.now < this.ownUntil,
      nearBottom: this.nearBottom(),
      atRealBottom: this.atRealBottom(),
    });
    if (next !== null) this.steer = next;
  }
}

describe("DEF-353: жест вверх снимает следование за низом при догоне", () => {
  it("DEF-353: пачка кадров роста + жест вверх — stick снят, следующий пин не тянет вниз; возврат к низу снова взводит stick", () => {
    const model = new ScrollModel();

    // Пачка догона: кадры роста идут подряд, каждый — пин и новое окно тишины.
    for (let frame = 0; frame < 5; frame += 1) {
      model.now += 16;
      expect(model.growthFrame(), `пин кадра ${frame}`).toBe(true);
    }
    expect(model.steer).toEqual({ stick: true, userUp: false });
    expect(model.now < model.ownUntil, "окно тишины своей прокрутки ещё идёт").toBe(true);

    // Человек тянет вверх ВНУТРИ окна тишины: жест немедленно снимает stick.
    model.now += 8;
    expect(model.now < model.ownUntil).toBe(true);
    model.gestureUp();
    expect(model.steer).toEqual({ stick: false, userUp: true });

    // Его прокрутка в том же окне тишины не глушится; малый отъезд вверх (20 px) ещё «внизу»
    // по допуску slack — допуск не возвращает stick.
    model.setScroll(model.scrollHeight - model.innerHeight - 20);
    expect(model.steer).toEqual({ stick: false, userUp: true });
    const reading = model.scrollY;
    expect(reading).toBe(1_180);

    // Следующие кадры роста пачки: пин заблокирован и ленту вниз НЕ тянет.
    for (let frame = 0; frame < 3; frame += 1) {
      model.now += 16;
      expect(model.growthFrame(), "пин против жеста человека").toBe(false);
      expect(model.pin(), "даже прямой пин (очередь rAF) заблокирован").toBe(false);
    }
    expect(model.scrollY, "позиция чтения не сдвинута").toBe(reading);

    // Возврат человека к самому низу (ещё внутри окна тишины своей прокрутки) снова взводит stick.
    model.now += 4;
    expect(model.now < model.ownUntil).toBe(true);
    model.setScroll(model.scrollHeight - model.innerHeight);
    expect(model.steer).toEqual({ stick: true, userUp: false });

    // И следующий рост снова держит низ.
    model.now += 16;
    expect(model.growthFrame()).toBe(true);
    expect(model.scrollY).toBe(model.scrollHeight - model.innerHeight);
  });

  it("DEF-353: собственная прокрутка (без жеста) в окне тишины по-прежнему не пересчитывает stick", () => {
    const model = new ScrollModel();
    expect(model.pin()).toBe(true);
    expect(model.now < model.ownUntil).toBe(true);

    // Страница выросла в тот же кадр, событие своей прокрутки пришло отставшей позицией:
    // окно тишины глушит ЕЁ, stick остаётся на месте.
    model.scrollHeight += 400;
    model.setScroll(model.scrollHeight - model.innerHeight - 300);
    expect(model.steer).toEqual({ stick: true, userUp: false });
  });

  it("DEF-353: жест вниз ничего не меняет — низ считает прокрутка", () => {
    const before: ScrollSteer = { stick: false, userUp: true };
    expect(scrollSteerAfterGesture(before, false)).toBe(before);
  });
});
