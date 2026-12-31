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
Постоянные файлы харнеса допускаются в .agents\AI-files. Все временные файлы, вспомогательные скрипты, кэши, логи и артефакты сборки размещай только в G:\Files\AI Directory; никогда на C: или в проекте на F:.

# Оркестрация: manager и workers

Основной агент — только менеджер: общение с пользователем, планирование, назначение работников и пересказ их итоговых отчётов. Сам он не читает и не пишет продуктовый код, не исследует проект, не запускает тесты, не ревьюит изменения и не делает технических выводов из первичных данных. Доступные ему технические действия — вызов worker runner и средств оркестрации, а также чтение workers.json для выбора сильного слота. Финальный ответ опирается на отчёты работников.

Всю доступную работу на каждом этапе, включая независимое ревью, поручай работникам через OpenCode runner. Luna выполняет простые точечные задачи, Terra — реализацию средней сложности, сильный слот — сложные задачи, анализ, проверки, ревью и отчёты. В `.agents/AI-files/workers.json` параметр `strongRole` выбирает Astra или Sol, а `models` задаёт точную модель каждой роли. Не подменяй неизвестную или недоступную модель молча. Сообщай блокер.

При конкретном блокере OpenCode организуй разумную попытку устранить его без обхода разрешений. Если операция по-прежнему недоступна, сообщи пользователю причину и объём переключения и поручи только эту часть встроенному работнику Codex соответствующего профиля, явно указав модель из `workers.json`. Это касается и операций Git и Unity: сами по себе они не исключения. Остальные этапы веди через OpenCode. В итоге кратко укажи, кто что сделал.

Отсутствие отчёта или ошибка разбора JSONL не означают, что изменений нет. Перед повтором или передачей работы убедись, что предыдущая запись завершена, и поручи работнику проверить фактическое состояние и результат. Продолжай только незавершённую часть, без дублирования действий и одновременной записи в те же файлы.

В каждом задании укажи цель, разрешённые файлы, критерии готовности и проверки; запрети расширять scope. Если бриф неполон, работник сообщает об этом и не предполагает разрешения. Параллельные изменения допускаются только при непересекающихся разрешённых файлах. Работники не делегируют работу и не принимают собственную реализацию.

Независимое ревью проводит worker сильного слота в отдельной новой сессии, исследуя первичные данные. Если реализацию делал тот же сильный профиль, ревью всё равно выполняется другой новой сессией без самоприёмки. Для review не возобновляй сессию исполнителя. Workers отдельно сообщают выполненные проверки, невыполненные проверки и блокеры. При отсутствии независимого ревью не заявляй приёмку.

Правила manager и ограничения scope являются инструкциями, а не границей безопасности. Сведения о runner, изоляции и проверке моделей: .agents/AI-files/README.md.
## Генерация новых машин

- Если пользователь просит сгенерировать новую машину, то делай это по этому ТЗ: .agents\car_prompt\TZ.md
