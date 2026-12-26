// ФОТО до отправки (S3b-UI): сигнатура, потолки серии, предел 5 и отказы. Проверки БЕЗ DOM — тем
// же способом, что правила задачи: каждая умеет падать (мутация — красная).

import { describe, expect, it } from "vitest";
import { PHOTO_MAX_SIDE } from "../config";
import {
  PHOTO_MAX,
  PHOTO_OUT_TYPE,
  PHOTO_SERIES_MAX_BYTES,
  PHOTO_SINGLE_MAX_BYTES,
  base64Of,
  fitLimit,
  photoCapBytes,
  scaleToFit,
  sniffImageType,
} from "./attachment";
import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { checkTaskText, attemptProblem, failedOutcome } from "./task";

/** Исходники пульта — для проверки «чего в них нет» (камера ПОТОКОМ, лишние поля двери). */
function sourceFiles(dir: string): string[] {
  const out: string[] = [];
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) out.push(...sourceFiles(full));
    else if (/\.(ts|tsx)$/u.test(full) && !/\.test\./u.test(full)) out.push(full);
  }
  return out;
}

function bytes(...values: number[]): Uint8Array {
  return Uint8Array.from(values);
}

describe("тип по сигнатуре", () => {
  it("PNG, JPEG, WebP и GIF узнаются по первым байтам", () => {
    expect(sniffImageType(bytes(0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00))).toBe(
      "image/png",
    );
    expect(sniffImageType(bytes(0xff, 0xd8, 0xff, 0xe0, 0x00, 0x10))).toBe("image/jpeg");
    expect(
      sniffImageType(bytes(0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50)),
    ).toBe("image/webp");
    expect(sniffImageType(bytes(0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01))).toBe("image/gif");
    expect(sniffImageType(bytes(0x47, 0x49, 0x46, 0x38, 0x37, 0x61, 0x01))).toBe("image/gif");
  });

  it("мусор, пустое и недописанное — не картинка (значит «этот формат не отправляется»)", () => {
    expect(sniffImageType(bytes())).toBeNull();
    expect(sniffImageType(bytes(0x00, 0x01, 0x02, 0x03))).toBeNull();
    // RIFF есть, «WEBP» нет — это не WebP (иначе приняли бы WAV/AVI под видом фото).
    expect(
      sniffImageType(bytes(0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x41, 0x56)),
    ).toBeNull();
    // «GIF8» без 7/9 и без «a» — тоже не GIF.
    expect(sniffImageType(bytes(0x47, 0x49, 0x46, 0x38, 0x30, 0x61))).toBeNull();
    // HEIC/HEIF (iPhone) в наборе движка нет — он и не должен угадываться.
    expect(
      sniffImageType(bytes(0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63)),
    ).toBeNull();
  });

  it("свой JPEG-выход проходит собственную проверку: тип после перекодирования назван", () => {
    expect(sniffImageType(bytes(0xff, 0xd8, 0xff, 0xdb, 0x00))).toBe(PHOTO_OUT_TYPE);
  });
});

describe("сжатие: числа", () => {
  it("длинная сторона ужимается до 2048, пропорции сохранены, мелкое не растягивается", () => {
    // 12 МП с камеры — ровно тот случай, ради которого сжатие и заведено.
    expect(scaleToFit(4000, 3000, PHOTO_MAX_SIDE)).toEqual({ width: 2048, height: 1536 });
    expect(scaleToFit(3000, 4000, PHOTO_MAX_SIDE)).toEqual({ width: 1536, height: 2048 });
    // Уже меньше потолка — оставляем как есть (не мылим картинку вверх).
    expect(scaleToFit(800, 600, PHOTO_MAX_SIDE)).toEqual({ width: 800, height: 600 });
    // Вырожденное — не считаем (вызывающий скажет «не прочиталось»).
    expect(scaleToFit(0, 600, PHOTO_MAX_SIDE)).toEqual({ width: 0, height: 0 });
  });
});

describe("серия: предел 5 и потолки на фото", () => {
  it("предел 5 — наша норма (движок принял бы и 20), и он ОДИН на ленту и на дверь", () => {
    expect(PHOTO_MAX).toBe(5);
  });

  it("одно фото — 4 МиБ, серия (>1) — 3 МиБ на фото (арифметика тела 28 МиБ)", () => {
    expect(PHOTO_SINGLE_MAX_BYTES).toBe(4 * 1024 * 1024);
    expect(PHOTO_SERIES_MAX_BYTES).toBe(3 * 1024 * 1024);
    expect(photoCapBytes(1), "одно").toBe(PHOTO_SINGLE_MAX_BYTES);
    expect(photoCapBytes(2), "два — уже серия").toBe(PHOTO_SERIES_MAX_BYTES);
    expect(photoCapBytes(5)).toBe(PHOTO_SERIES_MAX_BYTES);
    // Тело двери не меняется: 5 × 3 МиБ в base64 ≈ 20 МиБ < 28 МиБ (запас > 8 МиБ).
    expect(Math.ceil((5 * PHOTO_SERIES_MAX_BYTES * 4) / 3)).toBeLessThan(29_360_128);
  });

  it("система вернула больше — берём первые, уже выбранные не теряются", () => {
    // Пусто в ленте, система отдала 7 — влезает 5 (мутация «взять все» — красная).
    expect(fitLimit(0, 7)).toBe(5);
    // Три уже выбраны, система отдала 4 — берём 2: лента не теряет старое и не переполняется.
    expect(fitLimit(3, 4)).toBe(2);
    // Полная лента — не берём ничего (скрепка погашена, причина в слоте).
    expect(fitLimit(5, 3)).toBe(0);
    expect(fitLimit(0, 0)).toBe(0);
    // Мусорные числа не превращаются в «минус пять».
    expect(fitLimit(-2, 3)).toBe(3);
  });
});

describe("отказов с числом предела больше нет (F-08 ревью t8)", () => {
  it("в исходниках пульта нигде не печатается числовой предел фото", () => {
    // Предела числом телефон не знает (контракт §5): числа — только у калитки в её `message`.
    // Мутация: вернуть в отказ строку с потолком байтов — красная.
    const files = sourceFiles(join(import.meta.dirname, "..")).filter(
      (file) => !file.endsWith("attachment.test.ts"),
    );
    const offenders = files.filter((file) => {
      const text = readFileSync(file, "utf8");
      return /PHOTO_MAX_BYTES/.test(text) && /phoneProblem|TooBigFormat/u.test(text);
    });
    expect(offenders).toEqual([]);
  });
});

describe("base64 тела двери", () => {
  it("без data:-префикса и без переводов строк", () => {
    const encoded = base64Of(bytes(0xff, 0xd8, 0xff, 0x00));
    expect(encoded).toBe("/9j/AA==");
    expect(encoded).not.toContain("data:");
    expect(encoded).not.toContain("\n");
  });

  it("мегабайт не рвёт стек: кодируется кусками", () => {
    const big = new Uint8Array(1024 * 1024);
    const encoded = base64Of(big);
    expect(encoded.length).toBe(Math.ceil(big.length / 3) * 4);
    expect(encoded.startsWith("AAAA")).toBe(true);
  });
});

describe("фото и отправка", () => {
  it("фото без текста отправляется, пусто без фото — нет", () => {
    expect(checkTaskText("", false, false).canSend, "ни текста, ни фото").toBe(false);
    expect(checkTaskText("", false, true).canSend, "фото без текста").toBe(true);
    expect(attemptProblem(checkTaskText("", false, true), "id-1"), "фото — не «пусто»").toBeNull();
  });

  it("сверх предела текста фото не спасает", () => {
    const long = checkTaskText("я".repeat(4001), false, true);
    expect(long.canSend).toBe(false);
    expect(long.tooLong).toBe(true);
  });

  it("фото не готово — отправка погашена: готовка (F-05) и отказ (F-04)", () => {
    // Готовка: иначе с непустым текстом уходил бы текст БЕЗ фото — выбор терялся молча.
    expect(checkTaskText("почини", false, false, true).canSend, "идёт готовка").toBe(false);
    // Отказ файла: иначе ушло бы СТАРОЕ фото, пока слот говорит про новый файл.
    expect(checkTaskText("почини", false, true, true).canSend, "файл отказан").toBe(false);
    // Ни того, ни другого — кнопка живая.
    expect(checkTaskText("почини", false, true, false).canSend).toBe(true);
  });

  it("отказ по самой посылке (400/413) не предлагает «Повторить»", () => {
    // `useTask` кладёт сюда `repeatable: false` для 400/413 — кнопка остаётся «Отправить задачу».
    const refusal = failedOutcome("Фото не принято.", "текст", false);
    expect(refusal.kind === "failed" && refusal.repeatable).toBe(false);
    expect(failedOutcome("обрыв", "текст").kind === "failed").toBe(true);
  });
});

describe("источник открывает СИСТЕМА: одно поле, мультивыбор, без capture", () => {
  it("getUserMedia в пульте не используется вовсе (HTTP — не безопасный контекст)", () => {
    // Слово владельца 31.10.2026 и `PHONE-CLIENT.md` §8: телефон открывает пульт по http:// —
    // `getUserMedia` там недоступен, а запрос прав камеры страницей был бы новым органом. Камеру
    // рисует СИСТЕМНЫЙ пикер (замороженный вид, R4 `A-sys-cam`). Мутация: вписать вызов — красная.
    // Ищем ВЫЗОВ, а не упоминание в комментарии: комментарии как раз объясняют, почему потока нет.
    const call = /getUserMedia\s*\(/u;
    const hits = sourceFiles(join(import.meta.dirname, "..")).filter((file) =>
      call.test(readFileSync(file, "utf8")),
    );
    expect(hits).toEqual([]);
  });

  it("в композере ОДНО поле выбора: accept=image/*, multiple, capture НЕТ", () => {
    // R4 §1 A: нажатие на скрепку — сразу системный пикер; своего листа «Откуда фото» нет.
    const composer = readFileSync(
      join(import.meta.dirname, "../components/TaskComposer.tsx"),
      "utf8",
    );
    // Снимаем СТРОЧНЫЕ комментарии: в шапке файла те же слова объясняют вид, и без этого
    // проверка разметки ловила бы объяснение вместо органа.
    const markup = composer.replace(/^\s*\/\/.*$/gmu, "");
    const fields = [...markup.matchAll(/<input\b[\s\S]*?\/>/gu)].map((match) => match[0]);
    expect(fields, "одно поле выбора").toHaveLength(1);
    const field = fields[0]!;
    expect(field).toContain('type="file"');
    expect(field, "системный мультивыбор").toContain("multiple");
    expect(field, "только картинки").toContain('accept="image/*"');
    // `capture` увёл бы систему в камеру вместо пикера, где камера и так первая плитка.
    expect(field, "без capture").not.toContain("capture");
    // Листа источника больше нет: ни шага, ни его слов.
    expect(composer).not.toContain("PhoneWebPhotoSourceTitle");
    expect(composer).not.toContain("PhoneWebPhotoCamera");
    expect(composer).not.toContain("PhoneWebPhotoChooseAnother");
  });
});
