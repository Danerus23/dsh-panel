// DEF-271 (вариант 1): DISPLAY-ONLY приметы, которые страница сопряжения кладёт в ТОТ ЖЕ POST /pair
// (новых дверей нет). Модель — из userAgentData.getHighEntropyValues(['model']); когда недоступен —
// честное имя модели из User-Agent, а не выдумка. Браузер — токен сеанса (панель локализует имя).
// ⚠️ Приметы НИКОГДА не участвуют в auth/HMAC/cookie/лимитах: калитка использует их только как подпись.

/** Токен браузера для имени сеанса; нераспознанный — «other» (панель скажет «браузер телефона»). */
function browserToken(): string {
  const ua = navigator.userAgent;
  const brands = (
    (navigator as Navigator & { userAgentData?: { brands?: ReadonlyArray<{ brand?: string }> } })
      .userAgentData?.brands ?? []
  )
    .map((item) => item.brand ?? "")
    .join(" ");
  if (/YaBrowser/i.test(ua)) return "yandex";
  if (/YaSearchBrowser|YaApp_Android|BroPP/i.test(ua) || /\bYandex\b/i.test(brands))
    return "yandex-inapp";
  if (/Chrome|Chromium|CriOS/i.test(ua) && /\bGoogle Chrome\b/i.test(brands)) return "chrome";
  return "other";
}

/** Честное имя модели из сокращённого/полного User-Agent, когда high-entropy недоступен. */
function uaModelFallback(): string {
  const match = /Android\s+[\d.]+;\s*([^;)]+)/i.exec(navigator.userAgent);
  const model = (match?.[1] ?? "").trim().replace(/\s*Build\/.*$/i, "");
  if (model.length < 2 || /^(wv|mobile|K)$/i.test(model)) return "";
  return model;
}

/** Модель + токен браузера для сопряжения. Пустая модель — честно «не назвал». */
export async function collectDeviceHints(): Promise<{ model: string; browser: string }> {
  const data = (
    navigator as Navigator & {
      userAgentData?: { getHighEntropyValues?: (hints: string[]) => Promise<{ model?: string }> };
    }
  ).userAgentData;
  let model = "";
  try {
    model = (await data?.getHighEntropyValues?.(["model"]))?.model ?? "";
  } catch {
    model = "";
  }
  if (model.trim().length === 0) model = uaModelFallback();
  return { model: model.trim(), browser: browserToken() };
}
