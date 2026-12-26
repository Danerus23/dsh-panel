// Волна 8 (5.4): цель длинного нажатия с ОДНИМ действием «Копировать текст» (clipboard API).
// Вид утверждён владельцем 15.12 ~19:16 (вариант A, меню у текста, без скрима): подсветка
// удержанного, меню над текстом (у верхней кромки — под ним), тост «Скопировано»/отказ — 5 с.
// Сам Clipboard-путь и тост держит экран (один writeClipboard на пульт, DEF-202) — сюда приходит
// `onCopy`, поэтому сообщение, отчёт хода и пункт очереди используют один и тот же орган.

import type { HTMLAttributes, ReactNode } from "react";
import { ContextMenu, type ContextMenuAction, useContextMenuTarget } from "./ContextMenu";
import { IconCopy } from "./icons";
import type { T } from "../words";

export type CopyMenuTargetProps = {
  /** Тег цели: сообщение (`div`/`li`) или текст пункта очереди (`p`). */
  as?: "div" | "li" | "p";
  className?: string;
  /** Что копировать — ИСХОДНЫЙ текст сообщения/задачи, не разметка. */
  text: string;
  /** Доступное имя меню (словарь: «Действия с сообщением» / «Действия с задачей»). */
  label: string;
  t: T;
  onCopy: (text: string) => void;
  children: ReactNode;
} & Omit<HTMLAttributes<HTMLElement>, "children" | "className" | "onCopy">;

export function CopyMenuTarget({
  as = "div",
  className = "",
  text,
  label,
  t,
  onCopy,
  children,
  ...rest
}: CopyMenuTargetProps) {
  const { anchor, close, targetProps } = useContextMenuTarget();
  const Tag = as;
  const actions: ContextMenuAction[] = [
    {
      key: "copy",
      label: t("PhoneWebCopyText"),
      icon: <IconCopy />,
      onSelect: () => onCopy(text),
    },
  ];
  const classes = `${className} dp-copy-target`.trim() + (anchor !== null ? " dp-menu-held" : "");
  return (
    <>
      <Tag {...rest} {...targetProps} className={classes}>
        {children}
      </Tag>
      <ContextMenu anchor={anchor} label={label} actions={actions} onClose={close} />
    </>
  );
}
