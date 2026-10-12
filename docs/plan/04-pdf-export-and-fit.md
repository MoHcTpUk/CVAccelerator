# Часть 4/8 — LaTeX → PDF: Tectonic и fit-to-one-page

> ТЗ для агента-исполнителя. Выполняй только эту часть.

## 0. Перед началом

1. Прочитай `docs/architecture.md` (§4, §7 «LaTeX → PDF», §8 «Обработка ошибок») и `docs/plan/PROGRESS.md`
   (записи частей 2–3: итоговые `LayoutOptions`, `LatexDocument`, имена).
2. Проверь предусловия: `dotnet test backend/CvAccelerator.slnx` зелёный; `tectonic --version`;
   `ls templates/latex/default` (есть `resume.cls`, `cv.tex.scriban`); есть `scripts/check-pdf.cs`.
3. Общие правила:
   - Если код предыдущих частей расходится с описанием здесь — важнее код; зафиксируй расхождение в PROGRESS.md.
   - Не реализуй функциональность других частей. Код и логи — на английском, сообщения об ошибках — на русском.
   - Внешние процессы — только через `IProcessRunner`, аргументы списком. Никаких абсолютных путей в коде.
   - Повторов нет: ошибка компиляции сразу прерывает шаг. Попытки fit — не повторы: каждая компилирует новый вариант вёрстки.
   - Не делай `git commit`/`push`, если об этом явно не попросили.

## 1. Контекст

Пайплайн: `adapt` → `render-latex` (готово) → **`export-pdf` (эта часть)**. Шаг компилирует `LatexDocument` Tectonic'ом
и гарантирует одну страницу A4. Если страниц больше, шаг уплотняет вёрстку, перерендеривает LaTeX через `ILatexRenderer`
(абстракция в Core) и компилирует снова. Подсистема Export.Pdf зависит только от Core.

После этой части базовое CV превращается в PDF без LLM — это первая проверка ядра продукта.

## 2. Результат

- `CvAccelerator.Export.Pdf`: компилятор, разбор лога, инспектор PDF, стратегии и fit, шаг `export-pdf`, health check.
- Интеграционные тесты с реальным Tectonic: базовое CV → 1 страница A4 с корректно извлекаемым текстом.

## 3. Опции (секция `Latex`, свои классы в Export.Pdf)

```jsonc
"Latex": {
  "TemplatesRoot": "templates/latex", "Template": "default",          // уже есть (часть 3)
  "Tectonic": { "ExecutablePath": "tectonic", "CacheDirectory": "", "OnlyCached": false, "CompileTimeout": "00:02:00" },
  "Fit": { "MaxAttempts": 10 }
}
```

`TectonicOptions` ← `Latex:Tectonic`, `FitOptions` ← `Latex:Fit`. Export.Pdf не ссылается на Rendering.Latex,
поэтому классы опций свои.

## 4. Компилятор

```csharp
public interface ILatexCompiler
{
    Task<byte[]> CompileAsync(LatexDocument document, DirectoryInfo outputDirectory, CancellationToken ct);
}
```

`TectonicCompiler`:
- Папка компиляции — переданный `outputDirectory` (шаг передаёт `<WorkDir>/latex`). Туда копируются ассеты шаблона
  (всё из `document.AssetsDirectory`, кроме `*.scriban` и `*.md`) и пишется `cv.tex` (UTF-8 без BOM).
- Запуск: `tectonic -X compile cv.tex --outdir <dir> --keep-logs --untrusted` (+ `--only-cached`, если `OnlyCached`),
  `WorkingDirectory = <dir>`, таймаут `CompileTimeout`. Если `CacheDirectory` не пуст — передай
  `TECTONIC_CACHE_DIR=<resolved path>` (переменная проверена на 0.17). `--untrusted` отключает небезопасные
  возможности: часть содержимого приходит от LLM.
- Код 0 → прочитать `cv.pdf`. Иначе → `LatexCompilationException`.
- `ProcessStartException` → `LatexCompilationException("Tectonic не найден: '<path>'. Проверьте Latex:Tectonic:ExecutablePath.")`.
- `ProcessTimeoutException` → `LatexCompilationException("Компиляция LaTeX не уложилась в <t> с")`.

`LatexCompilationException : PipelineException` (step `export-pdf`). Выдержку из лога строит `TectonicLogParser`:
- В `cv.log` найти первую строку, начинающуюся с `! `, и следующую за ней строку `l.<номер> …`.
  Message: `Ошибка компиляции LaTeX: <текст после "! "> (строка <номер>)`.
- Если лога нет — первые строки stderr, начинающиеся с `error:`.
- Details: выдержка лога (±5 строк вокруг ошибки) + последние 30 строк stderr + соответствующие строки `cv.tex`.
- Подсказка про сеть: stderr содержит `couldn't get it from the internet` или `relay.fullyjustified.net` →
  Message «Tectonic не смог скачать пакеты LaTeX (нет сети?). Прогрейте кэш или включите Latex:Tectonic:OnlyCached
  с заранее прогретым кэшем.» Реальная формулировка ошибки 0.17: `this bundle isn't cached, and we couldn't get it from the internet`.

## 5. Инспектор PDF

`PdfInspector` на PdfPig (NuGet-пакет **`PdfPig`** 0.1.16; пакет `UglyToad.PdfPig` — не тот): `GetPageCount(byte[])`,
`IsA4(byte[])` (595×842 ± 1 pt по первой странице). Добавь `PdfPig` в `Directory.Packages.props`.

## 6. Fit-to-one-page

```csharp
public interface IFitStrategy
{
    string Name { get; }
    int Order { get; }                                 // по возрастанию «агрессивности»
    LayoutOptions? Next(LayoutOptions current);        // следующий, более плотный вариант; null — стратегия исчерпана
}
```

Стратегии применяются по порядку; каждая следующая начинает от результата предыдущей.
Значения ниже — рекомендуемые, их можно подстроить по реальным прогонам:

| Order | Стратегия | Шаги | Нижняя граница читаемости |
|-------|-----------|------|---------------------------|
| 1 | `CompactSpacingStrategy` | (a) section/sectionLine/name skip → 4pt, ParSkipRatio → 0.35; (b) section skip → 2pt, sectionLine → 3pt, ParSkipRatio → 0.2, BulletSep → −4pt | skip ≥ 2pt, ParSkipRatio ≥ 0.2, BulletSep ≥ −4pt |
| 2 | `ShrinkMarginsStrategy` | MarginIn 0.4 → 0.35 → 0.3 | ≥ 0.3in (≈ 7.6 мм) |
| 3 | `ShrinkFontStrategy` | FontSizePt 11 → 10.5 → 10; на 10pt LineSpacing → 1.2 | шрифт ≥ 10pt, LineSpacing ≥ 1.15 |

`OnePageFitter.FitAsync(CvDocument cv, LatexDocument initial, DirectoryInfo dir, IProgress<StepProgress> progress, CancellationToken ct) → FitResult(byte[] Pdf, LayoutOptions Layout, int Attempts)`:
1. Скомпилировать `initial`. Если 1 страница — готово.
2. Иначе для каждой стратегии по `Order`, пока `Next(current) != null`: `current = next` → `renderer.Render(cv, current)` →
   компиляция → если 1 страница, готово. Каждая попытка пишет прогресс `StepState.Running` с сообщением вида
   «Подгонка под одну страницу: попытка 3 — 2 стр.; шрифт 10.5pt, поля 0.35in».
3. Жёсткий лимит — `FitOptions.MaxAttempts` компиляций.
4. Стратегии исчерпаны или лимит достигнут → `OnePageFitException : PipelineException` (step `export-pdf`):
   «CV не помещается на одну страницу даже при минимальных параметрах вёрстки (страниц: N). Сократите содержимое.»
   Details — параметры последней попытки и число страниц на каждой попытке.
5. `LatexCompilationException` на любой попытке пробрасывается сразу, без следующих попыток.

## 7. Шаг и инфраструктура

- `ExportPdfStep : IPipelineStep`: `Name = "export-pdf"`, `Reads = [AdaptedCv, Latex]`, `Writes = [Pdf]`;
  `dir = <WorkDir>/latex`; пишет `FitResult.Pdf`. Лог: попытки, итоговая вёрстка, размер PDF.
- `TectonicHealthCheck : IHealthCheck` (пакет `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions`):
  `tectonic --version` с таймаутом 10 с → Healthy (в описании — версия) или Unhealthy (путь и причина).
  Регистрирует его часть 6.
- Желательно: `TectonicWarmupService` (hosted, флаг `Latex:Tectonic:WarmUpOnStartup`, по умолчанию `true`) —
  в фоне компилирует маленький документ шаблона, чтобы прогреть кэш пакетов; при ошибке — warning в лог.
- `services.AddPdfExport(IConfiguration)`: опции, `ILatexCompiler`, `PdfInspector`, три стратегии
  (`IEnumerable<IFitStrategy>`), `OnePageFitter`, шаг как `IPipelineStep`, health check как сервис. Добавь вызов в `Program.cs`.

## 8. Тесты (`CvAccelerator.Export.Pdf.Tests`)

**Unit** — без Tectonic. N-страничные PDF генерируй через `UglyToad.PdfPig.Writer.PdfDocumentBuilder`
(`AddPage(PageSize.A4)`), фейковый компилятор отдаёт заранее заданную последовательность.
- Стратегии: последовательности монотонны, не выходят за нижние границы, `Next` в конце возвращает `null`.
- Fitter: 1 страница сразу → одна компиляция; 2 → 1 на третьей попытке → ровно 3 компиляции, переданные в рендер
  layout'ы соответствуют стратегиям; всегда 2 страницы → `OnePageFitException` с историей попыток;
  `LatexCompilationException` на второй попытке → пробрасывается, третьей нет; соблюдается `MaxAttempts`.
- `TectonicLogParser`: реальные фрагменты логов (`Undefined control sequence`, `Missing $ inserted`, отсутствующий
  файл); stderr без лога; сетевая ошибка.

**Интеграционные** — реальный Tectonic; если `tectonic` не найден, `Assert.Skip`. Шаблоны и `samples/` — через
Content в output тестового проекта. PDF сохраняй в `TestResults/` для ручного просмотра.
- Базовое CV (`render-latex` + `export-pdf` через реальные сервисы) → 1 страница, A4. Текст (`ContentOrderTextExtractor`,
  пробелы схлопнуты) содержит имя, заголовки `SUMMARY`/`SKILLS`/`EXPERIENCE`/`EDUCATION`, каждое ключевое слово
  `skills[].keywords`, каждую должность. Метаданные: Title, Author, Keywords.
- «Длинное» CV (highlights каждого места работы ×3) → 1 страница после уплотнения, `FitResult.Attempts > 1`.
- «Огромное» CV (×10) → `OnePageFitException`.
- «Отравленное» CV (во всех строках `\ { } & % $ # _ ~ ^`, `--`, переводы строк) компилируется без ошибок —
  сквозная проверка экранирования.
- Профиль с URL `https://example.com/a_b/c~d?x=1&y=2#frag` → URI ссылки в PDF совпадает (аннотации через PdfPig).
- Намеренно сломанный LaTeX (`\undefinedmacro` в `Source`) → `LatexCompilationException`, в Message есть
  `Undefined control sequence` и номер строки.

## 9. Ручная проверка

1. Открой `TestResults/…/base-cv.pdf` и сравни с эталоном (`cv_template/resume_faangpath.tex`, скомпилированным
   Tectonic): допустимы только намеренные отличия из части 3.
2. `dotnet run scripts/check-pdf.cs -- <base-cv.pdf> --expect-pages 1 --expect-a4` → код 0.
3. Для «длинного» CV — прочитать итоговую вёрстку в логе теста и убедиться, что PDF читабелен.

## 10. Вне объёма

LLM и Orca, HTTP API, очередь задач, frontend. Сокращение содержимого CV ради одной страницы — не делаем
(только вёрстка, см. «Повторов нет»).

## 11. Критерии приёмки

- `dotnet build` — 0 warnings; `dotnet test` — зелёный (интеграционные тесты на этой машине выполняются, не пропускаются).
- Ручная проверка §9 пройдена.

## 12. Завершение

Запись в `docs/plan/PROGRESS.md`: итоговые стратегии и границы, тайминги компиляции (холодный и прогретый кэш),
сколько попыток понадобилось «длинному» CV, отклонения от плана.
