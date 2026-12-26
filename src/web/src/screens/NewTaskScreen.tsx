// Экран «Новая задача» (`/?new=1`) — паспорт §3.2 + S6 «выбор пространства».
//
// Одна колонка, одна дверь (D2). S6 (слово владельца 16.11.2026, опрос r1 п. F): композер ТОТ ЖЕ,
// что в сессии, «добавляется только рабочее пространство» — поэтому здесь не второй композер, а
// строка «Пространство» над полем (её рисует `TaskComposer` по доводу `space`).
//
// ПОЧЕМУ ВЫБОР ОБЯЗАТЕЛЕН: с S6 дверь создания требует `workspaceId` и без него отказывает ДО
// движка (`t3` ADR-5). Значит «Без группы» с телефона больше не появляется, а кнопка «Отправить
// задачу» без выбора не отправляет — причина названа словами (`PhoneTaskWorkspaceRequired`).
//
// «ПО УМОЛЧАНИЮ» — ПЕРВОЕ ПРОСТРАНСТВО В ПОРЯДКЕ РЕЕСТРА (слово владельца 16.11.2026, r2 §1.5):
// не «самое свежее» и не пустое. Прежнее правило проекта (t3 ADR-5 п. 3) этим словом отменено.
//
// 0 ПРОСТРАНСТВ — создание недоступно: строка говорит слово обязательности, под ней объяснение,
// а создание пространства с телефона в S6 невозможно: дверь `workspace/create` отложена в S6b
// (правка капитана по отчёту безопасности t4) — пункта «Новое пространство…» в листе НЕТ.
//
// После `200` с `sessionId` история ЗАМЕНЯЕТСЯ на `/?session=<id>` — отправленная форма
// израсходована, «назад» ведёт за неё, а не в неё (отступление вердикта t10 §2 п. 4; на отказе
// URL, текст, выбранное пространство и черновик целы).

import { useEffect, useRef, useState } from "react";
import { IconChevronLeft } from "../components/icons";
import { DRAFT_NEW_KEY } from "../config";
import { useDraft } from "../hooks/useDraft";
import { usePhoto } from "../hooks/usePhoto";
import { useSessions } from "../hooks/useSessions";
import { useTask } from "../hooks/useTask";
import { useVisible } from "../hooks/visibility";
import { defaultWorkspace, type WorkspaceItem } from "../model/list";
import { TaskComposer, type ComposerStatus, type SpaceBlock } from "../components/TaskComposer";
import { WorkspacePicker } from "../components/WorkspacePicker";
import type { T } from "../words";

export type NewTaskScreenProps = {
  t: T;
  onBack: () => void;
  /** `200` с `sessionId`: экран заменяет адрес и открывает заведённый разговор. */
  onCreated: (sessionId: string) => void;
};

export function NewTaskScreen({ t, onBack, onCreated }: NewTaskScreenProps) {
  const heading = useRef<HTMLHeadingElement>(null);
  const bar = useRef<HTMLElement | null>(null);
  const draft = useDraft(DRAFT_NEW_KEY);
  /**
   * СКРЕПКА-ВЛОЖЕНИЕ — КАК В СЕССИИ (слово владельца 22:23: «Композер я вижу не такой же. нет
   * скрепки»; r2-vid §1.4: «убирать скрепку из вида нельзя»). Тот же `usePhoto`: системный выбор,
   * сжатие, лента 48, просмотр. Готовка снимков локальна — сессия для неё не нужна.
   */
  const photo = usePhoto(t, draft);
  const [noSession, setNoSession] = useState(false);
  const created = useRef(false);

  // Пространства читаются ТЕМ ЖЕ чтением списка (`GET /api/phone/sessions`): отдельной двери у них
  // нет (`t3` ADR-2 — расширено одно чтение). Подсказка `stale` тут не нужна, но и не мешает.
  const visible = useVisible();
  const sessions = useSessions(visible);
  const workspaces: readonly WorkspaceItem[] = sessions.list?.workspaces ?? [];

  /** Выбор человека; `null` — ещё не выбирал, работает правило DSH. */
  const [picked, setPicked] = useState<{ id: string; title: string } | null>(null);
  const [picker, setPicker] = useState<HTMLElement | null>(null);

  const automatic = defaultWorkspace(sessions.list);
  const current: { id: string; title: string } | null =
    picked ?? (automatic === null ? null : { id: automatic.id, title: automatic.title });

  const space: SpaceBlock = {
    label: t("PhoneWebTaskSpaceLabel"),
    value: current === null ? t("PhoneTaskWorkspaceRequired") : current.title,
    selected: current !== null,
    note: sessions.list !== null && workspaces.length === 0 ? t("PhoneWebWorkspacesEmpty") : "",
    open: (from) => setPicker(from),
  };

  // ФОТО ИДУТ ТОЙ ЖЕ ДОРОГОЙ, ЧТО В СЕССИИ (S6, r2): композер один, и его скрепка не должна быть
  // украшением. В теле двери они уезжают полем `images[]` — читает ли их дверь создания, решает
  // калитка (t3 ADR-5 сегодня описывает тело без вложений); экран своих правил не выдумывает.
  const task = useTask(
    t,
    draft,
    photo.photos,
    { kind: "new", workspaceId: current === null ? "" : current.id },
    (answer) => {
      if (answer.sessionId === "") {
        // Дверь сказала «принято», но сессии не назвала — открывать нечего, говорим словами.
        setNoSession(true);
        return;
      }
      if (created.current) return;
      created.current = true;
      onCreated(answer.sessionId);
    },
  );

  useEffect(() => {
    heading.current?.focus();
  }, []);

  const primaryLabel =
    (task.outcome.kind === "failed" &&
      task.outcome.repeatable &&
      task.outcome.requestId !== "" &&
      task.outcome.requestId === draft.requestId) ||
    noSession
      ? ("PhonePageRepeatButton" as const)
      : ("PhoneWebTaskSend" as const);

  const status: ComposerStatus = (() => {
    if (noSession)
      return {
        words: t("PhoneTaskNewFailedFormat", t("PhoneTaskReasonNoConnection")),
        tone: "danger",
        inbox: null,
      };
    if (task.outcome.kind === "sending") return { words: "", tone: "quiet", inbox: null };
    if (task.outcome.kind === "created")
      return { words: task.outcome.words, tone: "ok", inbox: null };
    if (task.outcome.kind === "failed")
      return { words: task.outcome.words, tone: "danger", inbox: null };
    return { words: "", tone: "quiet", inbox: null };
  })();

  return (
    <main className="dp-page dp-page-composer" inert={picker !== null}>
      {/* «Назад» — ТОТ ЖЕ орган, что в сессии (D1 §8, слово владельца 11.11.2026): иконка-кнопка
          44×44, видимого слова нет — имя несёт `aria-label` (`PhoneWebBackToList`). Адрес `href="/"`
          остаётся ссылкой (глубокая ссылка, «открыть в новой вкладке»), а обычное нажатие ведёт
          без перезагрузки — как у строк списка. */}
      <header className="dp-head">
        <a
          className="dp-quiet dp-icon-button dp-head-back"
          href="/"
          aria-label={t("PhoneWebBackToList")}
          onClick={(event) => {
            if (event.metaKey || event.ctrlKey || event.shiftKey) return;
            event.preventDefault();
            onBack();
          }}
        >
          <IconChevronLeft aria-hidden="true" />
        </a>
      </header>

      <TaskComposer
        t={t}
        idPrefix="dp-new"
        headingLevel={1}
        headingKey="PhoneWebTaskNew"
        headingRef={heading}
        note={t("PhoneWebTaskNewNote")}
        draft={draft}
        sending={task.sending}
        status={status}
        onSend={() => {
          photo.dismiss();
          task.send("queue");
        }}
        primaryLabel={primaryLabel}
        stop={null}
        // Вложение — ТО ЖЕ, что в сессии (S6, r2-vid §1.4); вклиниваться некуда — хода нет.
        photo={photo}
        canSteer={false}
        barRef={bar}
        space={space}
      />

      {picker !== null ? (
        <WorkspacePicker
          t={t}
          workspaces={workspaces}
          selectedId={current === null ? null : current.id}
          // Подпись «по умолчанию» (t16) ставится тому пространству, которое подставит правило, —
          // не «выбранному»: после выбора человека умолчание остаётся прежним (первое в реестре).
          defaultId={automatic === null ? null : automatic.id}
          from={picker}
          onClose={() => setPicker(null)}
          onPick={(id, title) => setPicked({ id, title })}
        />
      ) : null}
    </main>
  );
}
