// СТРАНИЦА /setup ДЛЯ HTTP — фундамент установки сертификата (t21). Вид дорабатывает t23.
// Здесь только честные шаги: скачать ca.crt, сверить отпечаток, поставить системным установщиком.
// Ключ CA наружу не отдаётся: только публичный сертификат.
using System.Net;

namespace DshPanel.Server;

public static class PhoneSetup
{
    /// <summary>
    /// Страница установки. Никаких внешних ресурсов и никакого script: всё, что нужно, — текст
    /// и ссылка на публичный сертификат. Язык — русский (у телефона владельца он же); слова
    /// для трёх языков придут в UI-задаче t23.
    /// </summary>
    public static string Html(PhoneTls tls, string address, int port, bool secure)
    {
        ArgumentNullException.ThrowIfNull(tls);

        var https = $"https://{address}:{port}/";
        var fingerprint = WebUtility.HtmlEncode(tls.CaFingerprint);

        return $"""
<!doctype html>
<html lang="ru">
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>Установка сертификата — панель</title>
  </head>
  <body>
    <main>
      <h1>Сертификат панели</h1>
      <p>Телефон пока не доверяет панели. Без этого браузер не даст установить приложение и читать без связи.</p>
      <div class="kv"><b>Адрес панели:</b> <code>{WebUtility.HtmlEncode(https)}</code></div>
      <div class="kv"><b>Файл:</b> <code>dsh-panel-ca.crt</code></div>
      <div class="kv"><b>Отпечаток (sha-256):</b> <code>{fingerprint}</code></div>
      <p><a href="/setup/ca.crt" download="dsh-panel-ca.crt">Скачать сертификат</a></p>
      <h2>Установка на телефоне</h2>
      <p>Настройки → Безопасность → Шифрование и учётные данные → Установить сертификат → Сертификат центра.</p>
      <p>Выберите скачанный <code>dsh-panel-ca.crt</code>. Android покажет своё предупреждение о доверии — это системный установщик, панель его не обходит.</p>
      <div class="warn">После установки вернитесь на <code>{WebUtility.HtmlEncode(https)}</code>. Если браузер всё ещё показывает предупреждение, сертификат не установлен или установлен не тот.</div>
      <p>Проверка доверия: откройте <code>{WebUtility.HtmlEncode(https)}setup/ping</code> — пустая страница без ошибки означает, что браузер доверяет сертификату. Сейчас страница открыта {(!secure ? "по обычному адресу; для проверки нужен адрес https" : "по защищённому адресу")}.</p>
    </main>
  </body>
</html>
""";
    }

    /// <summary>Отпечаток для страницы/проверок — без пробелов, как в сертификате.</summary>
    public static string FingerprintForTest(PhoneTls tls) => tls.CaFingerprint.Replace(":", string.Empty, StringComparison.Ordinal);
}
