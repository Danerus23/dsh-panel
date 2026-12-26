// Слова офлайн-страницы — внешним файлом: CSP запрещает inline-скрипты.
const WORDS = {
  ru: {
    title: "Нет связи",
    text: "Панель не отвечает. Проверьте сеть и попробуйте снова.",
    retry: "Повторить",
  },
  en: {
    title: "No connection",
    text: "The panel is not responding. Check the network and try again.",
    retry: "Try again",
  },
  zh: {
    title: "无法连接",
    text: "面板没有响应。请检查网络后重试。",
    retry: "重试",
  },
};

const lang = (navigator.language || "ru").slice(0, 2);
const words = WORDS[lang] || WORDS.ru;
document.documentElement.lang = WORDS[lang] ? lang : "ru";
document.querySelector("[data-offline-title]").textContent = words.title;
document.querySelector("[data-offline-text]").textContent = words.text;
const retry = document.querySelector("[data-offline-retry]");
retry.textContent = words.retry;
retry.addEventListener("click", () => window.location.reload());
