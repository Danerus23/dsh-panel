// Паритет трёх словарей и честность ключей.
//
// Своего словаря веб НЕ имеет (контракт §3.7): тексты живут в `Localization\{ru,en,zh}.json`.
// Эта проверка ловит четыре беды:
//   1) ключ, который зовёт экран, но которого нет в согласованном списке (опечатка);
//   2) ключ, который есть не во всех трёх языках (паритет) — тогда живая страница покажет ИМЯ КЛЮЧА;
//   3) повтор ключа в одном файле (JSON.parse прячет дубль, человек видит не то слово);
//   4) расхождение подстановок `{0}` по языкам (падение `string.Format` прямо в окне).

import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { EXTRA_WORD_KEYS, NEW_WORD_KEYS, S1_WORD_KEYS, WORD_KEYS } from "../i18n";

const SRC = join(import.meta.dirname, "..");
const DICT = join(import.meta.dirname, "../../../DshPanel/Localization");
const OVERLAY = join(SRC, "../e2e/fixtures/words-overlay.json");
const LANGS = ["ru", "en", "zh"] as const;

type Dict = Record<string, string>;

function readJson(path: string): Dict {
  return JSON.parse(readFileSync(path, "utf8")) as Dict;
}

const panel = {
  ru: readJson(join(DICT, "ru.json")),
  en: readJson(join(DICT, "en.json")),
  zh: readJson(join(DICT, "zh.json")),
};
const overlay = readJson(OVERLAY) as unknown as Record<(typeof LANGS)[number], Dict>;
const overlayTexts = readJson(OVERLAY) as unknown as Record<(typeof LANGS)[number], Dict>;

function sourceFiles(dir: string): string[] {
  const out: string[] = [];
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) out.push(...sourceFiles(full));
    else if (/\.(ts|tsx)$/u.test(full) && !/\.test\./u.test(full)) out.push(full);
  }
  return out;
}

function placeholders(text: string): string {
  return [...new Set([...text.matchAll(/\{(\d+)\}/gu)].map((match) => match[1]))].sort().join(",");
}

describe("слова и ключи", () => {
  // 42 ключа S1+S2 + 22 экранных S3 (паспорт `s3-screens.md` §6) + 4 слова S4a (D1) + 2 слова хвоста S4a
  // (P2) + 1 добавка капитана + 1 слово fix-захода 11.11.2026 (`PhoneWebToTop`, D1 §9)
  // + 1 слово W10 12.11.2026 (`PhonePageNextButton`, D11 §5.2/§7.1).
  // 42 ключа S1+S2 + 22 экранных S3 + 4 слова S4a + 2 слова хвоста S4a + 1 добавка капитана
  // + `PhoneWebToTop` (11.11.2026) + `PhonePageNextButton` (W10 12.11.2026) + ключи S3b ред. 3
  // и S3b-UI (14.11.2026): 14 экранных S3b − 7 мёртвых (лист «Откуда фото» и строка вложения ушли
  // из вида, R4) + 6 ключей просмотра и ленты + 3 ключа чата (имя группы, два отказа двери чтения)
  // = 16 + 10 ключей очереди (t9: «Следующее», действия, лист правки, t15). Итого 72 + 33 = 105.
  // Минус один ключ t5 (15.11.2026): `PhoneWebQueueEditPhotoRefused` снят — фото-пункт теперь
  // S6 (16.11.2026): +23 ключа — группы и сводка (5), пространства (3), переименование (9),
  // действие «⋮» (1), строка композера (1), обязательность (1), три отказа переименования (3).
  // 130 = 128 + `PhoneWebWorkspaceNew` (ждёт S6b) + `PhoneWebWorkspaceDefault` (пометка t16).
  // Оба объявлены здесь, потому что паритет с `PhoneWeb.Keys` читает литералы ЭТОГО файла.
  // DEF-202 (18.11.2026): +2 ключа значка копирования — доступное имя и объявление для читалки
  // (значок без подписи, отступление №40). Волна 2 (06.12.2026): +7 ключей ядра — связь с ПК (4),
  // разделитель дня (2), срок вопроса в свёрнутой карточке (1). Было 173.
  // DEF-255 (11.12.2026): минус 5 старых ключей шторки установки, плюс 78 ключей мастера
  // (install-1/2/3) и плюс 1 «Позже» вопроса (PhoneWebQuestionLater — больше не переиспользует
  // ключ установки). Было 247. DEF-261 (11.12): +5 ключей подсказки по браузеру
  // (Яндекс/прочие + «ярлык ≠ приложение»). Было 252. D4 (11.12, ночь): +8 ключей
  // подсказок Samsung/Opera/Edge/Firefox (note + noEvent ×4). Итого 252 + 8 = 260.
  // DEF-267 (13.12): −1 статичная подпись меню «браузер Chrome» (PhoneWebHintInstall), +7 подписей
  // +3 ключа честной подсказки для встроенного браузера приложения Яндекс (вердикт владельца 13.12):
  // подпись меню, note и no-event. Итого 269. DEF-266 (13.12): +27 ключей — 9 китайских
  // браузеров (подпись + note + no-event). Итого 296. DEF-274 (13.12): −1 переиспользованный
  // ключ (статус «Задача принята.»). DEF-275 (13.12): −1 ключ PhoneWebStopWarning (постоянная
  // подсказка стопа убрана; исход стопа — краткий тост). DEF-276 (13.12, вердикт владельца):
  // +5 ключей шапки хода (секунды, минуты, «готово», «выполняет», «не вышло»). DEF-272 (13.12):
  // +18 ключей настроек A2 (числа кэша, исход очистки, «о приложении», подсказка меню, язык — статус).
  // DEF-277 (13.12): +7 ключей лимита кэша (512МБ/1ГБ/2ГБ) и авто-очистки числом. Итого 327.
  // DEF-279 (13.12): +1 ключ подписи свёрнутого блока размышлений шага. Итого 328.
  // DEF-290 (13.12, слово владельца ~22:43): +1 ключ честной подсказки переключателя языка. Итого 329.
  // DEF-298 B (14.12 ~21:38): +1 ключ подписи чипа очереди (PhoneWebQueueChip). Итого 330.
  // DEF-309 (15.12): +11 ключей живого значка связи (тексты макета icon-states.html). Итого 341.
  // DEF-309 часть 2 (15.12): +4 ключа офлайн-очереди (вердикт владельца №1). Итого 345.
  // DEF-315 (15.12): +1 ключ «Состояние неизвестно» без панели (вердикт владельца). Итого 346.
  // Волна 8 B (15.12): +4 ключа long-press меню (действие, отказ буфера, два имени меню). Итого 350.
  // Волна 8 C (15.12): +8 ключей swipe-архива+undo и меню строки (вердикт владельца по макету). Итого 358.
  // Волна долгов (26.12): +1 ключ ожидания сохранения фото-пункта (DEF-188). Итого 359.
  // DEF-332 (27.12): +2 ключа — ход-продолжение без номера и пометка обрезанной шапки. Итого 361.
  it("новых ключей ровно 361 (300 + 20 DEF-272 + 7 DEF-277 + 1 DEF-279 + 1 DEF-290 + 1 DEF-298 B + 11 DEF-309 + 4 DEF-309 ч2 + 1 DEF-315 + 4 волна 8 B + 8 волна 8 C + 1 DEF-188 + 2 DEF-332), повторов нет", () => {
    expect(NEW_WORD_KEYS).toHaveLength(361);
    expect(EXTRA_WORD_KEYS).toHaveLength(1);
    expect(new Set(WORD_KEYS).size).toBe(WORD_KEYS.length);
  });

  it("каждый ключ, который зовёт экран, есть в согласованном списке", () => {
    const used = new Set<string>();
    for (const file of sourceFiles(SRC)) {
      const text = readFileSync(file, "utf8");
      for (const match of text.matchAll(/\bt\("(Phone[A-Za-z]+)"/gu)) used.add(match[1]!);
    }
    expect(used.size).toBeGreaterThan(10);
    const unknown = [...used].filter((key) => !(WORD_KEYS as readonly string[]).includes(key));
    expect(unknown, `неизвестные ключи: ${unknown.join(", ")}`).toEqual([]);
  });

  it("КАЖДЫЙ ключ веба есть в трёх словарях панели и непуст — значит имени ключа на экране не будет", () => {
    for (const key of WORD_KEYS) {
      for (const lang of LANGS) {
        const text = panel[lang][key];
        expect(typeof text, `${lang}.${key} отсутствует`).toBe("string");
        expect(text, `${lang}.${key} пуст`).not.toBe("");
      }
    }
  });

  it("ключи S1 входят в общий список (ни один экран S1 не может разойтись с проверкой)", () => {
    for (const key of S1_WORD_KEYS) {
      expect(WORD_KEYS as readonly string[]).toContain(key);
    }
  });

  it("в файлах словарей нет повторного ключа", () => {
    for (const lang of LANGS) {
      const text = readFileSync(join(DICT, `${lang}.json`), "utf8");
      // Ключ свойства — строка сразу после `{` или `,` (в файле есть две записи в одной строке,
      // поэтому `^` не годится; разделители ловят и их и не задевают текст значения).
      const keys = [...text.matchAll(/(?:^|[,{]\s*)"((?:[^"\\]|\\.)+)"\s*:/gmu)].map(
        (match) => match[1]!,
      );
      const seen = new Set<string>();
      const duplicates = keys.filter((key) => {
        if (seen.has(key)) return true;
        seen.add(key);
        return false;
      });
      expect(duplicates, `${lang}: повтор ключей ${duplicates.join(", ")}`).toEqual([]);
      expect(
        seen.size,
        `${lang}: разобрано ключей ${seen.size}, в объекте ${Object.keys(panel[lang]).length}`,
      ).toBe(Object.keys(panel[lang]).length);
    }
  });

  it("подстановки {0}… не расходятся по языкам", () => {
    for (const key of WORD_KEYS) {
      const forms = LANGS.map((lang) => placeholders(panel[lang][key] ?? ""));
      expect(new Set(forms).size, `${key}: ${forms.join(" | ")}`).toBe(1);
    }
  });

  it("фикстура e2e: те же 173 ключей и паритет трёх языков", () => {
    for (const lang of LANGS) {
      const keys = Object.keys(overlayTexts[lang]).sort();
      expect(keys).toEqual([...NEW_WORD_KEYS].sort());
      for (const key of NEW_WORD_KEYS) {
        expect(overlayTexts[lang][key]!.length, `${lang}.${key} пуст`).toBeGreaterThan(0);
      }
    }
    expect(overlay.ru["PhoneWebListTitle"]).toBe("Сессии");
  });

  it("фикстура совпадает со словарём панели — стенд говорит те же слова, что живая страница", () => {
    for (const lang of LANGS) {
      for (const key of NEW_WORD_KEYS) {
        expect(panel[lang][key], `${lang}.${key} разошёлся с фикстурой`).toBe(overlay[lang][key]);
      }
    }
  });
});
