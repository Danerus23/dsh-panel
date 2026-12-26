// ФОТО в поле задачи (S3b, вид S3b-UI): что телефон знает о файлах САМ, без движка и без чисел пределов.
//
// Правила (контракт t1 §4.2/§4.4, слово владельца 14.11.2026, замороженный вид `00-spec.md` §1–§2):
//   * тип определяется ПО СИГНАТУРЕ первых байтов — ровно тем же набором, что примет калитка и
//     движок (PNG/JPEG/WebP/GIF). Объявленный браузером `file.type` не доказательство: он бывает
//     пустым, а бывает и соврать может;
//   * всё, что не картинка этого набора, отказывается СЛОВАМИ до отправки («этот формат не
//     отправляется») — иначе 28 МБ уехали бы по Wi-Fi зря;
//   * телефон перекодирует фото в JPEG (canvas): так уходят EXIF/GPS (их в новых байтах нет) и
//     работает сжатие 2048 px. Пределов `imageLimits` телефон НЕ знает (контракт §5) и числом их
//     не показывает: предел называет только калитка словами в `message`;
//   * СЕРИЯ до 5 фото — предел ПОЛЬЗОВАТЕЛЯ (наша норма, R4): при серии >1 каждое фото ≤ 3 МиБ
//     (арифметика тела 28 МиБ не меняется), одно фото — ≤ 4 МиБ (слово владельца 14.11.2026, В4);
//   * «не прочиталось» — отдельный ответ (`PhoneWebPhotoUnreadable`), а не общее «не удалось»
//     (`60-states.md` §9).
//
// Здесь только ЧИСТЫЕ функции (байты и числа): рисование на canvas и `createImageBitmap` живут в
// `hooks/usePhoto.ts`, чтобы правила проверялись прогоном без DOM.

/** Типы, которые принимает дверь: тот же набор, что `imageLimits.mediaTypes` (контракт §4.2). */
export type ImageType = "image/png" | "image/jpeg" | "image/webp" | "image/gif";

/** Тип, который телефон отдаёт ПОСЛЕ перекодирования: canvas умеет только JPEG/PNG, берём JPEG. */
export const PHOTO_OUT_TYPE = "image/jpeg";

/** Сколько фото берём за раз: предел 5 — наша норма (R4; движок принял бы и 20). */
export const PHOTO_MAX = 5;

/** Потолок одного фото в СЕРИИ (>1): 3 МиБ — арифметика тела двери 28 МиБ (спека §2 п. 1). */
export const PHOTO_SERIES_MAX_BYTES = 3 * 1024 * 1024;

/** Потолок ОДНОГО фото, когда оно одно: 4 МиБ (слово владельца 14.11.2026, В4). */
export const PHOTO_SINGLE_MAX_BYTES = 4 * 1024 * 1024;

const PNG = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a] as const;
const JPEG = [0xff, 0xd8, 0xff] as const;
const RIFF = [0x52, 0x49, 0x46, 0x46] as const;
const WEBP = [0x57, 0x45, 0x42, 0x50] as const;

function startsWith(bytes: Uint8Array, signature: readonly number[], at = 0): boolean {
  if (bytes.length < at + signature.length) return false;
  for (let index = 0; index < signature.length; index += 1) {
    if (bytes[at + index] !== signature[index]) return false;
  }
  return true;
}

/**
 * Тип картинки по первым байтам. `null` — не картинка нашего набора (в том числе HEIC/HEIF,
 * которые `imageLimits.mediaTypes` не знает — контракт §4.2).
 */
export function sniffImageType(bytes: Uint8Array): ImageType | null {
  if (startsWith(bytes, PNG)) return "image/png";
  if (startsWith(bytes, JPEG)) return "image/jpeg";
  // WebP — RIFF-контейнер: мало увидеть «RIFF», нужен ещё и «WEBP» в 8…11.
  if (startsWith(bytes, RIFF) && startsWith(bytes, WEBP, 8)) return "image/webp";
  if (startsWith(bytes, [0x47, 0x49, 0x46, 0x38]) && (bytes[4] === 0x37 || bytes[4] === 0x39)) {
    // GIF87a / GIF89a
    if (bytes[5] === 0x61) return "image/gif";
  }
  return null;
}

/**
 * Потолок ОДНОГО фото при `count` фото в отправке.
 *
 * Число — наше, а не предел движка: 28 МиБ тела двери не меняется, и при серии >1 каждое фото
 * держится ≤ 3 МиБ (5 × 3 МиБ в base64 ≈ 20 МиБ — запас 8,4 МиБ), а одиночное — ≤ 4 МиБ.
 */
export function photoCapBytes(count: number): number {
  return count > 1 ? PHOTO_SERIES_MAX_BYTES : PHOTO_SINGLE_MAX_BYTES;
}

/**
 * Сколько файлов из вернувшихся СИСТЕМОЙ взять: ровно до предела, остальные отбрасываются.
 *
 * Уже выбранные в ленте НЕ теряются (R4, D1-rail1): предел считается от них, а «первые пять» —
 * это первые файлы в порядке, в котором их вернула система. Система вернула больше, чем влезает, —
 * берём, сколько влезает (плитка предела и слова в слоте скажут, почему).
 */
export function fitLimit(chosen: number, incoming: number, max: number = PHOTO_MAX): number {
  const room = Math.max(0, max - Math.max(0, chosen));
  return Math.min(Math.max(0, incoming), room);
}

/** Куда уложить картинку: длинная сторона ≤ потолка, пропорции сохранены. */
export function scaleToFit(
  width: number,
  height: number,
  maxSide: number,
): { width: number; height: number } {
  if (width <= 0 || height <= 0) return { width: 0, height: 0 };
  const longest = Math.max(width, height);
  if (longest <= maxSide) return { width: Math.round(width), height: Math.round(height) };
  const ratio = maxSide / longest;
  return {
    width: Math.max(1, Math.round(width * ratio)),
    height: Math.max(1, Math.round(height * ratio)),
  };
}

/**
 * Base64 для тела двери (`images[]`, без `data:`-префикса — контракт §2.1).
 * `btoa` ест только строку из байтов, а `String.fromCharCode(...bytes)` на мегабайтах рвёт стек —
 * поэтому кусками.
 */
export function base64Of(bytes: Uint8Array): string {
  const CHUNK = 0x8000;
  let binary = "";
  for (let index = 0; index < bytes.length; index += CHUNK) {
    binary += String.fromCharCode(...bytes.subarray(index, index + CHUNK));
  }
  return btoa(binary);
}
