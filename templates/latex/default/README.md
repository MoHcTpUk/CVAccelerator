# LaTeX-шаблон `default`

Шаблон CV на основе `cv_template/resume_faangpath.tex` + `resume.cls` (держи их в синхроне: команды класса одинаковые). Рендерится `ScribanLatexRenderer`
(`CvAccelerator.Rendering.Latex`), компилируется XeTeX (Tectonic).

| Файл | Назначение |
|------|------------|
| `cv.tex.scriban` | Шаблон Scriban → `cv.tex` |
| `resume.cls` | Класс документа (копируется рядом с `cv.tex` при компиляции) |
| `README.md` | Этот файл (при компиляции не копируется, как и `*.scriban`) |

## Главное правило: данные уже экранированы

Все значения модели — **готовый LaTeX**: `CvTemplateModelBuilder` экранирует каждую строку CV через
`LatexEscaper`, а LaTeX-фрагменты (`\href{…}{…}`, разделители ` \\ `, `--` в датах) собирает сам из
экранированных частей. В шаблоне:

- **не экранируй** значения повторно (фильтров экранирования нет и не нужно);
- **не собирай LaTeX из сырых данных** — если нужен новый фрагмент, добавь его в построитель модели.

## Переменные модели

Имена — snake_case. Все строки уже экранированы; пустое значение — `""`, пустой список — `[]`.

| Переменная | Содержимое |
|------------|-----------|
| `layout.font_size`, `layout.baseline_skip` | числа без единиц (pt) для `\setresumefontsize`: `11`, `13.64` |
| `layout.margin` | `0.4in` |
| `layout.name_skip`, `address_skip`, `section_skip`, `section_line_skip`, `par_skip`, `bullet_sep`, `job_skip` | длины с единицами: `6pt`, `3pt`, `6pt`, `6pt`, `6.82pt`, `-3pt`, `0pt`; при `flush_bottom` section, section_line, par skip и bullet_sep — с растяжимостью: `6pt plus 3pt`, `6.82pt plus 2.05pt`, `-3pt plus 1pt` |
| `layout.flush_bottom` | `true` — вывести `\flushbottom` и `\AtEndDocument{\vspace{0pt plus -1fil}}`, `false` — `\raggedbottom` |
| `pdf.title`, `pdf.author`, `pdf.subject`, `pdf.keywords` | метаданные PDF для `\hypersetup` |
| `name` | имя |
| `address_lines[]` | до 3 строк для `\address{…}`; строка 1 — город, телефон, email; строка 2 — профили и сайт; элементы уже соединены ` \\ ` (класс рисует `|`), ссылки — `\href` |
| `summary` | краткое резюме |
| `skills[]` | `{ name, keywords }`; последняя строка — `Spoken Languages`, если есть языки (не `Languages`: ATS путает с языками программирования) |
| `work[]` | `{ position, company, location, dates, description, highlights[] }` |
| `projects[]` | `{ name, dates, context, link, description, highlights[] }`; `link` — `\href{…}{…}` или `""` |
| `education[]` | `{ title, institution, dates }` |
| `certificates[]` | `{ name, issuer, date }` |
| `awards[]` | `{ title, awarder, date, summary }` |
| `publications[]` | `{ name, publisher, date }` |
| `volunteer[]` | `{ position, organization, dates, summary, highlights[] }` |

Даты уже отформатированы: `2013`, `Mar 2022`, `Mar 2022 -- Present`.

## Длина CV считается по тем же полям

`CvTextLength` (`CvAccelerator.Core.Cv`) считает видимые символы CV для лимита одной страницы
(`Adaptation:Compress:MaxChars`): обходит те же поля, что `CvTemplateModelBuilder`, с теми же подстановками и
разделителями. **Если шаблон начинает выводить новое поле CV (или перестаёт выводить старое), обнови `CvTextLength` и
его тесты** (`CvTextLengthTests`), иначе лимит и счётчик на шаге проверки разойдутся со страницей.

## Команды класса `resume.cls`

- `\setresumefontsize{<pt>}{<baselineskip pt>}` — дробный кегль (`\normalsize`).
- Длины `\resumenameskip`, `\resumeaddressskip`, `\resumesectionskip`, `\resumesectionlineskip`,
  `\resumeparskip`, `\resumebulletsep`, `\resumejobskip` — задаются `\setlength` в преамбуле.
- Вертикальное выравнивание: подгонка под одну страницу включает `LayoutOptions.FlushBottom`, когда натуральная
  вёрстка уже заполняет ≥ 95% страницы. Тогда модель отдаёт длины с `plus`, шаблон ставит `\flushbottom`, и TeX
  дотягивает последнюю строку до нижнего поля. `\vspace{0pt plus -1fil}` в конце документа гасит `\vfil` финального
  `\clearpage`, иначе последняя (единственная) страница не выравнивается. Без `FlushBottom` длины жёсткие: растяжимость
  даже при `\raggedbottom` сдвигает разрывы страниц раньше. Не добавляй `\vfill` между разделами — это сломает растяжку.
- `\name{…}`, `\address{…}` (до трёх, выводятся по порядку), окружение `rSection{Заголовок}`,
  `\rSkill{категория}{список}`, `\rJob{должность}{даты}{компания}{место}{описание}`,
  `\rEntry{заголовок}{организация}{даты}`, окружение `rBullets`. В `\rJob` и `\rEntry` любой аргумент может быть пустым.

## Правила ATS

Шаблон рассчитан на то, что ATS извлекает текст из PDF. Не ломай эти свойства:

- одна колонка, без таблиц, картинок, иконок и колонтитулов;
- никаких правых колонок через `\hfill`: извлечение текста выносит их в отдельный блок, и ATS теряет связь
  должности с датами. `\rJob` печатает одну строку `Должность | Компания | Место | Даты`, `\rEntry` —
  жирный заголовок и строку `Организация | Даты`;
- разделители — текстовый `|`, а не математические символы (`$\diamond$` извлекается как `⋄`);
- стандартные названия разделов в порядке Summary, Work Experience, Projects, Skills, Education (опыт — выше навыков);
- ссылки чёрные и показывают сам URL (`linkedin.com/in/…`), а не слово «LinkedIn».

## Правила Scriban для LaTeX

- `{{` вплотную к фигурной скобке LaTeX ломает парсер: `\textbf{{{ name }}}` — ошибка разбора.
  Пиши `\textbf{ {{~ name ~}} }` → `\textbf{Oleg}`.
- `~` слева срезает пробелы, но не переводы строк; `~}}` справа срезает пробелы и первый перевод строки.
  Строки, где только инструкция (`for`/`if`/`end`), пиши как `{{~ for x in xs ~}}` — они не оставляют пустых строк.
- Сразу после управляющего слова обрезку не используй: `\item {{ h }}`, а не `\item{{~ h }}` — иначе `\itemText`.
- Внутри аргументов макросов не должно быть пустых строк: это `\par`, а `\name`/`\address` объявлены через
  `\def` и `\par` в аргументе не принимают.
- Пустой список перед окружением проверяй явно: `{{~ if (job.highlights | array.size) > 0 ~}}` —
  `itemize` без `\item` не компилируется.
- Включены `StrictVariables` и строгий доступ к членам: опечатка в имени переменной или поля — ошибка
  рендера (`LatexRenderException`), а не пустое место.

## Как добавить новый шаблон

1. Создай папку рядом с `default` (например, `templates/latex/compact/`) с `cv.tex.scriban` и нужными
   `.cls`/`.sty`/шрифтами. Всё, кроме `*.scriban` и `*.md`, копируется рядом с `cv.tex` при компиляции.
2. Используй те же переменные модели и те же правила.
3. Выбери шаблон в конфиге: `"Latex": { "Template": "compact" }`.
