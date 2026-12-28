<p align="center">
  <img src="docs/logo.png" alt="DSH Panel" width="128">
</p>

<h1 align="center">DSH Panel</h1>

<p align="center">
  A control panel for the local <b>DeepSeek Harness</b> server on Windows:<br>
  it runs the server and watches it from the tray, installs and updates DSH itself from a verified
  set of versions, shows balance and peak windows, makes and restores copies, keeps a phone remote —
  sessions, the agent's questions, tasks and the queue — and updates itself.
</p>

<p align="center">
  <a href="https://github.com/Danerus23/dsh-panel/releases/latest"><img src="https://img.shields.io/github/v/release/Danerus23/dsh-panel?label=release&color=2f855a" alt="Release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Danerus23/dsh-panel?color=blue" alt="MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/languages-%D1%80%D1%83%D1%81%20%7C%20en%20%7C%20%E4%B8%AD%E6%96%87-6b46c1" alt="ru / en / zh">
  <a href="https://github.com/Danerus23/dsh-panel/releases"><img src="https://img.shields.io/github/downloads/Danerus23/dsh-panel/total?color=orange" alt="Downloads"></a>
</p>

<p align="center">
  <a href="#whats-new-in-262">What's new in 2.6.2</a> ·
  <a href="#whats-new-in-261">What's new in 2.6.1</a> ·
  <a href="#whats-new-in-260">What's new in 2.6.0</a> ·
  <a href="#how-to-update">How to update</a> ·
  <a href="#installation">Installation</a> ·
  <a href="#what-it-does">What it does</a> ·
  <a href="#what-is-missing">What is missing</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="#building-from-source">Building from source</a> ·
  <a href="#support-the-project">Support</a> ·
  <a href="README.ru.md">Русский</a> ·
  <a href="README.zh.md">中文</a>
</p>

![Panel, English](docs/screenshots/en/panel.png)

**Your DSH server, under control — and in your pocket.** One file, `DshPanel.exe`: installed into
your user profile, no administrator rights, no separate .NET install — the runtime is inside. This
panel version is **2.6.2**.

Start and stop the server, install, update and roll back DSH from a verified set, a tray icon that
shows its state, your balance, peak windows and price history, copies of your data with restore,
**a phone remote** — sessions, the agent's questions, tasks and the queue — and the panel updating
itself, all of it **in three languages: Russian, English and Chinese**.

**The phone remote is the panel's flagship.** Live sessions and a session itself, the agent's
questions, tasks and the queue, gestures and smooth transitions, an offline task queue, install as
an app — your DSH in your pocket, on your own network. The details are in the
[“Phone”](#the-phone) subsection.

Peak windows are shown in **your local time**, prices come with a history of changes rather than from
memory, and the sign-in link opens only when you click it.

Nothing to unpack by hand: the panel installs DSH from npm by a verified set of versions, and it
needs the network for that. What it does not do is in [“What is missing”](#what-is-missing).

Russian is the original. **English and Chinese are translated from the Russian:** the meaning is
right, but some wording may not sound native.

## What's new in 2.6.2

A small release after 2.6.1: the phone remote shows a run and photos in full again, the feed no longer pulls down, and the header no longer slips when you scroll back to the very top.

* **A run after reconnecting.** The feed gathers a run into one block — "Run N" with "Reasoning" and call groups; a window that starts in the middle honestly says "Continued run" and "Start not loaded".
* **Photos.** A gallery snapshot opens at once and after returning; the full frame and editing a photo item work again.
* **Scrolling and words.** An upward gesture releases the feed after a pause or reconnect; refusals come in the phone's language; the copy result's time matches the copy list.
* **Header and checks.** The sticky header no longer slips down on a top overscroll; the update watcher's clock and the repair waiting are injected in tests.

Details are in the [version history](CHANGELOG.md), section 2.6.2.

## What's new in 2.6.1

A small release after 2.6.0: the balance is easier to read and several long-standing rough edges are gone.

* **Balance from your account.** If you are signed in to your DSH account, the panel takes the balance from the account — even without a model key; if that fails, it quietly asks by key. Next to the amount you can see where the number came from: "by account" or "by key", and when neither is available — the reason in words, not zero. The account request is limited to 12 seconds.
* **Balances in several currencies.** Amounts have two decimal places, the source label is visible next to the date, and the lines no longer run into the refresh button. The warning threshold follows the primary currency: US dollars when present, otherwise the first currency.
* **Copies, words, remote.** The archive calls itself full or thin, an abandoned `.part` is removed in the command line too; the "DSH server" hints again talk about visible buttons; drafts are cleared on sign-out and unpair, focus returns, and the header no longer slips off screen when the keyboard opens.
* **Reliability and build.** A crashed panel leaves a record in the log, a stalled operation releases the busy state on time; "About → Build" shows the short commit and the wave name.

Details are in the [version history](CHANGELOG.md), section 2.6.1.


## What's new in 2.6.0

* **The panel is ready for the new DSH 0.3.0 engine.** Every skill it has — the server, sessions,
  tasks, the agent's questions, balance, copies and the phone remote — has been checked live on the
  new engine.
* **Engine updates are calm:** a safety copy before the replacement, a live check after the install,
  the previous version stays on disk and you can go back to it.
* **Sessions stay visible in both directions between 0.2.1 and 0.3.0** — moving forward or rolling
  back hides nothing.
* **The phone remote is ready for the new engine** — everything it could do in 2.5.0 works on 0.3.0
  too.

**And everything accumulated since 2.5.0 — for the first time in a public release.** The last public
release was 2.5.0; since then the panel has been improving continuously, and 2.6.0 delivers it all
at once: the remote has become a full phone app — gestures, an offline queue, a live connection,
install as an app — and the 0.3.0 engine is supported. The full list is in the version history
([`CHANGELOG.md`](CHANGELOG.md)), section "What has accumulated since the last release".

The offer to update the engine to 0.3.0 will appear in the "Update" section after the hint about the
new verified version is published — a separate step that follows the panel release; until then the
default version is **`0.2.1-rc.2`**. The update order is **panel → plugins → engine**; the procedure
with the exact plugin versions is in the version history, section 2.6.0.

## How to update

Open the **“Update”** section and press **“Check now”**. The panel finds the new version, downloads
`DshPanel.zip` from this release, checks its sum and replaces its files **after the panel exits**; a
safety copy of the previous version is taken first. Nothing to unpack or uninstall by hand.

`dsh-panel-setup.exe` from the files below is for a **closed** panel: it stops a running panel
itself, so leave the panel from the tray menu first — “Exit”, not “Stop”: “Stop” shuts down the DSH
server together with the agent's work.

Updating the engine and the plugins are separate steps: **panel first, then plugins, then the
engine**. The full procedure (the copy, the exact plugin versions, the setting) is in section 2.6.0
of the version history.

Whom this update is not for and what the panel does not do — [“What is missing”](#what-is-missing).

## Installation

1. Download `dsh-panel-setup.exe` from the [latest release](../../releases/latest) and run it. It
   installs the panel **into your user profile** — `%LOCALAPPDATA%\Programs\DSH Panel` — and **asks
   for no administrator rights**.
2. Or take the portable `DshPanel.zip`: unpack it anywhere and run `DshPanel.exe`. That changes
   nothing on the system.
3. Then press **Start** — the panel brings up your DSH server and shows its state. The entry link
   opens in your browser from a separate button.
4. No DSH server at all — the “Update” section installs it from a verified set; the panel says
   itself what is missing on the first run.

If you already have an **earlier panel**, the installer goes over it: both use the same package
identity, so the tray keeps one panel, not two. An earlier panel can also update itself — see
[“How to update”](#how-to-update).

**What it needs:** Windows 10 or 11, x64. No .NET install. It also needs the network and npm: the
panel installs DSH from npm by a verified set, and takes the system Node when it fits — otherwise it
downloads its own (see “What is missing”).

## What it does

### The server

Start, restart and stop the local DSH server — with buttons, no command line. The panel shows the
real state: running, stopped, or the port taken by another program. The entry link opens in your
browser **only when you click it** — the panel never opens it by itself and never shows it. Next to
it is the server log: you can read what the server printed while starting.

### Picking up a server that is already running

If a DSH server is already up, the panel finds it on port 3080 or on another port, shows you the
finding and asks whether to take it under control. Your answer is **remembered**, so from the next
start the same server is taken automatically. While a foreign server answers, the panel does not
start its own — no second engine on the same data. If more than one DSH runs on the machine, the
panel shows a row for each, marked “the panel's server” or “a found server”, and each has its own
“Take over” button. A foreign installation the panel never touches.

### The DSH server: install, update, roll back

The panel installs the DSH server itself, over the network, **from a verified set of versions**:
only what the panel has verified is installed, and every package is checked. There are three
verified sets — `0.1.5-rc.2`, `0.2.1-rc.2` and `0.3.0-rc.4`, and the set files' sums are pinned in
the build. The “Update” section has a “DSH server” block: the first line is **your own** version,
then the **recommended** (verified) one and the **fresh** one from the npm registry, with words
about how they differ. The main button installs the verified version; a fresh one without a
verified set is refused in words; when there is no server at all, the button is called “Install”.
Which verified version the main button installs is decided by the version hints — they are updated
separately from the panel.

Before replacing a version the panel always asks in words: it will stop the DSH server, take a
copy, install the new version; agent work will be interrupted. It takes a safety copy of the
profile (a failed copy refuses the update — there is no such thing as half an archive), stops
**only its own** server, installs the verified version and **checks what was installed live**:
raises it on a free port and looks that everything needed works. Passed — the server comes back up
on the new version; failed or broken — the **previous** one comes back. Words before the deed, one
line after it.

The panel keeps **two** versions on disk — the current and the previous one — so going back does
not mean reinstalling. If the system runtime does not fit by version, the panel downloads **its
own** — from the official source and with the sum checked; the system one is not touched. The
runtime is chosen so that it fits both versions.

About sessions the panel speaks **in numbers**, not in general words: how many sessions the
previous engine will not see after a rollback. Between 0.2.1 and 0.3.0 sessions are visible in both
directions; a rollback to the older 0.1.5 hides new-format sessions — the panel names the number
before the rollback, while the step that brings visibility back (removing the new journal file
from the session folder) is done by a human. The panel reads no session content — it only counts
files.

**New in 2.6.0:** the verified version **`0.3.0-rc.4`** is already supported by the panel. The
offer to update will appear when the hint about the new verified version is published; at the time
of the 2.6.0 release the hints recommend **`0.2.1-rc.2`**.

### The phone

**Your DSH in your pocket.** The phone page is a full remote, built for the phone rather than a
shrunk web interface: an installable app, gestures and smooth transitions, an offline task queue,
QR pairing, device management, a layout that reaches a tablet and a foldable. The engine's general
web interface does not offer this set as a phone experience.

**Pairing and devices.** The settings have a “Phone” section: the “Allow the phone” switch, the
port, the “Show the code” button — **six digits** with a lifetime, and the address the panel waits
on for the phone. Next to it is a **QR code** with the address and port: a camera opens the phone
page straight away, no need to type the code by hand. Connected phones are shown as cards: inside
each are its browser sessions (Chrome, Yandex Browser and others); a new browser on the same phone
is a new session, not a new phone. Unlinking is per phone. The device pass is signed and bound to
the device. The tray menu carries a “Phone: connected” or “Phone: waiting to connect” line.

**What you see and what you can do.**

* The list of live sessions; a bell with a count shows how many questions wait for an answer.
* A session itself: the feed reads like a messenger — your message on the right, the agent's answer
  on the left. A work run is a header and a folded block: “Reasoning” and call groups inside, the
  finished report outside. The answer comes formatted: paragraphs, lists, bold and italic, code,
  quotes.
* The agent's question arrives by itself: options are tapped, your own answer is typed in words,
  and “Answer” sends it once. “Cancel the agent's run” says plainly that the work of that run will
  not continue.
* Tasks and the queue: a task goes into the open session or a new one. Both composer buttons always
  stand side by side — “Stop” and “Send”: “Send” puts the task into the queue, during a run too;
  Enter sends, Shift+Enter is a new line. The queue is fully visible, an item has “Remove” with a
  question; “Stop” stops the current run and says the queued tasks stay.
* Live state without refreshing the page: the header says “Working” or “Waiting for an answer”, the
  feed and the queue arrive as a stream, the list re-reads when you open it or come back to the tab.

**It feels like an app.** Gestures and smooth transitions: the task sheet follows your finger and
closes with a swipe down, the system Back button or Esc; the list and a session switch smoothly; a
sent task appears in the feed at once, and if something goes wrong it comes back with an
explanation — it can be undone. A light vibration, a badge with the number of new messages on the
app icon, a “New task” shortcut, long-press a message — “Copy text”. The layout reaches a tablet
and a foldable: up to 720 points wide the lines stay no longer than 60 characters.

**The offline queue.** A task typed without a connection is not lost: it waits in a local queue on
the phone. When the network returns, the remote shows it against the fresh state and sends it only
after you confirm. On unlinking or clearing the cache the queue is removed. This is a queue of text
tasks, not a full offline mode.

**Install as an app.** The install wizard walks you through the steps and says honestly what will
work in your browser: in Chrome with a Google account — a separate app window (WebAPK) and an icon
on the home screen; without a Google account or in another browser — a shortcut or a browser
window. The installed app keeps its identity across updates.

**Language.** The remote speaks Russian, English and Chinese; the switch is live, without a
reload, and the default language comes from the phone.

The firewall rule for the phone is placed **only when you click**, and it is narrow: private
profile only, the panel's port only, this program only and your own subnet only.

The phone shows **only root conversations**: a subagent session cannot be opened without the
parent's address, so it is not in the list, and the panel writes the number of hidden ones into its
journal. An answer counts as sent only when the server **accepted** it: “not accepted” is shown as
a refusal, and the question stays open.

The phone works **on your own network** and makes no external connections. The connection is
**HTTPS with the panel's local certificate**: the root certificate is installed on the phone once
(the install wizard, the "certificate" step, or by hand), and the leaf is reissued automatically;
without a trusted certificate the browser will warn. A fallback HTTP entry on the same port
remains — unencrypted. What it does not have yet — attachments, tables and panel data; the full
list of limits is in [“What is missing”](#what-is-missing).

### The tray

The tray icon shows the state in colour: green — the server answers, red — it does not, grey — the
panel knows nothing about the server. A peak dot sits in the corner of the icon. Clicking the icon
opens the window, the right button opens the menu, and the menu header carries three state lines:
the server, the agent with its balance, and the tariff. Both the close button and “minimise” send
the window to the tray: the server keeps running. The companion windows (copies, update, peaks)
hide and close together with the panel — one button on the taskbar.

### Balance and peak windows

Balance is read from your DSH account — or by the key of the active model when the account does not answer — and refreshed on a schedule; the low-balance
notification threshold is configurable. Peak windows are shown in **your local time**, with a
countdown to the switch. The panel tells you when a peak is about to start and when the balance
falls below your threshold, and how long is left until the tariff switches. A balloon on start says
where the panel lives.

### Prices and price history

The “Cost” table is parsed from the official pricing page. Separately the panel keeps a **history
of changes**: a record appears only when prices or peak windows have **actually changed**. Each new
record is compared with the previous one, the newest is marked “current”, a price rise is shown in
red with an up arrow and a drop in green with a down arrow. When something changes, the balloon
says **what exactly** changed.

### Copies and restore

A copy of your DSH data is a ZIP archive with a manifest inside: what the copy holds and SHA-256
sums of the data files. The panel lists the copies it has, and before restoring it lays out a plan:
what exactly will come back and where, changing nothing on disk. Restoring takes a safety copy of
the current state first, automatic copies are taken on a schedule and rotated (keep the last N),
and the size of a copy is one of three modes. The engine and Node can go into the copy — then
restoring is possible even without a network. **Private keys** outside `~/.dsh` go into a copy only
with a separate permission, and then the archive itself becomes the key. A **“copy to hand over”**
is a one-off action, not a setting: the checkbox in the copies window clears itself after the copy,
and scheduled copies are never shareable. The access-key file is not put into such a copy at all,
so it can be given to another person. **Private keys together with a copy to hand over are
refused** — the panel says why, in words.

### Updating itself

The panel asks for releases once a day, shows the release notes **in the panel's own language**
and can “skip this version”. The answer — both what you have and what is out — lives **in the
settings, in the “Update” section**: there is no separate update window. What the panel downloads
is checked against SHA-256, unpacked with a version check, and the files are replaced by a separate
script **that can roll back** to the previous version. The panel then tells you the outcome in
words: updated, rolled back, or the panel folder was not the one it replaced.

### First run

The first-run window shows **once** and speaks to the point: what is missing (the DSH server, the
model key) and what to do. It has “Check again” and a button “Open the Update section”; the panel
is already working and living in the tray. No DSH server at all — the “Update” section installs it
from a verified set.

### Three languages

Russian, English and Chinese. The language switch is in the settings; on the panel the language
applies at the next start. On the phone remote the switch is live, without a reload.

### Reporting a problem

The “About” settings section has a report button. The panel assembles a technical report and
**shows you exactly the text that will leave**. Nothing is sent on its own: the report goes out
only when you press a button — open a new issue in your browser, copy it, or save it to a file.
The model key, the balance and the entry link never get into the report. **There is no telemetry**:
the panel sends no data about your work — every network request it makes is functional: balance,
prices, releases, the engine install.

### Settings

Start with Windows (optional), theme (light, dark, or as in Windows), the port of the panel's own
server, and the server working folder. The “Server” section carries an environment report: what the
panel looked for, what it found, which versions of DSH, Node, npm and pnpm are installed and where
exactly — with paths. The same section carries the table of skills: what the panel can do with
this DSH server, each skill in words.

### Why you can trust us

* **Checks.** 2873 C# tests, 311 web-module tests and 491 end-to-end scenarios — all green; the
  watchdogs are verified by mutations: a check that cannot fail is worth nothing.
* **The release.** The release tree is checked for identity against the tag; the installer is run
  on a clean virtual machine: install, first run, removal. The winget manifests are built from the
  actual release numbers.
* **Three languages.** The release notes come out in all three languages at once; the dictionaries
  are guarded by a key-parity check.

## What is missing

* **There are no attachments, tables or panel data on the phone.** A file cannot be sent from the
  phone; a picture in the agent's answer is shown by its description, a table — as text; the
  balance, prices and the server journal are not on the phone. The phone works **only on your own
  network** and makes no external connections. The gate answers over **HTTPS with the panel's
  local certificate**: the root certificate is installed on the phone once (the install wizard,
  the "certificate" step, or by hand), and the leaf is reissued automatically; without a trusted
  certificate the browser will warn. A fallback HTTP entry on the same port remains — it is
  unencrypted; in both cases the sign-in is protected by the six-digit code and the device pass.
* **There are no system notifications, and no full offline work.** While the phone is in your
  pocket the panel does not ring. Without a network, cached snapshots of the list, the session
  and the queue open, along with an honest offline page; new tasks wait in a local queue on the
  phone and are sent after the network returns and a reconciliation — with your confirmation.
* **No engine and no Node come with the download.** The installer and the archive carry neither:
  the panel installs DSH **from npm** by a verified set, so the network is needed. The system Node
  is used when it fits; otherwise the panel downloads its own.
* **There is no code signing — SmartScreen will warn you.** On the first run it will say the
  publisher is unknown: no signing certificate was bought. That is expected; you can still run the
  installer through “More info” → “Run anyway”.
* **The panel installs and updates only ITS OWN DSH server.** It never touches a foreign
  installation: it shows the version and what it can do with it. A fresh version from the registry
  is shown, and installed only when its own set exists — by a separate button with a confirmation.
  “A set exists” does not mean “verified”. The panel can install three verified engine versions —
  `0.1.5-rc.2`, `0.2.1-rc.2` and `0.3.0-rc.4`; which one the main button recommends is decided by
  the version hints — they are updated separately from the panel.
* **The panel does not update profile plugins by itself.** If your profile has plugins, update
  them by hand before updating the engine — the procedure with the exact versions is in the 2.6.0
  release notes.
* **The default version is a pre-release (`rc`), and that is not a hedge for caution.** That is how
  upstream releases: DSH has no versions without a pre-release suffix, and it expresses “stability”
  by moving a version to the `latest` tag. “Verified” means “the panel measured this version and
  this set”, not “upstream will not change anything any more”; the set's sum is pinned in the
  build, so a swapped set will not be installed.
* **A rollback to `0.1.5-rc.2` after working under 0.2.1 or 0.3.0 costs one manual step.** The
  session journal of these versions is v4: sessions opened under them are not seen by the old
  0.1.5 engine and it **does not say so**. The panel names the number before a rollback, but does
  not do the step for you — the new journal file (`session.v4…`) is removed from the session folder
  by a human. Between 0.2.1 and 0.3.0 sessions are visible in both directions; nothing is hidden
  there.
* **Subagent sessions do not open from the phone** — they need the parent's address. The phone does
  not show them, and the number of hidden ones goes to the panel's journal.
* **The peak schedule is weekly.** The table runs by days of the week, the same as on the pricing
  page, and knows no Chinese holidays.

## Screenshots

Every window comes in all three languages — the language switch lives in the settings.

![Several panel windows at once.](docs/demo.png)

Several panel windows at once.

| | English | Русский | 中文 |
| --- | --- | --- | --- |
| Main window | [panel](docs/screenshots/en/panel.png) | [панель](docs/screenshots/ru/panel.png) | [面板](docs/screenshots/zh/panel.png) |
| Peaks and prices | [peaks](docs/screenshots/en/peaks.png) | [пики](docs/screenshots/ru/peaks.png) | [价格高峰](docs/screenshots/zh/peaks.png) |
| Price history | [price history](docs/screenshots/en/pricing-history.png) | [история цен](docs/screenshots/ru/pricing-history.png) | [价格历史](docs/screenshots/zh/pricing-history.png) |
| Settings | [settings](docs/screenshots/en/settings.png) | [настройки](docs/screenshots/ru/settings.png) | [设置](docs/screenshots/zh/settings.png) |
| About (settings section) | [about](docs/screenshots/en/about.png) | [о программе](docs/screenshots/ru/about.png) | [关于](docs/screenshots/zh/about.png) |
| Panel update (settings section) | [update](docs/screenshots/en/update.png) | [обновление](docs/screenshots/ru/update.png) | [更新](docs/screenshots/zh/update.png) |
| Phone (settings section) | [phone](docs/screenshots/en/phone.png) | [телефон](docs/screenshots/ru/phone.png) | [手机](docs/screenshots/zh/phone.png) |
| DSH server (settings section) | [server](docs/screenshots/en/server.png) | [сервер](docs/screenshots/ru/server.png) | [服务器](docs/screenshots/zh/server.png) |
| First run | [first run](docs/screenshots/en/first-run.png) | [первый запуск](docs/screenshots/ru/first-run.png) | [首次启动](docs/screenshots/zh/first-run.png) |

## Building from source

```powershell
git clone https://github.com/Danerus23/dsh-panel.git
cd dsh-panel

dotnet build DshPanel.slnx -c Release
dotnet test tests\DshPanel.Tests\DshPanel.Tests.csproj -c Release
dotnet publish src\DshPanel\DshPanel.csproj -p:PublishProfile=win-x64 -o dist
```

The publish profile produces a single self-contained `DshPanel.exe` with .NET, Skia and HarfBuzz
inside — the machine that runs it needs no .NET install.

Building needs the **.NET SDK 10** (the version is pinned in `global.json`) and a network
connection, because packages come from NuGet. The installer is built by
[Inno Setup 7](https://jrsoftware.org/isdl.php) through `installer\build-installer.ps1`, which also
places the release file in `dist\`. The build itself needs no Node and no pnpm — those bring the
server up, they do not build the panel.

## Support the project

The panel is free, open and will stay that way — there is no paid version and none is planned;
donations cover development time: code, builds and checks on clean Windows go through
[lava.top](https://app.lava.top/3686297587).

> **Unofficial tool.** DSH Panel is a panel for the DeepSeek Harness agent: it runs the official
> `dsh` command line and does not change it. DeepSeek and DeepSeek Harness are trademarks of their
> owner.

## License

MIT — see [LICENSE](LICENSE).
