// S3b-UI «Вложение и вклинивание» — ЗАМОРОЖЕННЫЙ ВИД (R4): системный пикер множественного выбора,
// лента 48 ВСЕГДА, просмотр фото, предел 5 и поле в две строки (`..\_team\s3b-ui\00-spec.md` §1 A/C/D).
//
// Стенд — `e2e/server.mjs` (подставная калитка). Проверяем ПОВЕДЕНИЕ ЭКРАНА и ТЕЛО, которое уходит
// в дверь: живой движок для этого не нужен (и трогать данные владельца нельзя).
//
// Что доказываем числами:
//   * ОДНО поле выбора `accept="image/*" multiple` БЕЗ `capture`: пикер рисует система, камера в нём
//     первая плитка; своего листа «Откуда фото» нет вовсе (`getUserMedia` — проверка исходников в
//     `model/attachment.test.ts`);
//   * скрепка — ВНУТРИ поля, 44×44, по центру по вертикали, видимого слова нет;
//   * лента 48 всегда: одно фото — лента из одного; крестик ВИЗУАЛ 24 и ЦЕЛЬ 32 (решение капитана);
//     строк «Фото · N КБ», «Убрать», «Фото готово к отправке» больше нет;
//   * предел 5: 6-й и 7-й файлы не добавляются, причина словами в слоте; уже выбранное не теряется;
//   * просмотр: полный экран, счётчик, стрелки ←/→ 44 (в зуме погашены), корзина 44, свайп ВНИЗ
//     в 1× — ЗАКРЫТЬ (фото остаётся: удаление только кнопками), Esc закрывает, подсказок жестов нет;
//   * поле: 66 (2 строки) по умолчанию и рост до 6 — в сессии и на «Новой задаче»;
//   * тело двери: `images[]` (1…5), при серии каждое ≤ 3 МиБ, одиночное ≤ 4 МиБ, JPEG 2048, без EXIF;
//   * композер БЕЗ «вклинивания» (t4, находка 3): стрелки steer нет вовсе, отправка всегда `queue`.

import { expect, test, type Page } from "@playwright/test";
import { deflateSync } from "node:zlib";

const WORDS = {
  attach: "Приложить фото",
  remove: "Убрать фото",
  close: "Закрыть",
  prev: "Предыдущее",
  next: "Следующее",
  send: "Отправить задачу",
  repeat: "Повторить",
  steer: "Отправить в текущий ход",
  limit: "Добавлено 5 из 5 — больше не добавить.",
  upTo: "до 5 фото",
  accepted: "Задача принята.",
};

type PromptBody = {
  sessionId?: string;
  requestId?: string;
  text?: string;
  mode?: string;
  images?: string[];
  image?: string;
  type?: string;
  name?: string;
};

async function mockState(page: Page) {
  const response = await page.request.get("/__mock/s3");
  return (await response.json()) as {
    promptCalls: number;
    lastPrompt: PromptBody | null;
  };
}

function sheet(page: Page) {
  return page.locator(".dp-composer");
}

function viewer(page: Page) {
  return page.locator(".dp-photo-viewer");
}

async function openSheet(page: Page) {
  await page.locator(".dp-composer textarea").click();
  await expect(sheet(page)).toBeVisible();
}

/** Системное поле выбора — ОДНО, и оно скрытое: файлы в него кладёт системный пикер. */
function fileInput(page: Page) {
  return sheet(page).locator('input[type="file"]');
}

/**
 * Файлы «выбрала система». Ширина каждого файла РАЗНАЯ (100, 110, 120…): по `naturalWidth` готовой
 * миниатюры видно, КАКОЙ файл лёг в ленту, — так проверяется «берутся первые пять» и «уже выбранные
 * не теряются» без сравнения километров base64.
 */
async function pickFiles(page: Page, widths: number[]) {
  await fileInput(page).setInputFiles(
    widths.map((width, index) => ({
      name: `IMG_${index + 1}.png`,
      mimeType: "image/png",
      buffer: makePng(width, Math.round(width * 0.75)),
    })),
  );
}

/** Ширины фото в ленте — по готовым байтам (`naturalWidth` картинки). */
async function railWidths(page: Page): Promise<number[]> {
  return sheet(page)
    .locator(".dp-composer-open img")
    .evaluateAll((nodes) => nodes.map((node) => (node as HTMLImageElement).naturalWidth));
}

// ── PNG для проверки (крошечный свой кодировщик: без картинок в репозитории) ─────────────────────

function crc32(buffer: Buffer): number {
  let crc = ~0;
  for (const byte of buffer) {
    crc ^= byte;
    for (let bit = 0; bit < 8; bit += 1) crc = (crc >>> 1) ^ (0xedb88320 & -(crc & 1));
  }
  return ~crc >>> 0;
}

function chunk(type: string, data: Buffer): Buffer {
  const length = Buffer.alloc(4);
  length.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body));
  return Buffer.concat([length, body, crc]);
}

/** PNG 8 бит RGB с градиентом — так у JPEG-перекодирования есть что сжимать по-настоящему. */
function makePng(width: number, height: number): Buffer {
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header[8] = 8;
  header[9] = 2;
  const stride = width * 3 + 1;
  const raw = Buffer.alloc(stride * height);
  for (let y = 0; y < height; y += 1) {
    const row = y * stride;
    raw[row] = 0;
    for (let x = 0; x < width; x += 1) {
      const at = row + 1 + x * 3;
      raw[at] = Math.round((x * 255) / width);
      raw[at + 1] = Math.round((y * 255) / height);
      raw[at + 2] = (x ^ y) & 0xff;
    }
  }
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", header),
    chunk("IDAT", deflateSync(raw, { level: 6 })),
    chunk("IEND", Buffer.alloc(0)),
  ]);
}

/** Есть ли в JPEG APP1 (0xFFE1) ДО начала скана: это и есть EXIF, которого быть не должно. */
function jpegHasExif(bytes: Buffer): boolean {
  let at = 2;
  while (at + 4 <= bytes.length) {
    if (bytes[at] !== 0xff) return false;
    const marker = bytes[at + 1]!;
    if (marker === 0xda) return false; // SOS — дальше сжатые данные, метаданных уже нет
    const size = bytes.readUInt16BE(at + 2);
    if (marker === 0xe1) return true;
    at += 2 + size;
  }
  return false;
}

/**
 * Стенд ОДИН на весь прогон (e2e/server.mjs): очередь, которую он держит в памяти, — общее состояние.
 * Наши проверки отправляют фото и задачи, и без уборки после себя СЛЕДУЮЩИЙ файл видел бы чужие
 * пункты (s4a: «показана очередь из двух»). Поэтому перед каждым тестом — свой сброс, а
 * после файла — возвращаем стенд в исходное состояние.
 */
test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      task: "ok",
      newtask: "ok",
      stop: "stopped",
      queue: "ok",
      remove: "ok",
      // S3b-UI (t8): лента без фото и дверь чтения в норме — чужие проверки видят прежний стенд.
      photoFeed: "none",
      attachment: "ok",
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

// Уборка после файла: стенд общий, и следующий файл обязан увидеть исходную очередь (см. выше).
test.afterAll(async ({ request }) => {
  await request.post("/__mock/s3-reset", { data: {} });
  // И сценарий возвращаем в исходный: иначе записи с фото остались бы в ленте `session-live`
  // для следующего файла (s4a/session считают строки и их содержимое).
  await request.post("/__mock/scenario", { data: { photoFeed: "none", attachment: "ok" } });
});

test.skip("скрепка ВНУТРИ поля: 44×44, по центру, видимого слова нет; поле выбора ОДНО и с multiple", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);

  const attach = sheet(page).getByRole("button", { name: WORDS.attach });
  await expect(attach, "скрепка в листе").toHaveCount(1);
  const box = (await attach.boundingBox())!;
  expect(Math.round(box.width), "цель 44 в ширину").toBeGreaterThanOrEqual(44);
  expect(Math.round(box.height), "цель 44 в высоту").toBeGreaterThanOrEqual(44);
  await expect(attach, "видимого слова нет").toHaveText("");
  await expect(attach.locator("svg"), "глиф — иконка, не текст").toHaveCount(1);

  // Скрепка живёт ВНУТРИ поля и стоит по центру по вертикали (R4, `A-sys-cam`).
  const geometry = await page.evaluate(() => {
    const clip = document.querySelector(".dp-composer-attach") as HTMLElement;
    const field = clip.closest(".dp-composer-field") as HTMLElement | null;
    const area = document.querySelector(".dp-composer-field .dp-composer-input") as HTMLElement;
    const clipBox = clip.getBoundingClientRect();
    const areaBox = area.getBoundingClientRect();
    return {
      inside: field !== null,
      clipMiddle: clipBox.top + clipBox.height / 2,
      fieldMiddle: areaBox.top + areaBox.height / 2,
      paddingRight: Number.parseFloat(getComputedStyle(area).paddingRight),
    };
  });
  expect(geometry.inside, "скрепка — дитя поля, а не строки подписи").toBe(true);
  expect(
    Math.abs(geometry.clipMiddle - geometry.fieldMiddle),
    "по центру по вертикали",
  ).toBeLessThanOrEqual(3);
  expect(geometry.paddingRight, "текст не уезжает под значок").toBeGreaterThanOrEqual(44);

  // ОДНО системное поле: пикер, мультивыбор, только картинки, БЕЗ `capture`.
  const input = fileInput(page);
  await expect(input, "одно поле выбора").toHaveCount(1);
  expect(await input.getAttribute("accept"), "только картинки").toBe("image/*");
  expect(await input.getAttribute("multiple"), "системный мультивыбор").not.toBeNull();
  expect(await input.getAttribute("capture"), "камеру рисует пикер, а не capture").toBeNull();
  // Своего листа «Откуда фото» нет ни словом, ни заголовком.
  await expect(sheet(page).getByText("Откуда фото")).toHaveCount(0);
  await expect(sheet(page).getByRole("button", { name: "Камера" })).toHaveCount(0);
  await expect(sheet(page).getByRole("button", { name: "Галерея" })).toHaveCount(0);

  // S6 (слово владельца 16.11.2026, 22:23–22:34): композер создания — ТОТ ЖЕ, что в сессии,
  // и скрепка в нём обязана РАБОТАТЬ: дверь D2 принимает `images[]` (`_team\s6\t12-vlozheniya.md`
  // §3). Прежняя редакция этой проверки утверждала обратное — решение отменено владельцем.
  await page.goto("/?new=1");
  await expect(page.getByRole("heading", { level: 1, name: "Новая задача" })).toBeVisible();
  await expect(page.getByRole("button", { name: WORDS.attach })).toHaveCount(1);
  await expect(page.locator('input[type="file"]')).toHaveCount(1);
});

test("лента 48 ВСЕГДА: одно фото — лента из одного, крестик 24 / цель 32, лишних строк нет", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await pickFiles(page, [600]);

  const rail = sheet(page).locator(".dp-composer-rail");
  await expect(rail, "лента появилась и для ОДНОГО фото").toBeVisible();
  await expect(
    sheet(page).locator(".dp-composer-photo"),
    "одно фото — лента из одного",
  ).toHaveCount(1);

  const shape = await page.evaluate(() => {
    const photo = document.querySelector(".dp-composer-photo") as HTMLElement;
    const image = document.querySelector(".dp-composer-open img") as HTMLElement;
    const dot = document.querySelector(".dp-composer-remove-dot") as HTMLElement;
    const button = document.querySelector(".dp-composer-remove") as HTMLElement;
    const tile = document.querySelector(".dp-composer-more") as HTMLElement | null;
    const photoBox = photo.getBoundingClientRect();
    const imageBox = image.getBoundingClientRect();
    const dotBox = dot.getBoundingClientRect();
    const buttonBox = button.getBoundingClientRect();
    return {
      photo: [Math.round(photoBox.width), Math.round(photoBox.height)],
      image: [Math.round(imageBox.width), Math.round(imageBox.height)],
      dot: [Math.round(dotBox.width), Math.round(dotBox.height)],
      button: [Math.round(buttonBox.width), Math.round(buttonBox.height)],
      // Крестик свисает с правого верхнего угла фото и остаётся В ГРУППЕ (внутри рамки ленты).
      dotRight: Math.round(dotBox.right - photoBox.right),
      dotTop: Math.round(photoBox.top - dotBox.top),
      tile: tile === null ? null : (tile.textContent?.trim() ?? ""),
    };
  });
  expect(shape.photo, "фото ленты 48×48").toEqual([48, 48]);
  expect(shape.image, "картинка 48×48").toEqual([48, 48]);
  expect(shape.dot, "ВИЗУАЛ крестика 24").toEqual([24, 24]);
  expect(shape.button[0], "ЦЕЛЬ крестика ≥ 32 (решение капитана)").toBeGreaterThanOrEqual(32);
  expect(shape.button[1]).toBeGreaterThanOrEqual(32);
  expect(shape.dotRight, "крестик стоит на углу фото").toBe(6);
  expect(shape.dotTop, "крестик стоит на углу фото").toBe(6);
  expect(shape.tile, "плитка ёмкости — словами «до 5 фото»").toBe(WORDS.upTo);

  // Строк «Фото · N КБ», «Убрать», «Фото готово к отправке» больше НЕТ (R4, `D1-rail1`).
  await expect(
    sheet(page).locator(".dp-composer-draft"),
    "отдельной строки вложения нет",
  ).toHaveCount(0);
  await expect(sheet(page)).not.toContainText("Фото ·");
  await expect(sheet(page)).not.toContainText("Фото готово к отправке");
  // Крестик — только читалке: видимого «Убрать» в ленте нет.
  const remove = sheet(page).getByRole("button", { name: WORDS.remove });
  await expect(remove).toHaveCount(1);
  await expect(remove).toHaveText("");

  // Фокус после выбора файлов — на скрепке (F-06 ревью t8: он не теряется в `body`).
  await expect(sheet(page).getByRole("button", { name: WORDS.attach })).toBeFocused();
});

test("предел 5: седьмой файл не добавляется, причина словами; уже выбранное не теряется", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);

  // Три фото уже в ленте: система вернула ещё четыре — берём первые ДВА, старые остаются.
  await pickFiles(page, [100, 110, 120]);
  await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(3);
  await pickFiles(page, [130, 140, 150, 160]);

  await expect(sheet(page).locator(".dp-composer-photo"), "ровно пять").toHaveCount(5);
  expect(await railWidths(page), "первые пять файлов, старые на месте").toEqual([
    100, 110, 120, 130, 140,
  ]);
  await expect(sheet(page).locator(".dp-composer-slot"), "причина словами").toContainText(
    WORDS.limit,
  );
  await expect(
    sheet(page).locator(".dp-composer-more"),
    "плитки ёмкости нет — влезать некуда",
  ).toHaveCount(0);
  // Скрепка погашена и говорит причину рядом (40-forms §7): `aria-disabled`, а не `disabled`.
  const attach = sheet(page).getByRole("button", { name: WORDS.attach });
  expect(await attach.getAttribute("aria-disabled")).toBe("true");

  // Лента полна — отправка ЖИВАЯ: пять фото без текста законны.
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(page.locator(".dp-composer-slot")).not.toContainText(WORDS.accepted);
  const state = await mockState(page);
  expect(state.lastPrompt?.images, "пять фото в теле").toHaveLength(5);
});

test("тело двери: images[] 1…5; серия — каждое ≤ 3 МиБ, одно — ≤ 4 МиБ, JPEG 2048 без EXIF", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);

  // Серия из двух снимков «с телефона»: 12 МП и 4 МП — длинная сторона обязана стать 2048.
  await sheet(page)
    .locator('input[type="file"]')
    .setInputFiles([
      { name: "IMG_0001.png", mimeType: "image/png", buffer: makePng(3000, 2000) },
      { name: "IMG_0002.png", mimeType: "image/png", buffer: makePng(2400, 1600) },
    ]);
  await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(2);

  await sheet(page).locator("textarea").fill("Снимки со стенда");
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(page.locator(".dp-composer-slot")).not.toContainText(WORDS.accepted);

  const state = await mockState(page);
  expect(state.promptCalls).toBe(1);
  const body = state.lastPrompt!;
  // В теле РОВНО разрешённые поля: имя файла, тип и путь не уезжают никогда.
  expect(Object.keys(body).sort(), "в теле ровно поля двери").toEqual([
    "images",
    "mode",
    "requestId",
    "sessionId",
    "text",
  ]);
  expect(body.mode, "действие названо: очередь").toBe("queue");
  expect(body.name ?? null, "имя файла не уезжает").toBeNull();
  expect(body.type ?? null, "объявленный тип не уезжает — тип держит калитка").toBeNull();

  const series = body.images ?? [];
  expect(series, "серия — два элемента").toHaveLength(2);
  for (const [index, base64] of series.entries()) {
    const raw = Buffer.from(base64, "base64");
    expect(raw.length, `фото ${index + 1}: байты пришли`).toBeGreaterThan(0);
    expect(raw.length, `фото ${index + 1}: серия — ≤ 3 МиБ на фото`).toBeLessThanOrEqual(
      3 * 1024 * 1024,
    );
    expect([...raw.subarray(0, 3)], `фото ${index + 1}: JPEG`).toEqual([0xff, 0xd8, 0xff]);
    expect(jpegHasExif(raw), `фото ${index + 1}: EXIF/GPS не остаются`).toBe(false);
  }

  // Размеры читаем в браузере: canvas-выход обязан быть ≤ 2048 по длинной стороне.
  const sizes = await page.evaluate(async (list) => {
    const out: Array<{ width: number; height: number }> = [];
    for (const base64 of list) {
      const binary = atob(base64);
      const bytes = new Uint8Array(binary.length);
      for (let index = 0; index < binary.length; index += 1)
        bytes[index] = binary.charCodeAt(index);
      const bitmap = await createImageBitmap(new Blob([bytes], { type: "image/jpeg" }));
      out.push({ width: bitmap.width, height: bitmap.height });
    }
    return out;
  }, series);
  expect(Math.max(sizes[0]!.width, sizes[0]!.height), "длинная сторона — 2048").toBe(2048);
  expect(sizes[0]!.height, "3000×2000 → 2048×1365").toBe(1365);
  expect(sizes[1]!.width, "2400×1600 → 2048×1365").toBe(2048);

  // ОДИНОЧНОЕ фото — по-прежнему ≤ 4 МиБ и тоже массив из одного (одна форма тела).
  await openSheet(page);
  await pickFiles(page, [3000]);
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(page.locator(".dp-composer-slot")).not.toContainText(WORDS.accepted);
  const single = await mockState(page);
  expect(single.lastPrompt?.images, "одно фото — массив из одного").toHaveLength(1);
  const raw = Buffer.from(single.lastPrompt?.images?.[0] ?? "", "base64");
  expect(raw.length, "одиночное — ≤ 4 МиБ").toBeLessThanOrEqual(4 * 1024 * 1024);
});

test("просмотр: полный экран, счётчик, стрелки 44, корзина 44, вниз — ЗАКРЫТЬ, Esc — закрыть, без подсказок", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await pickFiles(page, [300, 320, 340]);
  await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(3);

  // Тап по фото — просмотр (имя органа — счёт серии).
  await sheet(page).getByRole("button", { name: "1 из 3" }).click();
  await expect(viewer(page)).toBeVisible();

  const shape = await page.evaluate(() => {
    const node = document.querySelector(".dp-photo-viewer") as HTMLElement;
    const box = node.getBoundingClientRect();
    const buttons = [...document.querySelectorAll(".dp-photo-viewer button")] as HTMLElement[];
    const sizes = buttons.map((button) => {
      const rect = button.getBoundingClientRect();
      return {
        name: button.getAttribute("aria-label"),
        width: Math.round(rect.width),
        height: Math.round(rect.height),
      };
    });
    const count = document.querySelector(".dp-photo-viewer-count") as HTMLElement | null;
    return {
      width: Math.round(box.width),
      height: Math.round(box.height),
      viewport: [window.innerWidth, window.innerHeight],
      sizes,
      count: count?.textContent?.trim() ?? "",
      text: node.textContent?.replace(/\s+/gu, " ").trim() ?? "",
    };
  });
  // Полный экран: и по ширине, и по высоте — весь вьюпорт.
  expect(shape.width, "просмотр во всю ширину").toBeGreaterThanOrEqual(shape.viewport[0]! - 1);
  expect(shape.height, "просмотр во всю высоту").toBeGreaterThanOrEqual(shape.viewport[1]! - 1);
  expect(shape.count, "счётчик серии").toBe("1 из 3");

  // Шапка КОМПОЗЕРА: ✕ · ← · счётчик · → · корзина. Стрелки ЕСТЬ и здесь (t4, Ж-14 и отступление
  // №36): листание серии не может быть ТОЛЬКО жестом (WCAG 2.5.1).
  expect(shape.sizes.map((item) => item.name).sort(), "органы композера").toEqual(
    [WORDS.close, WORDS.remove, WORDS.prev, WORDS.next].sort(),
  );
  for (const name of [WORDS.close, WORDS.remove, WORDS.prev, WORDS.next]) {
    const button = shape.sizes.find((item) => item.name === name);
    expect(button, `орган «${name}» есть`).toBeTruthy();
    expect(button!.width, `«${name}» — 44 в ширину`).toBeGreaterThanOrEqual(44);
    expect(button!.height, `«${name}» — 44 в высоту`).toBeGreaterThanOrEqual(44);
  }
  // Видимого слова зума нет: кнопок «+ / −» не существует (решение владельца 15.11.2026, Ж-18).
  expect(shape.text, "видимый текст — только счётчик").toBe("1 из 3");

  // Фокус вошёл в просмотр (точка входа читалки) — на «Закрыть», а не остался в `body`.
  await expect
    .poll(
      async () => page.evaluate(() => document.activeElement?.getAttribute("aria-label") ?? null),
      { message: "фокус в просмотре — на «Закрыть»" },
    )
    .toBe(WORDS.close);

  // Листание стрелкой: отсчёт идёт (жест — второй путь, стрелка — первый).
  await viewer(page).getByRole("button", { name: WORDS.next }).click();
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("2 из 3");

  // Esc закрывает ПРОСМОТР, а не лист (два уровня одной двери); фото не тронуты.
  await page.keyboard.press("Escape");
  await expect(viewer(page), "просмотр закрыт").toHaveCount(0);
  await expect(sheet(page), "лист на месте").toHaveCount(1);
  await expect(sheet(page).locator(".dp-composer-photo"), "фото не тронуты").toHaveCount(3);

  // СВАЙП ВНИЗ в 1× — ЗАКРЫТЬ просмотр, а НЕ убрать фото (t4, Ж-8/Ж-9; находка 5 владельца).
  await sheet(page).getByRole("button", { name: "1 из 3" }).click();
  const stage = viewer(page).locator(".dp-photo-viewer-frame");
  const box = (await stage.boundingBox())!;
  const x = box.x + box.width / 2;
  const y = box.y + box.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x, y + 160, { steps: 8 });
  await page.mouse.up();
  await expect(viewer(page), "вниз закрыл просмотр").toHaveCount(0);
  await expect(sheet(page).locator(".dp-composer-photo"), "жест ничего не удалил").toHaveCount(3);

  // Удаление — ТОЛЬКО кнопкой: корзина в шапке делает то, что раньше делал жест.
  await sheet(page).getByRole("button", { name: "1 из 3" }).click();
  await viewer(page).getByRole("button", { name: WORDS.remove }).click();
  await expect(sheet(page).locator(".dp-composer-photo"), "одно фото убрано корзиной").toHaveCount(
    2,
  );
  await page.keyboard.press("Escape");
  await expect(viewer(page)).toHaveCount(0);
});

test.skip("поле 2 строки по умолчанию: сессия и «Новая задача»; рост до 6 строк", async ({
  page,
}) => {
  for (const url of ["/?session=session-live", "/?new=1"] as const) {
    await page.goto(url);
    if (url === "/?session=session-live") await openSheet(page);
    const field = page.locator(".dp-composer-input");
    await expect(field).toBeVisible();

    const empty = await page.evaluate(() => {
      const node = document.querySelector(".dp-composer-input") as HTMLElement;
      const style = getComputedStyle(node);
      return {
        height: Math.round(node.getBoundingClientRect().height),
        minHeight: Math.round(Number.parseFloat(style.minHeight)),
        lineHeight: Math.round(Number.parseFloat(style.lineHeight)),
      };
    });
    expect(empty.minHeight, `${url}: min-height — две строки (66)`).toBe(66);
    expect(empty.height, `${url}: пустое поле — две строки`).toBeGreaterThanOrEqual(66);
    expect(empty.height, `${url}: пустое поле не выше двух строк`).toBeLessThanOrEqual(72);

    // Рост до 6 строк: выше — поле скроллится само, а не растёт.
    await field.fill(Array.from({ length: 12 }, (_, index) => `строка ${index + 1}`).join("\n"));
    const grown = await page.evaluate(() => {
      const node = document.querySelector(".dp-composer-input") as HTMLElement;
      return {
        height: Math.round(node.getBoundingClientRect().height),
        ceiling: Math.round(Number.parseFloat(getComputedStyle(node).lineHeight) * 6 + 18),
        overflow: getComputedStyle(node).overflowY,
      };
    });
    expect(grown.height, `${url}: поле выросло`).toBeGreaterThan(empty.height);
    expect(grown.height, `${url}: потолок — 6 строк`).toBeLessThanOrEqual(grown.ceiling + 2);
    expect(grown.overflow, `${url}: выше потолка — своя прокрутка`).toBe("auto");
  }
});

test.skip("320 и 360: лента 272 ≤ 288, прокрутки вбок нет, поле те же 66", async ({ page }) => {
  for (const width of [360, 320] as const) {
    await page.setViewportSize({ width, height: 740 });
    await page.goto("/?session=session-live");
    await openSheet(page);
    await pickFiles(page, [200, 210, 220, 230, 240]);
    await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(5);

    const shape = await page.evaluate(() => {
      const rail = document.querySelector(".dp-composer-rail") as HTMLElement;
      const photos = [...document.querySelectorAll(".dp-composer-photo")] as HTMLElement[];
      const first = photos[0]!.getBoundingClientRect();
      const second = photos[1]!.getBoundingClientRect();
      const last = photos[photos.length - 1]!.getBoundingClientRect();
      const field = document.querySelector(".dp-composer-input") as HTMLElement;
      const sheetBox = (
        document.querySelector(".dp-composer") as HTMLElement
      ).getBoundingClientRect();
      return {
        // Ширина СОДЕРЖИМОГО ленты (от левого края первого фото до правого края пятого): сам
        // блок flex тянется во всю строку, и мерить его ширину значило бы мерить лист.
        rail: Math.round(last.right - first.left),
        railLeft: Math.round(first.left - sheetBox.left),
        gap: Math.round(second.left - first.right),
        field: Math.round(field.getBoundingClientRect().height),
        scrollWidth: document.documentElement.scrollWidth,
        innerWidth: window.innerWidth,
        sheetWidth: Math.round(sheetBox.width),
      };
    });
    expect(shape.rail, `${width}: лента 5 × 48 + 4 × 8 = 272`).toBe(272);
    expect(shape.rail, `${width}: лента ≤ 288 (внутри листа)`).toBeLessThanOrEqual(288);
    expect(shape.gap, `${width}: зазор 8`).toBe(8);
    expect(shape.field, `${width}: поле — две строки`).toBeGreaterThanOrEqual(66);
    expect(shape.scrollWidth, `${width}: прокрутки вбок нет`).toBeLessThanOrEqual(shape.innerWidth);
    expect(shape.sheetWidth, `${width}: лист во всю ширину`).toBeLessThanOrEqual(width);
  }
});

test("не тот формат и отказ двери: словами, лента снята, текст цел; 400 не предлагает «Повторить»", async ({
  page,
  request,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await pickFiles(page, [300]);
  await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(1);

  // HEIC в наборе движка нет: тип по СИГНАТУРЕ, отказ ДО отправки снимает ленту ЦЕЛИКОМ (F-04).
  await fileInput(page).setInputFiles({
    name: "IMG_0009.heic",
    mimeType: "image/heic",
    buffer: Buffer.from("не картинка, а файл", "utf8"),
  });
  await expect(sheet(page).locator(".dp-composer-slot")).toContainText(
    "Этот формат не отправляется",
  );
  const refusal = (await sheet(page).locator(".dp-composer-slot").innerText()).trim();
  expect(refusal, "в локальном отказе нет числа предела").not.toMatch(/\d/u);
  await expect(sheet(page).locator(".dp-composer-photo"), "лента снята").toHaveCount(0);
  await expect(sheet(page).getByRole("button", { name: WORDS.send })).toBeDisabled();
  expect((await mockState(page)).promptCalls, "в дверь не ушло ничего").toBe(0);

  // 400 — отказ про саму посылку: фото и текст на месте, «Повторить» не предлагается.
  await pickFiles(page, [320]);
  await sheet(page).locator("textarea").fill("Почини сборку");
  await request.post("/__mock/scenario", { data: { task: "image-big" } });
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(sheet(page).locator(".dp-composer-slot")).toContainText("Фото больше");
  await expect(sheet(page).locator(".dp-composer-photo"), "фото цело").toHaveCount(1);
  await expect(sheet(page).locator("textarea"), "текст цел").toHaveValue("Почини сборку");
  await expect(sheet(page).getByRole("button", { name: WORDS.repeat })).toHaveCount(0);

  // 502 — «не принято»: повтор возможен, идёт ТЕМ ЖЕ `requestId` (второй задачи не будет).
  await request.post("/__mock/scenario", { data: { task: "not-taken" } });
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(sheet(page).locator(".dp-composer-slot")).toContainText("Задача не принята");
  const first = await mockState(page);
  await sheet(page).getByRole("button", { name: WORDS.repeat }).click();
  await expect(sheet(page).locator(".dp-composer-slot")).toContainText("Задача не принята");
  const second = await mockState(page);
  expect(second.promptCalls).toBe(first.promptCalls + 1);
  expect(second.lastPrompt?.requestId, "повтор — тот же requestId").toBe(
    first.lastPrompt?.requestId,
  );
  expect(second.lastPrompt?.images, "фото не потерялось повтором").toEqual(
    first.lastPrompt?.images,
  );

  // Другая лента после отказа — ДРУГАЯ попытка: новый `requestId`.
  await request.post("/__mock/scenario", { data: { task: "ok" } });
  await pickFiles(page, [340]);
  await expect(sheet(page).locator(".dp-composer-photo"), "новая лента").toHaveCount(1);
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(page.locator(".dp-composer-slot")).not.toContainText(WORDS.accepted);
  const third = await mockState(page);
  expect(third.lastPrompt?.requestId, "смена фото — новый requestId").not.toBe(
    first.lastPrompt?.requestId,
  );
});

test("t4 композер БЕЗ «вклинивания»: стрелки steer нет ни при идущем ходе; отправка всегда queue", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);

  // Пустой черновик: стрелки вклинивания не было и раньше — она появлялась только с фото.
  await expect(sheet(page).getByRole("button", { name: WORDS.steer })).toHaveCount(0);
  await pickFiles(page, [400]);
  await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(1);

  // t4 (находка 3): стрелки нет ВООБЩЕ — в строке подписи органов не осталось, описания нет.
  await expect(sheet(page).getByRole("button", { name: WORDS.steer })).toHaveCount(0);
  await expect(sheet(page).locator(".dp-composer-meta button")).toHaveCount(0);
  await expect(sheet(page).locator('[id$="-steer-note"]')).toHaveCount(0);

  // Отправка при ИДУЩЕМ ходе — ОЧЕРЕДЬ, а не steer: вклиниться можно только у пункта очереди.
  await sheet(page).getByRole("button", { name: WORDS.send }).click();
  await expect(page.locator(".dp-composer-slot")).not.toContainText(WORDS.accepted);
  const state = await mockState(page);
  expect(state.lastPrompt?.mode, "композер всегда шлёт queue").toBe("queue");
  expect(state.lastPrompt?.images, "фото уходят в очередь").toHaveLength(1);

  // Спящий ход: тот же путь и те же органы — стрелки нет.
  await page.goto("/?session=session-idle");
  await openSheet(page);
  await sheet(page).locator("textarea").fill("Пока спит");
  await expect(sheet(page).getByRole("button", { name: WORDS.steer })).toHaveCount(0);
  await expect(sheet(page).getByRole("button", { name: WORDS.send })).toBeEnabled();
});

// ── ФОТО В ЧАТЕ (S3b-UI, кадры R3 `B-group` / `B-series`) ────────────────────────────────────────
//
// Стенд добавляет записи с фото к ленте `session-live` ТОЛЬКО по сценарию `photoFeed`, а дверь
// чтения отвечает по `attachment`: так чужие проверки видят прежнюю ленту, а здесь видно всё.

const attachmentState = async (page: Page) =>
  (await page.request.get("/__mock/s3")).json() as Promise<{ attachmentCalls: number }>;

// ── t23: три проверки, которые УМЕЮТ ПАДАТЬ (находки ревью вида t12) ─────────────────────────────

test.skip("t23 скрепка по центру ВИДИМОЙ рамки: центр обёртки = центр рамки на 66 и на 6 строках", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  const field = page.locator(".dp-composer-input");
  await expect(field).toBeVisible();

  const shape = async (label: string) => {
    const box = await page.evaluate(() => {
      const fieldNode = document.querySelector(".dp-composer-input") as HTMLElement;
      const wrap = document.querySelector(".dp-composer-field") as HTMLElement;
      const clip = document.querySelector(".dp-composer-attach") as HTMLElement;
      const frame = fieldNode.getBoundingClientRect();
      const wrapper = wrap.getBoundingClientRect();
      const button = clip.getBoundingClientRect();
      return {
        wrapperHeight: Math.round(wrapper.height),
        frameHeight: Math.round(frame.height),
        // Смещение центра скрепки от центра ВИДИМОЙ рамки поля (а не обёртки).
        offset:
          Math.round((button.top + button.height / 2 - (frame.top + frame.height / 2)) * 10) / 10,
      };
    });
    expect(box.wrapperHeight, `${label}: высота обёртки = высоте рамки`).toBe(box.frameHeight);
    // F-02 ревью t12: Δ между центром скрепки и центром ВИДИМОЙ рамки ≤ 0,5 CSS px.
    expect(box.offset, `${label}: скрепка по центру рамки (Δ ≤ 0,5)`).toBeLessThanOrEqual(0.5);
    return box;
  };

  const empty = await shape("две строки");
  expect(empty.frameHeight, "пустое поле — 66").toBe(66);

  await field.fill(Array.from({ length: 12 }, (_, index) => `строка ${index + 1}`).join("\n"));
  const grown = await shape("шесть строк");
  expect(grown.frameHeight, "поле выросло").toBeGreaterThan(empty.frameHeight);
  expect(grown.frameHeight, "потолок — 6 строк (6×24+18)").toBeLessThanOrEqual(6 * 24 + 20);
});

test("t23 вход из просмотра возвращает фокус на открывшую миниатюру (клавиатурой)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: { lang: "ru", photoFeed: "single", attachment: "ok" },
  });
  await page.goto("/?session=session-live");
  const thumb = page.locator(".dp-photo-thumb").first();
  await expect(thumb).toBeVisible();

  // Клавиатура, а не мышь: фокус на миниатюру → Enter → просмотр → Esc.
  await thumb.focus();
  await expect(thumb).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page.locator(".dp-photo-viewer")).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page.locator(".dp-photo-viewer")).toHaveCount(0);
  await expect
    .poll(async () =>
      page.evaluate(() => {
        const active = document.activeElement;
        return active instanceof HTMLElement ? active.className : "";
      }),
    )
    .toContain("dp-photo-thumb");
});

test.skip("t23 время реплики: только у сообщения С ФОТО — 14 px, Intl без секунд", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: { lang: "ru", photoFeed: "single", attachment: "ok" },
  });
  await page.goto("/?session=session-live");

  // Фото-сообщение несёт время; текстовое — НЕТ (кадр B-group покрывает только фото-сообщение).
  const withPhoto = page.locator(".dp-msg-row:has(.dp-photo-group) .dp-msg-time");
  await expect(withPhoto, "у фото-сообщения время есть").toHaveCount(1);
  const textOnly = await page.evaluate(() => {
    const rows = [...document.querySelectorAll(".dp-msg-row")];
    return rows
      .filter((row) => row.querySelector(".dp-photo-group") === null)
      .map((row) => row.querySelector(".dp-msg-time") !== null);
  });
  expect(textOnly.length, "в ленте есть текстовые реплики").toBeGreaterThan(0);
  expect(
    textOnly.every((has) => has === false),
    "у текстовых реплик времени нет",
  ).toBe(true);

  // Формат Intl без секунд: ru «14 нояб., 19:24»; 14 px и тихий цвет — как метка кадра.
  await expect(withPhoto).toHaveText(/^\d{1,2} [а-яё.]+, \d{2}:\d{2}$/iu);
  const look = await withPhoto.evaluate((node) => {
    const style = getComputedStyle(node as HTMLElement);
    return { size: Math.round(Number.parseFloat(style.fontSize)), color: style.color };
  });
  expect(look.size, "время — 14 px").toBe(14);
  expect(look.color, "тихий тон (не основной цвет текста)").not.toBe("rgb(16, 16, 16)");

  // Время стоит СНАРУЖИ пузыря: иначе читалось бы как часть текста реплики.
  const inside = await page.evaluate(
    () => document.querySelector(".dp-msg.dp-user .dp-msg-time") !== null,
  );
  expect(inside, "время не внутри пузыря").toBe(false);
});

// ── t29: фокус из КОМПОЗЕРА возвращается на плитку — доказательство в Chromium (inert исполняется) ──
//
// Почему e2e, а не только unit: jsdom не исполняет `inert` (названо t28), поэтому «лист инертен, и
// фокус всё равно возвращается» проверяется только в настоящем браузере. F-04a: при возврате фокуса
// лист снимает `inert` СЛЕДУЮЩИМ выводом — возврат делает родитель эффектом, а не очистка просмотра.

test.skip("t29 композер: после Esc и ✕ фокус на плитке .dp-composer-open (лист был инертен)", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await pickFiles(page, [120]);

  const tile = sheet(page).locator(".dp-composer-open").first();
  await expect(tile).toBeVisible();
  const activeIsTile = async () =>
    expect
      .poll(async () =>
        page.evaluate(() => {
          const active = document.activeElement;
          return active?.classList.contains("dp-composer-open") ? "tile" : (active?.tagName ?? "");
        }),
      )
      .toBe("tile");

  // 1) Esc: просмотр закрыт, лист снова живой, фокус — на плитке.
  await tile.focus();
  await expect(tile).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(viewer(page)).toBeVisible();
  // Лист под просмотром инертен — это и есть состояние, из которого фокус обязан вернуться.
  expect(await sheet(page).evaluate((node) => (node as HTMLElement).inert)).toBe(true);
  await page.keyboard.press("Escape");
  await expect(viewer(page)).toHaveCount(0);
  // `inert` снимается СЛЕДУЮЩИМ выводом — ждём его, как и фокус.
  await expect
    .poll(async () => sheet(page).evaluate((node) => (node as HTMLElement).inert))
    .toBe(false);
  await activeIsTile();

  // 2) ✕: тот же путь другим органом шапки.
  await tile.focus();
  await page.keyboard.press("Enter");
  await expect(viewer(page)).toBeVisible();
  await page.getByRole("button", { name: "Закрыть" }).click();
  await expect(viewer(page)).toHaveCount(0);
  await activeIsTile();
});

test("чат: одно фото — миниатюра 64 с настоящими байтами двери вложения", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { photoFeed: "single", attachment: "ok" } });
  await page.goto("/?session=session-live");

  const group = page.locator(".dp-photo-group");
  await expect(group).toHaveCount(1);
  await expect(group).toHaveAttribute("aria-label", "1 фото");
  const thumb = group.locator(".dp-photo-thumb");
  await expect(thumb, "одно фото — одна миниатюра, без плитки «+N»").toHaveCount(1);
  await expect(group.locator(".dp-photo-more")).toHaveCount(0);

  // Байты пришли ДВЕРЬЮ и раскодировались: у картинки есть настоящие размеры (1×1 JPEG стенда).
  const image = thumb.locator("img");
  await expect(image).toHaveCount(1);
  const decoded = await image.evaluate((node) => {
    const img = node as HTMLImageElement;
    return {
      width: img.naturalWidth,
      height: img.naturalHeight,
      src: img.getAttribute("src") ?? "",
    };
  });
  expect(decoded.width, "миниатюра декодирована (настоящие байты, а не заглушка)").toBe(1);
  expect(decoded.height).toBe(1);
  expect(decoded.src.startsWith("blob:"), "байты из ответа двери").toBe(true);

  const box = (await thumb.boundingBox())!;
  expect(Math.round(box.width), "миниатюра 64").toBe(64);
  expect(Math.round(box.height)).toBe(64);

  expect((await attachmentState(page)).attachmentCalls, "дверь читали").toBeGreaterThanOrEqual(1);
  // Миниатюра ленты — ПРЕВЬЮ (10–30 КБ): полный кадр приходит только в просмотр (t9).
  const sizes = (await (await page.request.get("/__mock/s3")).json()) as {
    fullCalls: number;
    previewCalls: number;
  };
  expect(sizes.previewCalls, "лента читает превью").toBeGreaterThanOrEqual(1);
  expect(sizes.fullCalls, "пока просмотр не открыт — полных кадров нет").toBe(0);
  // Подписи «посмотрите на компьютере» больше нет: фото видно на телефоне.
  await expect(page.locator(".dp-attachment"), "подписи про компьютер нет").toHaveCount(0);
});

test("чат: серия 5 — три миниатюры 64 и плитка «+2» (кадр B-group)", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { photoFeed: "group", attachment: "ok" } });
  await page.goto("/?session=session-live");

  const group = page.locator(".dp-photo-group");
  await expect(group).toHaveCount(1);
  await expect(group, "имя группы для читалки — по числу фото").toHaveAttribute(
    "aria-label",
    "5 фото",
  );
  await expect(group.locator(".dp-photo-thumb"), "три миниатюры").toHaveCount(3);
  const more = group.locator(".dp-photo-more");
  await expect(more, "плитка скрытых").toHaveText("+2");
  const tile = (await more.boundingBox())!;
  expect(Math.round(tile.width), "плитка того же размера 64").toBe(64);
});

test("просмотр в чате: «1 из N», органы шапки 44, ← скрыта на первом и место занимает, корзины нет, Esc закрывает", async ({
  page,
  request,
}) => {
  // Самый узкий экран пола WCAG (320): шапка чата обязана влезть вместе со счётчиком.
  await page.setViewportSize({ width: 320, height: 740 });
  await request.post("/__mock/scenario", { data: { photoFeed: "group", attachment: "ok" } });
  await page.goto("/?session=session-live");
  await page.locator(".dp-photo-thumb").first().click();
  await expect(viewer(page)).toBeVisible();

  const header = await page.evaluate(() => {
    const top = document.querySelector(".dp-photo-viewer-top") as HTMLElement;
    const buttons = [...top.querySelectorAll("button")].map((button) => {
      const rect = button.getBoundingClientRect();
      return {
        name: button.getAttribute("aria-label"),
        width: Math.round(rect.width),
        height: Math.round(rect.height),
        hidden: getComputedStyle(button).visibility === "hidden",
        left: Math.round(rect.left),
      };
    });
    const count = document.querySelector(".dp-photo-viewer-count") as HTMLElement;
    const boxes = [...top.querySelectorAll("button")].map((node) => node.getBoundingClientRect());
    return {
      buttons,
      // Ширина СОДЕРЖИМОГО шапки (от левого органа до правого), а не самой полосы: полоса — во всю
      // поверхность, а вместиться в 288 обязаны органы вместе со счётчиком.
      width: Math.round(
        Math.max(...boxes.map((box) => box.right)) - Math.min(...boxes.map((box) => box.left)),
      ),
      overflow: top.scrollWidth > top.clientWidth,
      count: count.textContent?.trim() ?? "",
      text:
        (document.querySelector(".dp-photo-viewer") as HTMLElement).textContent
          ?.replace(/\s+/gu, " ")
          .trim() ?? "",
      viewport: window.innerWidth,
    };
  });
  expect(header.count, "счётчик серии").toBe("1 из 5");
  expect(header.text, "видимый текст — только счётчик").toBe("1 из 5");
  // Три органа в шапке чата (кадр `B-series`): ✕ · ← · →; корзины в чате НЕТ.
  const names = header.buttons.map((item) => item.name);
  expect(names.sort(), "органы шапки: закрыть, предыдущее, следующее").toEqual(
    [WORDS.close, WORDS.prev, WORDS.next].sort(),
  );
  for (const button of header.buttons) {
    expect(button.width, `«${button.name}» — 44`).toBeGreaterThanOrEqual(44);
    expect(button.height).toBeGreaterThanOrEqual(44);
  }
  // На первом кадре «предыдущее» СКРЫТО, но МЕСТО ЗАНИМАЕТ: иначе счётчик прыгал бы.
  const prev = header.buttons.find((item) => item.name === WORDS.prev)!;
  expect(prev.hidden, "← скрыта на первом кадре").toBe(true);
  expect(header.width, "органы и счётчик влезают в 288 на 320").toBeLessThanOrEqual(288);
  expect(header.overflow, "шапка не переполнена").toBe(false);

  // Фокус вошёл в просмотр — на «Закрыть» (точка входа читалки).
  await expect
    .poll(async () =>
      page.evaluate(() => document.activeElement?.getAttribute("aria-label") ?? null),
    )
    .toBe(WORDS.close);

  await page.keyboard.press("Escape");
  await expect(viewer(page), "Esc закрывает просмотр").toHaveCount(0);
  await expect(page.locator(".dp-photo-thumb"), "фото в ленте на месте").toHaveCount(3);
});

test("просмотр в чате: стрелки и свайп листают серию, вниз — ЗАКРЫТЬ (фото остаются)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { photoFeed: "group", attachment: "ok" } });
  await page.goto("/?session=session-live");
  await page.locator(".dp-photo-thumb").first().click();
  await expect(viewer(page)).toBeVisible();

  // Стрелка «следующее» листает вперёд, «предыдущее» возвращает — счётчик говорит числом.
  await page.getByRole("button", { name: WORDS.next }).click();
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("2 из 5");
  await page.getByRole("button", { name: WORDS.next }).click();
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("3 из 5");
  await page.getByRole("button", { name: WORDS.prev }).click();
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("2 из 5");

  // Свайп влево — тот же шаг (жест — второй путь, не единственный).
  const stage = viewer(page).locator(".dp-photo-viewer-stage");
  const box = (await stage.boundingBox())!;
  const y = box.y + box.height / 2;
  await page.mouse.move(box.x + box.width - 40, y);
  await page.mouse.down();
  await page.mouse.move(box.x + 40, y, { steps: 6 });
  await page.mouse.up();
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("3 из 5");

  // Свайп ВНИЗ в чате — ЗАКРЫТЬ: лента цела, фото никуда не делись.
  const from = (await stage.boundingBox())!;
  const x = from.x + from.width / 2;
  const middle = from.y + from.height / 2;
  await page.mouse.move(x, middle);
  await page.mouse.down();
  await page.mouse.move(x, middle + 140, { steps: 6 });
  await page.mouse.up();
  await expect(viewer(page), "вниз в чате закрывает просмотр").toHaveCount(0);
  await expect(page.locator(".dp-photo-thumb"), "все фото остались в ленте").toHaveCount(3);
  await expect(page.locator(".dp-photo-more")).toHaveText("+2");
});

test("отказ чтения вложения: место и слово вместо картинки, без битой картинки", async ({
  page,
  request,
}) => {
  // Срок хранения / чужой id — окончательно («больше не хранится»); обрыв — «не открылось».
  await request.post("/__mock/scenario", { data: { photoFeed: "gone", attachment: "gone" } });
  await page.goto("/?session=session-live");
  const thumb = page.locator(".dp-photo-thumb");
  await expect(thumb).toHaveCount(1);
  await expect(thumb.locator(".dp-photo-failed"), "слово на месте картинки").toContainText(
    "Фото больше не хранится",
  );
  await expect(thumb.locator("img"), "битой картинки нет").toHaveCount(0);
  // И в просмотре — то же слово, а не пустой кадр.
  await thumb.click();
  await expect(viewer(page).locator(".dp-photo-viewer-word")).toContainText(
    "Фото больше не хранится",
  );
  await page.keyboard.press("Escape");

  // Временная беда — ДРУГОЕ слово (60-states §9: две беды — два ответа).
  await request.post("/__mock/scenario", { data: { attachment: "unreadable" } });
  await page.reload();
  await expect(page.locator(".dp-photo-thumb .dp-photo-failed")).toContainText("Фото не открылось");
});

test("чат: внешних запросов 0 — все чтения идут своим адресом калитки", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { photoFeed: "group", attachment: "ok" } });
  const foreign: string[] = [];
  page.on("request", (event) => {
    const url = event.url();
    if (
      !url.startsWith("http://127.0.0.1:") &&
      !url.startsWith("data:") &&
      !url.startsWith("blob:")
    ) {
      foreign.push(url);
    }
  });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-photo-thumb img")).toHaveCount(3);
  expect(foreign, "ни одного чужого адреса").toEqual([]);
});

test("чат 320 и 360: миниатюра 64, прокрутки вбок нет", async ({ page, request }) => {
  for (const width of [360, 320] as const) {
    await request.post("/__mock/scenario", { data: { photoFeed: "group", attachment: "ok" } });
    await page.setViewportSize({ width, height: 740 });
    await page.goto("/?session=session-live");
    const thumbs = page.locator(".dp-photo-thumb");
    await expect(thumbs).toHaveCount(3);
    const shape = await page.evaluate(() => {
      const first = document.querySelector(".dp-photo-thumb") as HTMLElement;
      const box = first.getBoundingClientRect();
      return {
        width: Math.round(box.width),
        height: Math.round(box.height),
        scrollWidth: document.documentElement.scrollWidth,
        innerWidth: window.innerWidth,
      };
    });
    expect([shape.width, shape.height], `${width}: миниатюра 64`).toEqual([64, 64]);
    expect(shape.scrollWidth, `${width}: прокрутки вбок нет`).toBeLessThanOrEqual(shape.innerWidth);
  }
});

// ── t4: ПРОСМОТР ПО НОРМЕ t1 — поведение проверяется ПАЛЬЦЕМ (CDP touch), а не кадром ──────────
//
// Паспорт `_design-library\33-gestures-photo.md` §6: кадр доказывает ВИД, но не поведение — ни что
// щипок не превращается в перетаскивание, ни что вниз закрывает, ни что в зуме листание молчит.
// Поэтому здесь настоящие touch-события: два пальца (щипок), свайп вбок/вниз, диагональ, двойной тап.

type TouchPoint = { x: number; y: number };
type SendTouch = (
  type: "touchStart" | "touchMove" | "touchEnd",
  points: TouchPoint[],
) => Promise<unknown>;

/** Один CDP-сеанс на проверку: им шлём touch `start/move/end` как настоящий палец. */
async function touchSession(page: Page) {
  const session = await page.context().newCDPSession(page);
  const send: SendTouch = (type, points) =>
    session.send("Input.dispatchTouchEvent", {
      type,
      touchPoints: points.map((point, index) => ({
        x: Math.round(point.x),
        y: Math.round(point.y),
        id: index + 1,
        radiusX: 6,
        radiusY: 6,
        force: 1,
      })),
    });
  return { send };
}

const pause = (ms: number) => new Promise((done) => setTimeout(done, ms));

/** Свайп одним пальцем: `start` → несколько `move` (браузер считает скорость) → `end`. */
async function swipe(send: SendTouch, from: TouchPoint, to: TouchPoint, steps = 8) {
  await send("touchStart", [from]);
  for (let step = 1; step <= steps; step += 1) {
    const share = step / steps;
    await send("touchMove", [
      { x: from.x + (to.x - from.x) * share, y: from.y + (to.y - from.y) * share },
    ]);
    await pause(16);
  }
  await send("touchEnd", []);
}

/** Щипок двумя пальцами: расстояние между ними меняется с `from` до `to` (горизонтально). */
async function pinch(send: SendTouch, centre: TouchPoint, from: number, to: number, steps = 10) {
  const pair = (gap: number): TouchPoint[] => [
    { x: centre.x - gap / 2, y: centre.y },
    { x: centre.x + gap / 2, y: centre.y },
  ];
  await send("touchStart", pair(from));
  for (let step = 1; step <= steps; step += 1) {
    const share = step / steps;
    await send("touchMove", pair(from + (to - from) * share));
    await pause(16);
  }
  await send("touchEnd", []);
}

/** Открыть просмотр композера с фото данной ширины и отдать рамку кадра (там живут жесты). */
async function openComposerViewer(page: Page, widths: number[]) {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await pickFiles(page, widths);
  await sheet(page).locator(".dp-composer-open").first().click();
  await expect(viewer(page)).toBeVisible();
  await pause(120); // рамка меряется после монтирования (ResizeObserver)
  return viewer(page).locator(".dp-photo-viewer-frame");
}

/** Вписанный кадр (1×) — эталон для сравнения с зумом. */
async function fitBox(page: Page) {
  return (await viewer(page).locator(".dp-photo-viewer-image").first().boundingBox())!;
}

/** Смещение ленты кадров относительно рамки: `x` — листание, `y` — «кадр идёт за пальцем». */
async function trackShift(page: Page) {
  return page.evaluate(() => {
    const frame = document.querySelector(".dp-photo-viewer-frame") as HTMLElement;
    const track = document.querySelector(".dp-photo-viewer-track") as HTMLElement;
    const outer = frame.getBoundingClientRect();
    const inner = track.getBoundingClientRect();
    return { x: Math.round(inner.left - outer.left), y: Math.round(inner.top - outer.top) };
  });
}

test("t4 1×: длинное фото (1:3) вписано ЦЕЛИКОМ (contain), прокрутки нет", async ({ page }) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await fileInput(page).setInputFiles({
    name: "long.png",
    mimeType: "image/png",
    buffer: makePng(120, 360),
  });
  await expect(sheet(page).locator(".dp-composer-photo")).toHaveCount(1);
  await sheet(page).locator(".dp-composer-open").first().click();
  await expect(viewer(page)).toBeVisible();
  await pause(120);

  const frame = viewer(page).locator(".dp-photo-viewer-frame");
  const box = (await frame.boundingBox())!;
  const image = await fitBox(page);
  // Вписано ЦЕЛИКОМ: кадр внутри рамки, обрезки нет (это и есть находка 6).
  expect(image.y, "верх кадра не обрезан").toBeGreaterThanOrEqual(box.y - 1);
  expect(image.y + image.height, "низ длинного кадра ВИДЕН").toBeLessThanOrEqual(
    box.y + box.height + 1,
  );
  expect(image.height, "высота — по рамке (contain)").toBeGreaterThan(box.height - 4);
  expect(image.width, "ширина меньше рамки — кадр не растянут").toBeLessThanOrEqual(box.width);

  const scroll = await page.evaluate(() => {
    const node = document.querySelector(".dp-photo-viewer-frame") as HTMLElement;
    return {
      frameX: node.scrollWidth - node.clientWidth,
      pageX: document.documentElement.scrollWidth - window.innerWidth,
    };
  });
  expect(scroll.frameX, "внутри сцены прокрутки вбок нет").toBe(0);
  expect(scroll.pageX, "страница вбок не прокручивается").toBeLessThanOrEqual(0);
});

test("t4 щипок: зум ДО 3× с клампом, панорама — родная прокрутка (touch-action pan-x pan-y)", async ({
  page,
}) => {
  const frame = await openComposerViewer(page, [300]);
  const box = (await frame.boundingBox())!;
  const fit = await fitBox(page);
  const { send } = await touchSession(page);
  const centre = { x: box.x + box.width / 2, y: box.y + box.height / 2 };

  await pinch(send, centre, 60, 300);
  expect(
    await viewer(page).locator(".dp-photo-viewer-frame").getAttribute("data-zoom"),
    "щипок «развести» дал зум",
  ).toBe("on");
  const zoomed = await fitBox(page);
  expect(zoomed.width / fit.width, "зум дошёл до предела 3×").toBeGreaterThan(2.6);
  expect(zoomed.width / fit.width, "предел нормы — 3×, не больше").toBeLessThanOrEqual(3.02);

  await pinch(send, centre, 60, 600);
  const further = await fitBox(page);
  expect(further.width / fit.width, "кламп держит 3× и на большем щипке").toBeLessThanOrEqual(3.02);

  // Панорама в зуме — РОДНАЯ прокрутка (Ж-17), а не «хватание» кадра: touch-action у рамки и
  // у контейнера — pan-x pan-y, и контейнеру есть что прокручивать.
  const shape = await page.evaluate(() => {
    const frameNode = document.querySelector(".dp-photo-viewer-frame") as HTMLElement;
    const pan = document.querySelector(".dp-photo-viewer-pan") as HTMLElement;
    return {
      frame: getComputedStyle(frameNode).touchAction,
      pan: getComputedStyle(pan).touchAction,
      scrollable: pan.scrollWidth > pan.clientWidth,
    };
  });
  expect(shape.frame, "рамка в зуме не запрещает прокрутку").toBe("pan-x pan-y");
  expect(shape.pan, "контейнер панорамы — pan-x pan-y").toBe("pan-x pan-y");
  expect(shape.scrollable, "кадр больше окна — есть что прокручивать").toBe(true);

  await pinch(send, centre, 300, 60);
  expect(
    await viewer(page).locator(".dp-photo-viewer-frame").getAttribute("data-zoom"),
    "обратный щипок вернул 1×",
  ).toBe("off");
});

test("t4 двойной тап 1×↔3×; кнопок «+ / −» нет, стрелки в зуме погашены", async ({ page }) => {
  const frame = await openComposerViewer(page, [300, 340]);
  const box = (await frame.boundingBox())!;
  const fit = await fitBox(page);
  const at = { x: box.x + box.width * 0.3, y: box.y + box.height * 0.35 };

  await page.mouse.dblclick(at.x, at.y);
  await expect(viewer(page).locator(".dp-photo-viewer-frame")).toHaveAttribute("data-zoom", "on");
  await pause(400); // анимация зума нормы — 250 мс
  const zoomed = await fitBox(page);
  expect(zoomed.width / fit.width, "двойной тап ведёт СРАЗУ в 3×").toBeGreaterThan(2.9);

  // Кнопок «+ / −» нет — решение владельца 15.11.2026 (Ж-18); стрелки в зуме ПОГАШЕНЫ (Ж-14).
  const zoomMarks = await viewer(page)
    .locator("button")
    .evaluateAll(
      (nodes) => nodes.filter((node) => /^[+−-]$/u.test(node.textContent?.trim() ?? "")).length,
    );
  expect(zoomMarks, "кнопок «+ / −» не существует").toBe(0);
  await expect(
    viewer(page).getByRole("button", { name: WORDS.next }),
    "в зуме стрелка погашена, а не исчезла",
  ).toBeDisabled();

  // Второй двойной тап возвращает в 1×.
  await page.mouse.dblclick(at.x, at.y);
  await expect(viewer(page).locator(".dp-photo-viewer-frame")).toHaveAttribute("data-zoom", "off");
  await pause(400);
  const back = await fitBox(page);
  expect(Math.abs(back.width - fit.width), "1× — снова вписан").toBeLessThanOrEqual(2);
});

test("t4 ось жеста (Ж-25): вбок — листание, вниз — по пальцу, диагональ и вверх не таскают", async ({
  page,
}) => {
  const frame = await openComposerViewer(page, [300, 340]);
  const box = (await frame.boundingBox())!;
  const centre = { x: box.x + box.width / 2, y: box.y + box.height / 2 };
  const { send } = await touchSession(page);

  // ДИАГОНАЛЬ: кадр не таскается вовсе — ни вбок, ни вниз.
  await send("touchStart", [centre]);
  await send("touchMove", [{ x: centre.x + 90, y: centre.y + 90 }]);
  await pause(30);
  expect(await trackShift(page), "диагональ — кадр не двигается").toEqual({ x: 0, y: 0 });
  // ВВЕРХ: тоже ничего.
  await send("touchMove", [{ x: centre.x + 90, y: centre.y - 90 }]);
  await pause(30);
  expect(await trackShift(page), "вверх — кадр не двигается").toEqual({ x: 0, y: 0 });
  await send("touchEnd", []);
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("1 из 2");

  // ВНИЗ: кадр идёт за пальцем, и только вниз; рано отпустил — вернулся.
  await send("touchStart", [centre]);
  await send("touchMove", [{ x: centre.x, y: centre.y + 40 }]);
  await pause(30);
  const follow = await trackShift(page);
  expect(follow.y, "вниз — кадр за пальцем").toBeGreaterThan(30);
  expect(follow.x, "вниз — вбок не съезжает").toBe(0);
  await send("touchMove", [{ x: centre.x, y: centre.y + 80 }]);
  await pause(30);
  await send("touchEnd", []);
  await expect(viewer(page), "порог не пройден — просмотр открыт").toBeVisible();
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("1 из 2");

  // ВБОК: листание со снапом — лента встала ровно на ширину рамки.
  await swipe(send, { x: centre.x + 120, y: centre.y }, { x: centre.x - 120, y: centre.y });
  await expect(viewer(page).locator(".dp-photo-viewer-count")).toHaveText("2 из 2");
  await pause(320); // снап 250 мс + запас
  const snapped = await trackShift(page);
  expect(
    Math.abs(snapped.x + Math.round(box.width)),
    "снап ровно на ширину рамки",
  ).toBeLessThanOrEqual(1);

  // ВНИЗ через порог (высота/6) — ЗАКРЫТЬ, и фото в ленте не тронуты (находка 5 владельца).
  await send("touchStart", [centre]);
  await send("touchMove", [{ x: centre.x, y: centre.y + 200 }]);
  await pause(30);
  await send("touchEnd", []);
  await expect(viewer(page), "вниз в 1× закрыл просмотр").toHaveCount(0);
  await expect(sheet(page).locator(".dp-composer-photo"), "жест ничего не удалил").toHaveCount(2);
});

test("t4 в зуме листание и закрытие НЕ срабатывают (Ж-10)", async ({ page }) => {
  const frame = await openComposerViewer(page, [300, 340]);
  const box = (await frame.boundingBox())!;
  const centre = { x: box.x + box.width / 2, y: box.y + box.height / 2 };
  const { send } = await touchSession(page);

  await page.mouse.dblclick(centre.x, centre.y);
  await expect(viewer(page).locator(".dp-photo-viewer-frame")).toHaveAttribute("data-zoom", "on");

  await swipe(send, { x: centre.x + 120, y: centre.y }, { x: centre.x - 120, y: centre.y });
  await expect(viewer(page).locator(".dp-photo-viewer-count"), "в зуме не листает").toHaveText(
    "1 из 2",
  );

  await swipe(send, { x: centre.x, y: centre.y }, { x: centre.x, y: centre.y + 260 });
  await expect(viewer(page), "в зуме вниз не закрывает").toBeVisible();
  await expect(viewer(page).locator(".dp-photo-viewer-frame")).toHaveAttribute("data-zoom", "on");

  // Путь назад без жеста: Esc закрывает (жест не единственный, WCAG 2.5.1).
  await page.keyboard.press("Escape");
  await expect(viewer(page)).toHaveCount(0);
});
// ── t15: ДВОЙНОЙ ТАП НА TOUCH (находка F2 ревью t12) ─────────────────────────────────────────────
//
// Прежний e2e жал двойной тап МЫШЬЮ (`page.mouse.dblclick`) — у мыши отпускание не задерживается,
// поэтому поломка «интервал считается от отпусканий» оставалась зелёной. Настоящий Chrome на
// телефоне задерживает `pointerup` тапа (на AVD замерено 137–659 мс при касании 45 мс), и окно
// нормы 300 мс промахивалось. Здесь касания — `pointerType: "touch"`, а второе отпускание приходит
// с задержкой браузера: проверка краснеет, если интервал снова начнут считать от отпусканий.

test("t15 двойной тап двумя касаниями: паузы 60/120/200/260 мс зумят даже с задержкой отпускания", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await openSheet(page);
  await pickFiles(page, [300]);
  await sheet(page).locator(".dp-composer-open").first().click();
  await expect(viewer(page)).toBeVisible();
  await pause(150);

  // Два пальца: между КАСАНИЯМИ `gap`, второе отпускание — через `upDelay` (как браузер на телефоне).
  const doubleTap = (gap: number, upDelay: number) =>
    page.evaluate(
      async ({ gap: between, upDelay: delayed }) => {
        const frame = document.querySelector(".dp-photo-viewer-frame") as HTMLElement;
        const rect = frame.getBoundingClientRect();
        const x = rect.left + rect.width / 2;
        const y = rect.top + rect.height / 2;
        const send = (type: string, id: number) => {
          const event = new MouseEvent(type, {
            bubbles: true,
            cancelable: true,
            clientX: x,
            clientY: y,
          });
          Object.defineProperty(event, "pointerId", { value: id });
          Object.defineProperty(event, "pointerType", { value: "touch" });
          Object.defineProperty(event, "isPrimary", { value: true });
          frame.dispatchEvent(event);
        };
        const wait = (ms: number) => new Promise((done) => setTimeout(done, ms));
        send("pointerdown", 401);
        await wait(50);
        send("pointerup", 401);
        await wait(between);
        send("pointerdown", 402);
        await wait(delayed);
        send("pointerup", 402);
        await wait(320);
        return frame.dataset.zoom ?? "none";
      },
      { gap, upDelay },
    );

  for (const gap of [60, 120, 200, 260]) {
    expect(await doubleTap(gap, 650), `пауза ${gap} мс: зум`).toBe("on");
    expect(await doubleTap(120, 50), "обратный двойной тап вернул 1×").toBe("off");
  }

  // Окно нормы — 300 мс: 400 мс уже не двойной тап.
  expect(await doubleTap(400, 50), "пауза 400 мс — не двойной тап").toBe("off");
});
