// Сборка телефонного пульта: Vite 8 (Rolldown) → `src/DshPanel/WebAssets` (эта папка коммитится).
//
// Особенности, найденные пробой 29.10.2026 и закреплённые здесь:
//   * стили и скрипты — только свои файлы: ни шрифтов, ни картинок с чужих адресов;
//   * HTML собирает КАЛИТКА (у неё boot, язык и слова), поэтому сборка кладёт рядом `shell.html`
//     с подстановками и `assets.json` — карту имён, по которой калитка собирает страницу.

import { createHash } from "node:crypto";
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { defineConfig, type Plugin } from "vitest/config";
import react from "@vitejs/plugin-react";

const OUT_DIR = resolve(import.meta.dirname, "../DshPanel/WebAssets");

const SHELL = `<!doctype html>
<html lang="__LANG__">
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
    <meta name="color-scheme" content="light dark" />
    <title>__TITLE__</title>
    <meta name="theme-color" content="#16161a" />
    <meta name="mobile-web-app-capable" content="yes" />
    <meta name="apple-mobile-web-app-capable" content="yes" />
    <link rel="manifest" href="__MANIFEST__" />
    <link rel="stylesheet" href="__CSS__" />
  </head>
  <body>
    <!-- Волна 8 (5.5): splash пока грузится скрипт; main.tsx гасит его 200 мс и убирает. -->
    <div id="splash" class="dp-splash" aria-hidden="true">
      <p class="dp-splash-loading">__LOADING__</p>
      <p class="dp-splash-fallback">__BOOT_FALLBACK__</p>
    </div>
    <div id="root" data-boot="__BOOT__"></div>
    <noscript>
      <h1>__NOSCRIPT_TITLE__</h1>
      <p>__NOSCRIPT_TEXT__</p>
    </noscript>
    <script type="module" src="__JS__"></script>
  </body>
</html>
`;

/**
 * Кладёт в сборку оболочку с подстановками и карту имён. Калитка подставляет язык, заголовок,
 * `boot` (экранированный), строку загрузки и слова `<noscript>` — и отдаёт готовый HTML.
 */
function shellPlugin(): Plugin {
  let outDir = OUT_DIR;

  return {
    name: "dsh-phone-shell",

    configResolved(config) {
      outDir = resolve(config.root, config.build.outDir);
    },
    generateBundle(_options, bundle) {
      let js = "";
      let css = "";
      for (const [fileName, item] of Object.entries(bundle)) {
        if (item.type === "chunk" && item.isEntry) js = `/${fileName}`;
        if (item.type === "asset" && fileName.endsWith(".css")) css = `/${fileName}`;
      }
      if (js === "") this.error("entry chunk not found — shell would reference nothing");
      // Web app manifest — ТОЛЬКО под /assets/: корневой /manifest.webmanifest запрещён
      // проверкой PhoneGateTests (защита «статику движка не проксируем»).
      this.emitFile({
        type: "asset",
        fileName: "assets/app.webmanifest",
        source: `${JSON.stringify(MANIFEST, null, 2)}\n`,
      });

      this.emitFile({ type: "asset", fileName: "shell.html", source: SHELL });
      this.emitFile({
        type: "asset",
        fileName: "assets.json",
        source: `${JSON.stringify(
          {
            shell: "shell.html",
            js,
            css,
            manifest: "/assets/app.webmanifest",
            placeholders: [
              "__LANG__",
              "__TITLE__",
              "__BOOT__",
              "__LOADING__",
              "__BOOT_FALLBACK__",
              "__NOSCRIPT_TITLE__",
              "__NOSCRIPT_TEXT__",
              "__JS__",
              "__CSS__",
              "__MANIFEST__",
            ],
          },
          null,
          2,
        )}\n`,
      });
    },

    // ⚠️ `assets.json` и `manifest.json` — ЕДИНСТВЕННЫЕ .json в сборке, и сторож кодировки
    // требует у .json CRLF (правило 12.10.2026: файл читают cmd.exe/PowerShell 5.1). Vite пишет
    // LF, поэтому здесь концы строк приводятся к CRLF ПОСЛЕ сборки — и `check:assets` сравнивает
    // уже одинаковые байты (свежая сборка проходит тот же шаг).
    closeBundle() {
      for (const name of ["assets.json", "manifest.json"]) {
        const file = resolve(outDir, name);
        if (!existsSync(file)) continue;
        writeFileSync(file, readFileSync(file, "utf8").replace(/\r?\n/g, "\r\n"));
      }

      // Service worker: список статики и имя кэша рождаются ЗДЕСЬ, по фактическим именам
      // (хешированные js/css, manifest, иконки, офлайн-страница). Оболочка / и API не входят.
      // DEF-269: манифест ИСКЛЮЧЁН из PRECACHE — WebAPK сверяет theme_color по сети
      // (web.dev/articles/manifest-updates), а cache-first копия старой сборки держала бы
      // синюю полосу прошлого theme_color; адрес манифеста при этом не меняем (там же: не менять имя/место).
      const swFile = resolve(outDir, "sw.js");
      if (existsSync(swFile)) {
        const files = walk(outDir)
          .filter((name) => name.startsWith("assets/"))
          .filter((name) => !name.endsWith(".webmanifest"))
          .sort();
        const cache = createHash("sha256").update(files.join("|")).digest("hex").slice(0, 16);
        const precache = files.map((name) => `/${name}`);
        const source = readFileSync(swFile, "utf8")
          .replace("const PRECACHE = [];", `const PRECACHE = ${JSON.stringify(precache)};`)
          .replace("__CACHE__", cache);
        writeFileSync(swFile, source);
      }
    },
  };
}

function walk(root: string, prefix = ""): string[] {
  const out: string[] = [];
  for (const entry of readdirSync(resolve(root, prefix))) {
    const name = prefix === "" ? entry : `${prefix}/${entry}`;
    const full = resolve(root, name);
    if (statSync(full).isDirectory()) out.push(...walk(root, name));
    else out.push(name.replaceAll("\\", "/"));
  }
  return out;
}

const MANIFEST = {
  id: "/",
  name: "DSH Panel",
  short_name: "DSH",
  description: "DSH Panel on the phone",
  start_url: "/",
  scope: "/",
  display: "standalone",
  background_color: "#101013",
  theme_color: "#16161a",
  icons: [
    { src: "/assets/icon-192.png", sizes: "192x192", type: "image/png", purpose: "any" },
    { src: "/assets/icon-512.png", sizes: "512x512", type: "image/png", purpose: "any" },
    {
      src: "/assets/icon-maskable-512.png",
      sizes: "512x512",
      type: "image/png",
      purpose: "maskable",
    },
  ],
  // Волна 8 (5.3): shortcuts манифеста — один ожидаемый переминт WebAPK. Входы идентичности
  // (id/start_url/scope/иконки) НЕ меняются (сторож def295), меняется только список ярлыков.
  // Ярлык ведёт на существующий маршрут `/?new=1` (App.readRoute: «Новая задача»).
  shortcuts: [
    {
      name: "New task",
      short_name: "New task",
      description: "Open the new task form",
      url: "/?new=1",
      icons: [{ src: "/assets/icon-192.png", sizes: "192x192", type: "image/png" }],
    },
  ],
};

export default defineConfig({
  base: "/",
  plugins: [react(), shellPlugin()],
  build: {
    outDir: OUT_DIR,
    emptyOutDir: true,
    assetsDir: "assets",
    manifest: "manifest.json",
    sourcemap: false,
    target: "es2022",
    rollupOptions: {
      input: resolve(import.meta.dirname, "src/main.tsx"),
      output: {
        entryFileNames: "assets/[name]-[hash].js",
        chunkFileNames: "assets/[name]-[hash].js",
        assetFileNames: "assets/[name]-[hash][extname]",
      },
    },
  },
  test: {
    environment: "jsdom",
    include: ["src/**/*.test.{ts,tsx}"],
  },
});
