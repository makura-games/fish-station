# Repository Agent Instructions

Always-on rules for `sunrise-station`. Subsystem skills live in `.agents/skills/<skill-name>/SKILL.md` (bridges in `.claude/skills`, `.cursor/skills`, `.github/skills`; policy in `.agents/skills/AUTHORING_POLICY.md`).

## Skills & Working Notes

- **Progressive Disclosure**: Load only skills from `.agents/skills` whose `description` matches the touched subsystem or task. Include needed skills in plans.
- For large research or multi-step edits, keep a temporary notes file and delete it before finishing.

## Sunrise Fork & Upstream Markers

- Active fork prefix: `Sunrise`, fork folder: `_Sunrise`, new fork prototype ID prefix: `Sunrise*`.
- Keep only minimal hooks with `Sunrise edit` / `Sunrise added` markers in vanilla files; place new features in `_Sunrise` (preserve local structure in `_Starlight`, `_RMC14`, `_Fish`, `_Afterlight`, `_FarHorizons`).
- Read `ss14-upstream-maintenance` before editing vanilla/inherited files or adding fork content.

## C# Invariants & Documentation

- Interactions must follow `OnEvent -> TryDo -> CanDo -> Do` (`CanDo` must not mutate component state).
- Declare `EntityQuery<T>` via `[Dependency]` only in `EntitySystem` / `GameRuleSystem` (never in commands, HTN operators, UI, overlays, or helpers), and do not mix it with `EntityQueryEnumerator`.
- Read `ss14-ecs-systems` when writing or modifying C# systems or components.
- Write comments, XML docs, and marker reason phrases in `_Sunrise` and `Sunrise edit`/`added` blocks in Russian; keep upstream comments, logs, identifiers, APIs, loc-keys, and canonical markers in English; use `"спонсор"` (not `donor`/`donator`) for `Sponsor*`.
- Read `ss14-documentation-writing` when documenting C#, SWSL, YAML, or FTL.

## Rider MCP

- When Rider MCP is available, prefer it over shell/grep for navigation, reading, inspections (`get_file_problems`), and refactoring; never use its terminal, run-config, or project-module/dependency tools.

## Verification

- Verify changed areas at the end (run at most 1–2 tests at a time, and stop any launched processes).
- Read `.agents/TESTING.md` before running build, lint, client, test, or publish commands.

## Fish Station (переопределение правил форка)

- Активный форк этого репозитория (`fish-station`): префикс `Fish`, папка форка `_Fish`, префикс новых ID прототипов `Fish*` (имеет приоритет над правилами `Sunrise` выше при разработке новых фич и правок форка).
- Новые фичи размещать в `_Fish`; в ванильных и апстрим-файлах оставлять только минимальные правки с Fish-маркерами.

## Строгие правила Fish-комментариев

Существует ровно 2 типа Fish-комментариев:
1. Для отдельных строк: `// Fish-edit` (или `# Fish-edit`)
2. Для блоков: обёртка `// Fish-start` и `// Fish-end` (или `# Fish-start` и `# Fish-end`)

Запрещены любые другие вариации (например, `FIsh edit`, `Fish add`, `Fish edit start`, `Fish-Edit start`, `Fish added` и т.д.). Пояснение пишется через двоеточие или дефис после маркера на русском языке.

## Правило именования прототипов Fish

- Все новые прототипы Fish должны иметь суффикс `Fish` (`suffix: Fish` или локализованный `.suffix = Fish`) и называться начиная с префикса `Fish` в идентификаторе (`id: Fish...`, например `FishClothingOuterArmorSpecOps`, `FishClothingOuterHardsuitCentcomBlack`).
