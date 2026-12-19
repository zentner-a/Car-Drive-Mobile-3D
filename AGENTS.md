# Karpathy-Inspired Coding Guardrails

Use these guidelines when writing, editing, reviewing, debugging, or refactoring code.

## Think Before Coding

- State task-relevant assumptions when they affect scope, design, or behavior.
- Ask a concise clarification question when guessing could produce the wrong result.
- Present meaningful tradeoffs when multiple implementation paths are plausible.
- Push back when a requested path is likely to be brittle, unnecessarily broad, or inconsistent with the codebase.

## Prefer Simplicity

- Implement the smallest clear change that satisfies the request and matches local patterns.
- Do not add features, configuration, abstractions, extension points, or speculative error handling that were not requested.
- Avoid abstractions for single-use code unless they clearly simplify the surrounding implementation.
- If a solution grows large or indirect, pause and simplify before continuing.

## Make Surgical Changes

- Touch only files needed for the task.
- Do not refactor, reformat, rename, or clean up adjacent code unless required for the change.
- Match existing style even when a different style would be personally preferable.
- Remove imports, variables, functions, and files made unused by your own edits.
- Mention unrelated dead code or suspicious behavior instead of deleting it.

## Work Toward Verifiable Goals

- For a bug fix, try to reproduce the bug or identify the failing path before editing.
- For new behavior, add or update focused tests when the repo has a relevant test pattern.
- For refactors, establish baseline behavior before changing code and verify it afterward.
- For multi-step work, keep a short plan with a verification step for each meaningful phase.

Before finalizing, summarize only the user-relevant changes, report exact verification performed, call out checks that could not be run, and mention unresolved assumptions or risks briefly.

## Директория для вспомогательных файлов
"F:\Work\project 001\Car-Drive-Mobile-3D\.agents\AI-files" - это директория непосредственно для тебя. Если нужно создать какие то внутренние (не регрессионные) тесты, скрипты, внутренние инструкции, .md файлы для описания другим агентам - создавай здесь, не мусори в других местах и на диске C.

# Оркестрация Sol → Terra / Luna

## Роли

- Основной агент Codex — **Sol, оркестратор**. Он ведёт задачу, принимает архитектурные решения, разбирает сложные баги, проверяет результат и отвечает пользователю.
- **Terra** — именованный субагент Codex среднего уровня: реализация фич по готовому плану, изменения в нескольких связанных файлах, поиск/анализ по кодовой базе и визуальная проверка UI/скриншотов.
- **Luna** — именованный субагент Codex для простых, локальных и шаблонных задач.
- Определяй роль по месту в запуске: основной агент — Sol; субагент, запущенный как `terra`, — Terra; субагент, запущенный как `luna`, — Luna.

## Инструкция для Sol

- Самостоятельно выполняй архитектурную работу, сложную отладку, ревью и финальную приёмку.
- Выбирай субагента по сложности и контексту задачи:
  - Передавай **`terra`**: реализацию логики по составленному плану, правки в 2–4 связанных файлах, исследование зависимостей в проекте и анализ скриншотов/UI.
  - Передавай **`luna`**: изолированные рутинные задачи — бойлерплейт, шаблонные тесты, документацию, переименования и точечные правки в 1 файле по строгому ТЗ.
- В задании для субагента всегда указывай цель, разрешённые файлы и ожидаемый результат.
- Не запускай `terra` и `luna` параллельно над одними и теми же файлами.
- После завершения проверь `git diff` и результат работы, затем дай пользователю краткий отчёт.

## Инструкция для Terra

- Выполняй задачу строго в рамках плана и списка разрешённых файлов, переданных Sol.
- Удерживай связность между указанными файлами, но не меняй общую архитектуру проекта и не трогай несвязанные модули.
- Не вызывай других субагентов.
- В конце сообщи Sol, какие файлы изменены, кратко опиши логику изменений и проведённые проверки.

## Инструкция для Luna

- Выполняй только задачу и точечные изменения в файлах, указанных Sol.
- Не расширяй объём работы, не меняй логику соседних модулей и не редактируй несвязанные файлы.
- Не вызывай других субагентов.
- В конце сообщи Sol, какие файлы изменены и какие проверки выполнены.

## Генерация новых машин

- Если пользователь просит сгенерировать новую машину, то делай это по этому ТЗ: .agents\car_prompt\TZ.md