# Часть 3/8 — Шаблон LaTeX и рендеринг JSON → LaTeX

> ТЗ для агента-исполнителя. Выполняй только эту часть.

## 0. Перед началом

1. Прочитай `docs/architecture.md` (§4, §6 «JSON → LaTeX»), `docs/plan/PROGRESS.md` (особенно запись части 2).
2. Изучи эталон: `cv_template/resume.cls` и `cv_template/resume_faangpath.tex`. Эталон не меняй и не удаляй.
3. Проверь предусловия: `dotnet test backend/CvAccelerator.slnx` зелёный; есть `samples/base-cv.json`;
   `tectonic --version` (нужен для ручной проверки).
4. Общие правила:
   - Если код предыдущих частей расходится с описанием здесь — важнее код; зафиксируй расхождение в PROGRESS.md.
   - Не реализуй функциональность других частей. Код и логи — на английском, сообщения об ошибках — на русском.
   - Никаких абсолютных путей в коде; всё, что попадает в LaTeX, — в `CultureInfo.InvariantCulture`.
   - Не делай `git commit`/`push`, если об этом явно не попросили.

## 1. Контекст

Пайплайн: `adapt` (LLM, часть 5) → **`render-latex` (эта часть)** → `export-pdf` (Tectonic, часть 4).
Шаг `render-latex` превращает `CvDocument` (JSON Resume) в исходник LaTeX по эталонному шаблону. Требования:
ATS-дружественность, обязательное экранирование данных и параметры вёрстки, которые потом меняет fit-to-one-page.

## 2. Результат

- `templates/latex/default/` — адаптированный `resume.cls`, `cv.tex.scriban`, `README.md`.
- Шаг `render-latex`, рендерер, экранирование и тесты в `CvAccelerator.Rendering.Latex`.
- `scripts/check-pdf.cs` — утилита проверки PDF.
- Отрендеренный `samples/base-cv.json` компилируется Tectonic в 1 страницу A4 и визуально совпадает с эталоном
  с точностью до намеренных отличий (§9).

## 3. Дополнения в Core (`CvAccelerator.Core.Rendering`)

Эти абстракции нужны и рендеру, и fit-to-one-page из части 4, поэтому живут в Core:

```csharp
public sealed record LayoutOptions
{
    public decimal FontSizePt { get; init; } = 11m;        // fit: 11 → 10.5 → 10
    public decimal LineSpacing { get; init; } = 1.24m;     // baselineskip = FontSizePt × LineSpacing (11pt → 13.64pt ≈ article 11pt)
    public decimal MarginIn { get; init; } = 0.4m;         // эталон: 0.4in со всех сторон
    public decimal NameSkipPt { get; init; } = 6m;         // ≈ \medskip
    public decimal AddressSkipPt { get; init; } = 3m;      // ≈ \smallskip
    public decimal SectionSkipPt { get; init; } = 6m;
    public decimal SectionLineSkipPt { get; init; } = 6m;
    public decimal ParSkipRatio { get; init; } = 0.5m;     // \parskip = ratio × baselineskip (как у пакета parskip)
    public decimal BulletSepPt { get; init; } = -3m;       // \itemsep в rBullets
    public decimal JobSkipPt { get; init; } = 0m;
    public static LayoutOptions Default { get; } = new();
}

public sealed record LatexDocument(string Source, string AssetsDirectory, LayoutOptions Layout);
// AssetsDirectory — абсолютный путь к папке шаблона: компилятор копирует оттуда всё, кроме *.scriban и *.md

public interface ILatexRenderer { LatexDocument Render(CvDocument cv, LayoutOptions layout); }
```

В `ArtifactKeys` добавь `public static readonly ArtifactKey<LatexDocument> Latex = new("latex");`.
Значения по умолчанию в `LayoutOptions` воспроизводят эталон. Если при сверке окажется, что нужны другие числа или
ещё один параметр, — меняй и фиксируй в PROGRESS.md.

## 4. Шаблон `templates/latex/default/`

### 4.1. `resume.cls`

За основу — `cv_template/resume.cls`. Изменения (все проверены компиляцией в Tectonic 0.17 при подготовке плана):

1. **Шрифт через fontspec по имени файла из бандла Tectonic** — детерминированно на любой машине, без системных шрифтов:
   ```latex
   \RequirePackage{fontspec}
   \setmainfont{lmroman10}[Extension=.otf, UprightFont=*-regular, BoldFont=*-bold,
                           ItalicFont=*-italic, BoldItalicFont=*-bolditalic]
   ```
   Latin Modern сохраняет вид эталона; ToUnicode корректен.
2. **Настоящие пробелы в текстовом слое PDF.** Без этого PdfPig извлекает «SeniorSoftwareEngineer»:
   `\XeTeXinterwordspaceshaping=2` и `\frenchspacing`.
3. **Без переносов** (в эталоне есть «gov-ernment» — ATS не найдёт ключевое слово): `\hyphenpenalty=10000`,
   `\exhyphenpenalty=10000`, текст выровнен влево (`\raggedright`).
4. **Дробный кегль**: команда `\setresumefontsize{<pt>}{<baselineskip pt>}`, которая переопределяет `\normalsize`
   через `\@setfontsize` и применяет его. Значение 10.5pt проверено.
5. **Все интервалы задаются из шаблона**: `\nameskip`, `\addressskip`, `\sectionskip`, `\sectionlineskip`,
   `\bulletsep`, `\jobskip`, `\parskip`. Удобно сделать их длинами или командами `\vspace{…}` с числовым значением.
   Проверь, что `\parskip` из шаблона не перетирается пакетом `parskip` (при необходимости задавай его в `\AtBeginDocument`).
6. Сохрани: одна колонка; без таблиц, иконок и графики; `rSection`, `rSkill`, `rJob`, `rBullets`; `hyperref`.
   Метаданные PDF (`pdftitle`, `pdfauthor`, `pdfsubject`, `pdfkeywords`) задаются из шаблона через `\hypersetup`.

### 4.2. `cv.tex.scriban`

Повторяет структуру `resume_faangpath.tex`: преамбула с параметрами вёрстки и `\hypersetup` → `\name` и до трёх
`\address` → секции. Секции и порядок (пустая секция не выводится):
**Summary, Skills, Experience, Projects, Education, Certifications, Awards, Publications, Volunteer Experience.**
Заголовки — именно эти стандартные слова (класс переводит их в верхний регистр). `interests` и `references` не выводятся.

**Правила Scriban для LaTeX (проверено):**
- `{{` вплотную к фигурной скобке LaTeX ломает парсер: `\textbf{{{ name }}}` — ошибка разбора.
  Пиши `\textbf{ {{~ name ~}} }` → получится `\textbf{Oleg}` (`~` срезает пробелы, но не переводы строк).
- Сразу после управляющего слова обрезку не используй: `\item {{ h }}`, а не `\item{{~ h }}` — иначе получится `\itemText`.
- Внутри аргументов макросов не должно быть пустых строк: это `\par`, а `\name`/`\address` объявлены через
  `\def` и `\par` в аргументе не принимают.
- Включи `TemplateContext.StrictVariables = true`: опечатка в имени переменной должна давать ошибку, а не пустое место.

Короткий пример стиля (не полный шаблон):

```latex
\documentclass{resume}
\setresumefontsize{ {{~ layout.font_size ~}} }{ {{~ layout.baseline_skip ~}} }
\usepackage[margin={{ layout.margin }}]{geometry}
\hypersetup{ pdftitle={ {{~ pdf.title ~}} }, pdfauthor={ {{~ pdf.author ~}} }, pdfkeywords={ {{~ pdf.keywords ~}} } }
\name{ {{~ name ~}} }
{{~ for line in address_lines }}
\address{ {{~ line ~}} }
{{~ end }}
\begin{document}
...
\rJob{ {{~ job.position ~}} }{ {{~ job.dates ~}} }{ {{~ job.company ~}} }{ {{~ job.location ~}} }{ {{~ job.description ~}} }
\begin{rBullets}
{{~ for h in job.highlights }}
    \item {{ h }}
{{~ end }}
\end{rBullets}
```

### 4.3. `README.md` шаблона

Список переменных модели, правила Scriban из §4.2, правило «данные уже экранированы — не экранируй и не
собирай LaTeX из сырых данных». Как добавить новый шаблон: папка рядом с `default` + `Latex:Template` в конфиге.

## 5. Экранирование — `LatexEscaper`

Архитектура требует экранировать все значения. Решение плана — **экранирование при построении модели
шаблона**, а не фильтром Scriban: модель содержит только уже экранированные строки и LaTeX-фрагменты,
собранные нашим кодом из экранированных частей. Забыть фильтр в шаблоне невозможно. Отрази это в `architecture.md` §6.

`LatexEscaper.EscapeText(string? value)` — **посимвольно, за один проход** (последовательные `Replace`
дают двойное экранирование `\textbackslash{}` → `\textbackslash\{\}`):

| Вход | Выход |
|------|-------|
| `\` | `\textbackslash{}` |
| `{` `}` | `\{` `\}` |
| `&` `%` `$` `#` `_` | `\&` `\%` `\$` `\#` `\_` |
| `~` / `^` | `\textasciitilde{}` / `\textasciicircum{}` |
| `-`, за которым следует `-` | `-{}` (данные не должны превращаться в лигатуры `--`/`---`) |
| `\r` `\n` `\t` и любые пробельные | один пробел; повторы схлопываются; края обрезаются |
| прочие управляющие символы (Cc) | удаляются |
| остальное (Unicode, `<`, `>`, `\|`, `"`) | без изменений (XeTeX + TU) |

`LatexEscaper.EscapeUrl(string url)` — для первого аргумента `\href` (в том числе внутри `\address{…}`). Проверено:
`\href{https://example.com/a\_b/c\~d?x=1\&y=2\#frag\%20}{…}` даёт URI `https://example.com/a_b/c~d?x=1&y=2#frag%20`.
Правило: `A-Za-z0-9` и `-._/:?=+@!*'(),;` — как есть; `_ ~ & # %` — с обратным слешем; всё остальное
(пробел, `\ { } ^ $ "`, не-ASCII) — percent-encoding UTF-8, где сам `%` пишется как `\%` (пробел → `\%20`).

`LatexEscaper.UrlDisplayText(string url)` — без схемы, `www.` и завершающего `/`, затем `EscapeText`.
Пример: `https://www.linkedin.com/in/x/` → `linkedin.com/in/x`.

## 6. Модель шаблона — `CvTemplateModelBuilder`

`Build(CvDocument cv, LayoutOptions layout) → CvTemplateModel`. В Scriban имена — snake_case (стандартный renamer).

| Переменная | Содержимое |
|------------|-----------|
| `layout.*` | строки с единицами в invariant culture, ≤ 2 знаков после точки, без хвостовых нулей: `font_size` = `11`, `baseline_skip` = `13.64`, `margin` = `0.4in`, `name_skip` = `6pt`, `address_skip`, `section_skip`, `section_line_skip`, `par_skip` (= ratio × baselineskip, в pt), `bullet_sep` = `-3pt`, `job_skip` = `0pt` |
| `pdf.title` | `"{name} - {meta.targetPosition ?? basics.label} CV"`; если нет ни того, ни другого — `"{name} CV"` |
| `pdf.author` / `pdf.subject` | имя / `Curriculum Vitae` |
| `pdf.keywords` | `meta.atsKeywords`, если не пусто; иначе уникальные `skills[].keywords` длиной ≤ 40 символов; максимум 30; через `, ` |
| `name` | `basics.name` |
| `address_lines` | ≤ 3 строк; элементы строки соединены ` \\ ` (класс рисует ⋄). Строка 1: телефон, место (`city, region`, иначе `address`). Строка 2: email, профили (`\href{url}{UrlDisplayText}`; без url — `network: username`), `basics.url`. Пустые элементы и строки пропускаются |
| `summary` | `basics.summary` |
| `skills[]` | `{ name, keywords }` — keywords через `, `; если есть `languages` — в конце строка `Languages: English (B2), Russian (Native)` |
| `work[]` | `{ position, company, location, dates, description, highlights[] }`; `description` = `description ?? summary ?? ""` |
| `projects[]` | `{ name, dates, context (entity или roles через ", "), link (href-фрагмент или ""), description, highlights[] }` |
| `education[]` | `{ title, institution, dates }`; `title` = `"{studyType} in {area}"`, или то, что есть из двух |
| `certificates[]` / `awards[]` / `publications[]` | `{ name, issuer, date }` / `{ title, awarder, date, summary }` / `{ name, publisher, date }` |
| `volunteer[]` | `{ position, organization, dates, summary, highlights[] }` |

**Даты** — `DateRangeFormatter.Format(start, end)`: `yyyy` → `2013`; `yyyy-MM` или `yyyy-MM-dd` → `Mar 2022`
(английские сокращения, `CultureInfo.InvariantCulture`); нет `end` при наличии `start` → `Present`; обе даты →
`{start} -- {end}` (разделитель собирает код, en dash через лигатуру TeX); нераспознанная строка выводится как есть,
экранированной. Единый формат дат — требование ATS.

## 7. Рендерер, шаг, DI

- Пакет `Scriban` 7.5.0 — в `Directory.Packages.props`.
- `LatexOptions` (секция `Latex`): `TemplatesRoot` = `templates/latex` (резолвится `PathResolver` от
  `AppContext.BaseDirectory`), `Template` = `default`.
- Шаблоны попадают в output всех потребителей: в `CvAccelerator.Rendering.Latex.csproj` —
  `<Content Include="..\..\..\templates\latex\**\*" LinkBase="templates\latex" CopyToOutputDirectory="PreserveNewest" />`.
  Проверь, что файлы появились в `bin` Api и тестовых проектов.
- `ScribanLatexRenderer : ILatexRenderer` (singleton): разобранный `Template` кэшируется по имени
  (потокобезопасно); `TemplateContext` со `StrictVariables = true` и `PushCulture(CultureInfo.InvariantCulture)`;
  возвращает `LatexDocument(source, assetsDir, layout)`.
- `LatexRenderException : PipelineException` (step `render-latex`): ошибки разбора или выполнения шаблона,
  отсутствие папки или файла шаблона. Message — по-русски, Details — сообщения Scriban и путь.
- `RenderLatexStep : IPipelineStep`: `Name = "render-latex"`, `Reads = [AdaptedCv]`, `Writes = [Latex]`,
  рендер с `LayoutOptions.Default`.
- `services.AddLatexRendering(IConfiguration)`: опции, рендерер, построитель модели, шаг как `IPipelineStep`.
  Добавь вызов в `Program.cs` Api.

## 8. `scripts/check-pdf.cs`

Файловое приложение .NET 10 (`dotnet run scripts/check-pdf.cs -- <file.pdf> [опции]`) с `#:package PdfPig@0.1.16`
(id пакета именно `PdfPig`). Выводит: число страниц, размер страницы, Title/Author/Keywords, шрифты, текст
через `ContentOrderTextExtractor`. Опции `--expect-pages N`, `--expect-a4` (595×842 ± 1pt),
`--contains "<текст>"` (многократно; сравнение после схлопывания пробелов). Если ожидание не выполнено — код возврата 1.
Утилиту используют части 4 и 8.

## 9. Тесты (`CvAccelerator.Rendering.Latex.Tests`)

- `LatexEscaper.EscapeText`: каждый символ таблицы; строка `50% of $100 & #1_{x}^~\` → точный ожидаемый
  результат; нет двойного экранирования; `--`/`---`; переводы строк и табы; управляющие символы; Unicode
  (`ș`, `é`, `—`) без изменений; `null`/пустая строка → `""`.
- `EscapeUrl` и `UrlDisplayText`: пример из §5; пробел; `{ } \ ^ $`; не-ASCII; display для LinkedIn.
- `DateRangeFormatter`: `2022-03`+null → `Mar 2022 -- Present`; `2013`+`2017`; `2020-09-15`+`2022-02-01`;
  нераспознанная строка; под `CultureInfo.CurrentCulture = ru-RU` месяцы остаются английскими.
- `CvTemplateModelBuilder`: пустые секции отсутствуют; строка Languages; display профиля; правило `title`
  образования; источники `pdf.keywords` и `pdf.title`. **«Отравленное» CV**: в каждом строковом поле
  `\ { } & % $ # _ ~ ^` и перевод строки → каждая строка модели равна `EscapeText(исходное)`.
- `ScribanLatexRenderer`: **golden-тест** — рендер `samples/base-cv.json` сравнивается с
  `Golden/base-cv.tex` (нормализуй переводы строк; при `UPDATE_GOLDEN=1` файл перезаписывается в исходниках);
  под `ru-RU` вывод идентичен; битый шаблон → `LatexRenderException` с текстом ошибки Scriban;
  `AssetsDirectory` содержит `resume.cls`.
- `RenderLatexStep`: читает `AdaptedCv`, пишет `Latex`, имя `render-latex`.
- Вспомогательный тест или скрипт кладёт `cv.tex` и `resume.cls` для `samples/base-cv.json` в `TestResults/base-cv/`
  в корне репозитория (корень — подъёмом до `CvAccelerator.slnx`/`.git`) — для ручной компиляции.

## 10. Ручная проверка (обязательна)

1. `tectonic -X compile TestResults/base-cv/cv.tex` → компилируется без ошибок.
2. `dotnet run scripts/check-pdf.cs -- TestResults/base-cv/cv.pdf --expect-pages 1 --expect-a4
   --contains "Senior Software Engineer" --contains "Kubernetes" --contains "Present"` → код 0, в извлечённом
   тексте нормальные пробелы и нет переносов внутри слов.
3. Скомпилируй эталон (`tectonic -X compile cv_template/resume_faangpath.tex --outdir <tmp>`) и сравни оба PDF
   (их можно открыть Read-инструментом). Допустимы только **намеренные отличия**: шрифт через fontspec,
   выравнивание влево и отсутствие переносов, URL `linkedin.com/in/…` вместо подписи «LinkedIn», «Bachelor's
   degree in Software Engineering», строка Languages после Soft Skills, параметры вёрстки из модели. Остальное
   (секции, порядок, тексты, даты, жирный и курсив) совпадает.

## 11. Вне объёма

Компиляция PDF в коде (`ILatexCompiler`, Tectonic), fit-to-one-page, шаг `export-pdf` — часть 4. LLM, API, frontend.

## 12. Критерии приёмки

- `dotnet build` — 0 warnings; `dotnet test` — зелёный, включая golden-тест.
- Ручная проверка §10 пройдена, результат описан в PROGRESS.md.
- В `bin` Api есть `templates/latex/default/resume.cls` и `cv.tex.scriban`.

## 13. Завершение

Запись в `docs/plan/PROGRESS.md`: итоговые поля `LayoutOptions` и их значения по умолчанию, переменные модели,
намеренные отличия от эталона, результаты ручной проверки, отклонения от плана. Обнови `docs/architecture.md`
§6 (экранирование при построении модели, `LatexDocument`).
