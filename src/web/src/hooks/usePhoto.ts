// ФОТО на телефоне, S3b-UI: выбор СЕРИЕЙ до 5, перекодирование, лента и отказ — в одном месте.
//
// ЧТО ЗДЕСЬ ДОКАЗУЕМ (и чем):
//   * источник открывает СИСТЕМА — ОДНО поле `<input type=file accept="image/*" multiple>` без
//     `capture` (замороженный вид `00-spec.md` §1 A): сетку, кружки мультивыбора и камеру первой
//     рисует Android. Своего листа «Откуда фото» нет вовсе; `getUserMedia` не используется — телефон
//     открывает пульт по `http://…`, и это не безопасный контекст (слово владельца 31.10.2026);
//   * EXIF/GPS НЕ УЕЗЖАЮТ: фото перерисовывается на canvas и кодируется заново — в новых байтах нет
//     ни метаданных, ни GPS (замер t1 §4.4); поворот по EXIF при этом ПРИМЕНЯЕТСЯ
//     (`createImageBitmap` + `imageOrientation: "from-image"`), иначе снимок уехал бы боком;
//   * сжатие 2048 px, а потолок зависит от серии: ОДНО фото — ≤ 4 МиБ (слово владельца В4),
//     СЕРИЯ (>1) — ≤ 3 МиБ на фото (спека §2 п. 1: тело двери 28 МиБ не меняется). Оба числа —
//     наши, не пределы движка: предела числом телефон не знает (контракт §5), поэтому при неудаче
//     всех ступеней уходит САМАЯ ЛЁГКАЯ версия, а последнее слово — за калиткой;
//   * ПРЕДЕЛ 5 — правило ленты (R4, D1-rail1): уже выбранные фото не теряются, из вернувшихся
//     системой берутся первые, лишние отбрасываются — причина стоит словами в слоте (`full`);
//   * прозрачность: JPEG её не несёт, поэтому под прозрачные пиксели кладётся БЕЛАЯ подложка;
//   * «этот формат не отправляется» и «фото не прочиталось» — РАЗНЫЕ ответы (`60-states.md` §9),
//     оба до отправки; отказ относится к выбору ЦЕЛИКОМ и снимает ленту (F-04: старое не уходит молча).

import { useCallback, useRef, useState } from "react";
import { PHOTO_MAX_SIDE, PHOTO_QUALITY_LADDER } from "../config";
import {
  PHOTO_MAX,
  PHOTO_OUT_TYPE,
  base64Of,
  fitLimit,
  photoCapBytes,
  scaleToFit,
  sniffImageType,
} from "../model/attachment";
import type { DraftApi } from "./useDraft";
import type { T } from "../words";

/** Готовое к отправке фото: base64 без `data:`-префикса (контракт §2.1) + что именно уедет. */
export type PreparedPhoto = {
  /** Ключ ленты и адрес ИСХОДНИКА (по нему фото пересобирается, если потолок серии стал строже). */
  id: string;
  /** Элемент тела `images[]`: base64 JPEG. */
  data: string;
  /** Размер ГОТОВЫХ байтов. */
  bytes: number;
  width: number;
  height: number;
  /** Тип после перекодирования — называем вслух: всегда `image/jpeg`. */
  mediaType: typeof PHOTO_OUT_TYPE;
};

export type PhotoApi = {
  /** Лента: 0…5 фото. ОДНО фото — тоже лента из одного (R4, D1-rail1). */
  photos: PreparedPhoto[];
  /** Предел заполнен: скрепка погашена (`aria-disabled`), причина — словами в слоте. */
  full: boolean;
  /** Идёт чтение/сжатие: органы гаснут, отправка выключена, причина — словами в слоте. */
  preparing: boolean;
  /** Отказ ДО отправки (уже словами человека) или пусто. */
  problem: string;
  /** Файлы из СИСТЕМНОГО выбора (камера и галерея дают одни и те же `File`). */
  choose: (files: File[]) => void;
  /** Крестик ленты: убрать ОДНО фото по `id`. */
  remove: (id: string) => void;
  /** Снять всю ленту. */
  clear: () => void;
  /** Погасить прошлый отказ (новое действие говорит своё). */
  dismiss: () => void;
};

/** `canvas.toBlob` — обратным вызовом; обещание удобнее ступеням качества. */
function toBlob(canvas: HTMLCanvasElement, quality: number): Promise<Blob | null> {
  return new Promise((resolve) => {
    canvas.toBlob((blob) => resolve(blob), PHOTO_OUT_TYPE, quality);
  });
}

/** Итог перекодирования одного файла — ровно то, что уедет в теле двери. */
type Encoded = { data: string; bytes: number; width: number; height: number };

/** Байты источника — сырые, до перекодирования (нужны, если потолок серии станет строже). */
type Source = { bytes: Uint8Array<ArrayBuffer>; type: string };

export function usePhoto(t: T, draft: DraftApi): PhotoApi {
  const [photos, setPhotos] = useState<PreparedPhoto[]>([]);
  const [preparing, setPreparing] = useState(false);
  const [problem, setProblem] = useState("");
  /** Номер захода: пока он тот же, результат старого выбора не смеет перебить новый. */
  const seq = useRef(0);
  /** Исходники по `id`: по ним фото пересобирается, когда потолок серии стал строже. */
  const sources = useRef(new Map<string, Source>());
  /** Лента на миг вызова: `choose` обязан считать предел от неё, а не от рендера. */
  const current = useRef<PreparedPhoto[]>([]);
  const counter = useRef(0);

  /** Смена фото — ДРУГАЯ попытка: прежний `requestId` к ней не относится (см. `renewAttempt`). */
  const renew = draft.renewAttempt;

  const publish = useCallback((next: PreparedPhoto[]) => {
    current.current = next;
    setPhotos(next);
  }, []);

  /**
   * Отказ ДО отправки: слова в слот И снятая лента. Отказ относится к выбору ЦЕЛИКОМ
   * («молча уйдёт старое» — дефект F-04 ревью t8): человек видит, что ничего не приложено.
   */
  const fail = useCallback(
    (words: string) => {
      setProblem(words);
      sources.current.clear();
      publish([]);
      setPreparing(false);
      renew();
    },
    [publish, renew],
  );

  /** Один файл → байты JPEG под потолок `cap`. `null` — формат не наш или файл не прочитался. */
  const encode = useCallback(
    // `ArrayBuffer` в параметре типа (а не `ArrayBufferLike`): `Blob` берёт ТОЛЬКО самостоятельный буфер.
    async (bytes: Uint8Array<ArrayBuffer>, cap: number): Promise<Encoded | null> => {
      let bitmap: ImageBitmap;
      try {
        bitmap = await createImageBitmap(new Blob([bytes], { type: PHOTO_OUT_TYPE }), {
          // Поворот по EXIF применяется ЗДЕСЬ: после canvas метаданных уже нет.
          imageOrientation: "from-image",
        });
      } catch {
        return null;
      }

      const size = scaleToFit(bitmap.width, bitmap.height, PHOTO_MAX_SIDE);
      if (size.width <= 0 || size.height <= 0) {
        bitmap.close();
        return null;
      }

      const canvas = document.createElement("canvas");
      canvas.width = size.width;
      canvas.height = size.height;
      const context = canvas.getContext("2d");
      if (context === null) {
        bitmap.close();
        return null;
      }
      // Подложка: у JPEG нет прозрачности, и без неё прозрачные пиксели становятся чёрными.
      context.fillStyle = "#ffffff";
      context.fillRect(0, 0, size.width, size.height);
      context.drawImage(bitmap, 0, 0, size.width, size.height);
      bitmap.close();

      // Ступени качества: берём ПЕРВУЮ, что уложилась в потолок; если не уложилась ни одна —
      // уходит самая лёгкая, решение о пределе остаётся калитке.
      let blob: Blob | null = null;
      for (const quality of PHOTO_QUALITY_LADDER) {
        const step = await toBlob(canvas, quality);
        if (step === null) continue;
        blob = step;
        if (step.size <= cap) break;
      }
      if (blob === null) return null;

      const ready = new Uint8Array(await blob.arrayBuffer());
      return { data: base64Of(ready), bytes: ready.length, width: size.width, height: size.height };
    },
    [],
  );

  const choose = useCallback(
    (files: File[]) => {
      if (files.length === 0) return;
      seq.current += 1;
      const mine = seq.current;
      setProblem("");
      setPreparing(true);

      void (async () => {
        try {
          // Предел 5: уже выбранное не теряется, из вернувшегося берём первые.
          const existing = current.current;
          const take = fitLimit(existing.length, files.length);
          if (take === 0) {
            // Влезать некуда — говорим причиной в слоте (её печатает композер по `full`).
            setPreparing(false);
            return;
          }

          // Потолок зависит от того, сколько фото будет ВСЕГО — он же применяется к уже выбранным.
          const cap = photoCapBytes(existing.length + take);
          const batch: PreparedPhoto[] = [];
          for (const file of files.slice(0, take)) {
            const bytes = new Uint8Array(await file.arrayBuffer());
            // Тип — ПО СИГНАТУРЕ, а не по `file.type` (браузер вправе не знать формат, а вправе и соврать).
            const type = sniffImageType(bytes);
            if (type === null) {
              if (seq.current === mine) fail(t("PhoneTaskImageBadType"));
              return;
            }
            const encoded = await encode(bytes, cap);
            if (encoded === null) {
              if (seq.current === mine) fail(t("PhoneWebPhotoUnreadable"));
              return;
            }
            counter.current += 1;
            const id = `photo-${counter.current}`;
            sources.current.set(id, { bytes, type });
            batch.push({ id, mediaType: PHOTO_OUT_TYPE, ...encoded });
          }
          if (seq.current !== mine) return;

          // Потолок СТАЛ СТРОЖЕ (одно фото 4 МиБ → серия 3 МиБ): пересобираем те, что не влезли.
          const kept: PreparedPhoto[] = [];
          for (const old of existing) {
            if (old.bytes <= cap) {
              kept.push(old);
              continue;
            }
            const source = sources.current.get(old.id);
            if (source === undefined) {
              kept.push(old);
              continue;
            }
            const again = await encode(source.bytes, cap);
            kept.push(again === null ? old : { ...old, ...again });
          }
          if (seq.current !== mine) return;

          publish([...kept, ...batch]);
          setPreparing(false);
          renew();
        } catch {
          // Любая беда чтения/кодирования — один честный ответ, а не общее «не удалось».
          if (seq.current === mine) fail(t("PhoneWebPhotoUnreadable"));
        }
      })();
    },
    [encode, fail, publish, renew, t],
  );

  const remove = useCallback(
    (id: string) => {
      seq.current += 1;
      sources.current.delete(id);
      setProblem("");
      publish(current.current.filter((item) => item.id !== id));
      renew();
    },
    [publish, renew],
  );

  const clear = useCallback(() => {
    seq.current += 1;
    sources.current.clear();
    setProblem("");
    publish([]);
    setPreparing(false);
    renew();
  }, [publish, renew]);

  const dismiss = useCallback(() => setProblem(""), []);

  return {
    photos,
    full: photos.length >= PHOTO_MAX,
    preparing,
    problem,
    choose,
    remove,
    clear,
    dismiss,
  };
}
