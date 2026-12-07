# 05. Рендер CV в LaTeX и сборка PDF

`adapted-cv` → (шаг `render-latex`) LaTeX по шаблону Scriban → (шаг `export-pdf`) PDF A4 через Tectonic; при
включённом лимите (`AdaptationRequest.OnePage`, по умолчанию) — с подгонкой под одну страницу. Требование продукта: **ATS-дружественный PDF** (извлекаемый текст, одна колонка, стандартные
заголовки, единый формат дат, метаданные).

Текущая реализация: `backend/src/CvAccelerator.Rendering.Latex/`, `backend/src/CvAccelerator.Export.Pdf/`,
шаблон `templates/latex/default/` (`cv.tex.scriban`, `resume.cls`, `README.md` — правила шаблона, **переносятся как есть**).
Эталон пользователя — `cv_template/` (не меняется).

---

<a id="F61"></a>
## F61. Шаг `render-latex`

Reads `adapted-cv`, Writes `latex`. Рендерит CV с `LayoutOptions.Default` ([F67](#F67)).
Результат `LatexDocument(Source = cv.tex, AssetsDirectory = абсолютный путь к папке шаблона, Layout)` — не строка:
компилятору нужны ассеты шаблона, подгонке — текущие параметры вёрстки. Скачиваемый результат шага — `.tex`
([F28](02-pipeline-jobs.md#F28)).

---

<a id="F62"></a>
## F62. Модель шаблона из CV

**Главный инвариант:** все строки модели — **уже экранированный LaTeX** ([F63](#F63)); LaTeX-фрагменты (`\href`,
разделители ` \\ `, `--` в датах) собирает только код из экранированных частей. Шаблон ничего не экранирует и не
собирает LaTeX из сырых данных.

**Поля модели (в шаблоне — snake_case):**
- `layout`: `font_size`, `baseline_skip` (числа без единиц, pt), `margin` (`<n>in`), `name_skip`, `address_skip`,
  `section_skip`, `section_line_skip`, `par_skip`, `bullet_sep`, `job_skip` (`<n>pt`). Числа — InvariantCulture,
  ≤ 2 знаков, округление «от нуля».
- `pdf`: `title` = `"<name> - <role> CV"` (role = `meta.targetPosition` или `basics.label`; пустые части опускаются;
  всё пусто → `"CV"`), `author` = имя, `subject` = `"Curriculum Vitae"`, `keywords` = `meta.atsKeywords` (если есть),
  иначе ключевые слова навыков длиной ≤ 40; уникальные без учёта регистра, ≤ 40, через `", "`.
- `name`, `summary`.
- `address_lines[]` (≤ 3): строка 1 — `[место, телефон, email]`, где место = `city, region`, иначе `address`;
  строка 2 — ссылки: профили (`url` → `\href`, иначе `network: username`) + `basics.url`. Элементы строки
  соединены ` \\ ` (класс рисует `|`), пустые элементы и строки отброшены.
- `skills[]` `{name, keywords}`: keywords = ключевые слова через `", "`, при их отсутствии — `level`; запись без имени
  и ключевых слов отбрасывается. Если есть `languages` → последняя строка **`Spoken Languages`** (не `Languages`:
  ATS путает с языками программирования) со списком `Язык (Fluency)`.
- `work[]` `{position, company, location, dates, description (description ?? summary), highlights[]}` — отбрасываются
  записи без должности/компании/описания и без пунктов.
- `projects[]` `{name, dates, context (entity, иначе roles через ", "), link (\href или ""), description, highlights[]}`.
- `education[]` `{title, institution, dates}`; title = `"<studyType> in <area>"` или то, что есть.
- `certificates[]` `{name, issuer, date}`, `awards[]` `{title, awarder, date, summary}`, `publications[]`
  `{name, publisher, date (releaseDate)}`, `volunteer[]` `{position, organization, dates, summary, highlights[]}`.
- Пустые строки/пункты выбрасываются; пустые разделы не выводятся.

**Источник.** `CvTemplateModelBuilder.cs`, `CvTemplateModel.cs`.

---

<a id="F63"></a>
## F63. Экранирование LaTeX

**Текст (`EscapeText`)** — один проход:
- последовательности пробельных → один пробел (ведущие/хвостовые убраны); управляющие символы удаляются;
- `\` → `\textbackslash{}`; `{ } & % $ # _` → с обратным слэшем; `~` → `\textasciitilde{}`; `^` → `\textasciicircum{}`;
- `-` перед `-` → `-{}` (разрыв лигатуры `--`/`---`);
- прочее (включая кириллицу) — как есть.

**URL для `\href{…}`** (`EscapeUrl`): ASCII-буквы/цифры и `-./:?=+@!*'(),;` — как есть; `_ ~ & # %` — с обратным
слэшем; остальное — percent-encoding UTF-8 байтов в виде `\%XX` (суррогатные пары кодируются целиком).

**Отображаемый текст ссылки** (`UrlDisplayText`): без схемы (`…://`), без `www.`, без хвостового `/`, затем `EscapeText`.
Ссылка: `\href{<escapedUrl>}{<display>}` — в PDF виден сам URL (`linkedin.com/in/…`), а не слово «LinkedIn».

---

<a id="F64"></a>
## F64. Формат дат

- `FormatDate`: пусто → `""`; 4 цифры → год; `yyyy-MM` или `yyyy-MM-dd` → `MMM yyyy` **по-английски** (`Mar 2022`);
  иное → экранированный текст как есть.
- `Format(start, end)`: оба пусты → `""`; только end → end; только start → `"<start> -- Present"`; оба → `"<start> -- <end>"`
  (`--` → en dash в TeX).
Используется и рендером, и scoring ([F75](06-ats-scoring.md#F75)).

---

<a id="F65"></a>
## F65. Рендерер шаблонов (Scriban)

- Папка шаблонов `Latex:TemplatesRoot` (`templates/latex`, относительно папки приложения) + имя `Latex:Template`
  (`default`); файл `cv.tex.scriban`.
- Проверки: имя пустое / с недопустимыми символами / `.`/`..` → «Некорректное имя шаблона LaTeX «<t>».»; нет папки →
  «Папка шаблона LaTeX «<t>» не найдена.»; нет файла → «Файл шаблона LaTeX «<t>» не найден.»; ошибки разбора →
  «Ошибка разбора шаблона LaTeX «<t>».» (Details — сообщения парсера); ошибка выполнения → «Ошибка выполнения шаблона
  LaTeX «<t>»: <msg>». Все — ошибки шага `render-latex`.
- **Строгий режим:** неизвестная переменная или поле — ошибка (не пустое место); InvariantCulture.
- Разобранный шаблон кэшируется на время жизни процесса (изменения файла шаблона требуют перезапуска).

---

<a id="F66"></a>
## F66. Шаблон `default` и требования ATS

**Структура `cv.tex`:** `\documentclass{resume}`, `\setresumefontsize{font}{baseline}`, `geometry` (a4paper, margin),
`\setlength` для 7 длин вёрстки (при `FlushBottom` section/sectionLine/par skip и bulletSep — с `plus`, см. [F67](#F67)),
`\flushbottom` + `\AtEndDocument{\vspace{0pt plus -1fil}}` при `FlushBottom`, иначе `\raggedbottom`, `\hypersetup{pdftitle, pdfauthor, pdfsubject, pdfkeywords}`, `\name{}`,
`\address{}` × N, затем разделы в порядке: **Summary → Work Experience → Projects → Skills → Education →
Certifications → Awards → Publications → Volunteer Experience** (раздел выводится только если непуст).

**Команды класса `resume.cls`:** `\setresumefontsize`, длины `\resumenameskip, \resumeaddressskip, \resumesectionskip,
\resumesectionlineskip, \resumeparskip, \resumebulletsep, \resumejobskip`; `\name`, `\address` (до трёх),
окружение `rSection{Заголовок}`, `\rSkill{категория}{список}`, `\rJob{должность}{даты}{компания}{место}{описание}`
(одна строка `Должность | Компания | Место | Даты`), `\rEntry{заголовок}{организация}{даты}`, окружение `rBullets`.

**Правила ATS (не нарушать):** одна колонка; без таблиц, картинок, иконок, колонтитулов; без правых колонок через
`\hfill`; разделители — текстовый `|`; стандартные заголовки; ссылки чёрные и показывают URL; XeTeX + fontspec со
шрифтом **CMU Serif** (кириллица); настоящие пробелы в текстовом слое (`\XeTeXinterwordspaceshaping=2`); без переносов;
выравнивание влево; метаданные PDF через `hyperref`.

**Правила Scriban для LaTeX:** `{{` вплотную к `{` ломает парсер — писать `\textbf{ {{~ x ~}} }`; строки-инструкции
`{{~ for … ~}}`; не обрезать пробел сразу после управляющего слова (`\item {{ h }}`); без пустых строк внутри
аргументов макросов; перед окружением проверять непустоту списка (`itemize` без `\item` не компилируется).

**Новый шаблон:** папка рядом с `default` с `cv.tex.scriban` и ассетами; всё, кроме `*.scriban` и `*.md`, копируется
рядом с `cv.tex`; выбор — `Latex:Template`.

---

<a id="F67"></a>
## F67. Параметры вёрстки (`LayoutOptions`)

| Параметр | По умолчанию | Смысл |
|---|---|---|
| `FontSizePt` | 11 | кегль (подгонка: 11 → 10.5 → 10) |
| `LineSpacing` | 1.24 | `baselineskip = FontSizePt × LineSpacing` |
| `MarginIn` | 0.4 | поля со всех сторон |
| `NameSkipPt` | 6 | после имени |
| `AddressSkipPt` | 3 | после каждой строки адреса |
| `SectionSkipPt` | 6 | перед разделом |
| `SectionLineSkipPt` | 6 | между заголовком раздела и линией |
| `ParSkipRatio` | 0.5 | `\parskip = ratio × baselineskip` |
| `BulletSepPt` | −3 | `\itemsep` в списках |
| `JobSkipPt` | 0 | после списка пунктов |
| `FlushBottom` | false | вертикальное выравнивание: растяжимые отступы тянутся до нижнего поля |

**Растяжимость.** Только при `FlushBottom` отступы выводятся с `plus`: section и sectionLine skip —
`plus max(50%, 2pt)`, `\parskip` — `plus 0.15 × baselineskip`, `\itemsep` в `rBullets` — `plus 1pt` (плюс собственная
растяжимость списков класса `\parsep`, `\topsep`), и TeX растягивает их так, что базовая линия последней строки ложится
на нижнее поле (`\vspace{0pt plus -1fil}` в конце документа гасит `\vfil` финального `\clearpage`). Без `FlushBottom`
отступы жёсткие и `\raggedbottom`: растяжимость даже при `\raggedbottom` снижает «плохость» коротких страниц и сдвигает
разрывы многостраничного CV раньше.

Значения по умолчанию воспроизводят эталон `cv_template/resume_faangpath.tex`.

---

<a id="F68"></a>
## F68. Шаг `export-pdf` и подгонка под одну страницу

Reads `adapted-cv`, `latex`; Writes `pdf`; компиляция в `<WorkDir>/latex`. Режим задаёт флаг задачи
`Request.OnePage` ([F39a](03-adaptation.md#F39a)).

**Лимит выключен (`OnePage=false`).** Один раз скомпилировать исходный LaTeX со стандартной вёрсткой (без
`OnePageFitter`), посчитать страницы ([F73](#F73)); сообщение шага «Без подгонки под одну страницу: K стр.» и info-лог
(страницы, layout, размер PDF). PDF с любым числом страниц — успех.

**Лимит включён (`OnePage=true`) — алгоритм подгонки:**
1. Скомпилировать исходный LaTeX; посчитать страницы и заполнение ([F73](#F73)). 1 страница → готово (без уточнения
   и без растяжки: вёрстка не становится просторнее стандартной).
2. Иначе пройти стратегии по возрастанию «агрессивности»; каждая — фиксированная последовательность шагов, каждый
   шаг только **уплотняет** (`min` по каждому полю) и пропускается, если ничего не меняет:
   1. `compact-spacing`: (a) section/sectionLine/name skip → 4pt, parSkipRatio → 0.35; (b) section → 2pt,
      sectionLine → 3pt, parSkipRatio → 0.2, bulletSep → −4pt;
   2. `shrink-margins`: поля → 0.35in, затем → 0.3in;
   3. `shrink-font`: кегль → 10.5pt; затем → 10pt и lineSpacing → 1.2.
   На каждом шаге — повторный рендер ([F65](#F65)) с новым layout и компиляция; до первой 1 страницы.
3. Уточнение (`refine`): последняя ступень обычно даёт перебор и пустое место внизу. Бинарный поиск по `t` между
   последней двухстраничной вёрсткой (`t = 0`) и первой одностраничной (`t = 1`): все поля интерполируются линейно и
   округляются (кегль 0.05pt, lineSpacing 0.01, поля 0.01in, отступы 0.1pt, parSkipRatio 0.01). Одностраничный
   вариант с наибольшим заполнением — лучший (страницы немонотонны по вёрстке). Стоп: заполнение лучшего ≥
   `TargetFill`, ширина интервала ≤ 1/16 (не больше 4 компиляций), вёрстка после округления уже проверялась или
   осталась одна компиляция бюджета (её держат под растяжку).
4. Растяжка (`flush-bottom`): если заполнение лучшего в [`TargetFill`, 0.999) и бюджет не исчерпан — компиляция той же
   вёрстки с `FlushBottom` ([F67](#F67)); если вышло больше одной страницы, остаётся вариант без растяжки. При
   заполнении ниже `TargetFill` растяжка не применяется (отступы растянулись бы сверх `plus`).
5. Лимит компиляций `Latex:Fit:MaxAttempts` (12, включая первую; < 1 → ошибка конфигурации): худший случай
   7 (лестница) + 4 (уточнение) + 1 (растяжка). `Latex:Fit:TargetFill` — 0.95, вне (0, 1] → ошибка конфигурации.
   Не достигнута цель за бюджет — возвращается лучший одностраничный вариант, не ошибка.
6. Лестница не нашла одностраничной вёрстки → ошибка шага «CV не помещается на одну страницу даже при минимальных
   параметрах вёрстки (страниц: N). Сократите содержимое.» (Details — последний layout и список попыток
   `N. <strategy|initial>: K pages`).
7. Каждая попытка → сообщение шага «Подгонка под одну страницу: попытка N — K стр.; шрифт Xpt, поля Yin; заполнено Z%»
   (процент округляется вниз) и info-лог. Если вёрстку уплотняли — итоговое сообщение «Подгонка под одну страницу:
   выбрана попытка N — …; заполнено Z%». Итог — лог числа попыток, заполнения, layout, размера PDF.

**Источник.** `ExportPdfStep.cs`, `OnePageFitter.cs`, `FitStrategies.cs`, `LayoutInterpolation.cs`.

---

<a id="F69"></a>
## F69. Компиляция LaTeX (Tectonic)

1. Создать выходную папку; скопировать **все** файлы папки шаблона (рекурсивно), кроме `*.scriban` и `*.md` (нет папки →
   «Папка ресурсов шаблона LaTeX не найдена: <path>»); удалить старые `cv.pdf`, `cv.log`; записать `cv.tex` (UTF-8 без BOM).
2. Запуск: `tectonic -X compile cv.tex --outdir <dir> --keep-logs --untrusted [--only-cached]`, рабочая папка — `<dir>`,
   таймаут `CompileTimeout` (2 мин), env `TECTONIC_CACHE_DIR=<CacheDirectory>` если задан.
3. Ошибки: не стартовал → «Tectonic не найден: '<path>'. Проверьте Latex:Tectonic:ExecutablePath.»; таймаут →
   «Компиляция LaTeX не уложилась в <N> с»; exit ≠ 0 → разбор лога [F70](#F70) (при `OnlyCached` и отсутствии `cv.log`
   сообщение предваряется подсказкой «Кэш пакетов Tectonic пуст или неполон, а загрузка запрещена
   (Latex:Tectonic:OnlyCached): прогрейте кэш — запустите приложение один раз с OnlyCached=false и доступом в сеть.»);
   exit 0 без `cv.pdf` → «Tectonic завершился успешно, но не создал cv.pdf.»
4. Результат — байты PDF.

**Конфиг `Latex:Tectonic`:** `ExecutablePath` (`tectonic`), `CacheDirectory` (`""`), `OnlyCached` (false),
`CompileTimeout` (2 мин), `WarmUpOnStartup` (true). Версия Tectonic — 0.17.

---

<a id="F70"></a>
## F70. Разбор ошибки компиляции

- В `cv.log` найти первую строку `! …`: сообщение «Ошибка компиляции LaTeX: <текст без `!` и хвостовых точек> (строка N)»,
  где N — из ближайшей (≤ 20 строк ниже, до следующей `!`) строки `l.<N>`; Details — ±5 строк лога.
- Нет `!` → первая строка stderr `error: …` («Ошибка компиляции LaTeX: <…>», строка из `<file>.tex:<N>:`), иначе
  «Ошибка компиляции LaTeX: Tectonic завершился с ошибкой.»; Details отмечает «cv.log: not written.» / «no error lines found.».
- В stderr есть маркеры сети (`couldn't get it from the internet`, `relay.fullyjustified.net`) → сообщение
  «Tectonic не смог скачать пакеты LaTeX (нет сети?). Прогрейте кэш или включите Latex:Tectonic:OnlyCached с заранее прогретым кэшем.»
- Details также: последние 30 строк stderr и выдержка `cv.tex` ±2 строки вокруг N (строка ошибки отмечена `>`).

---

<a id="F71"></a>
## F71. Прогрев кэша Tectonic при старте

Если `WarmUpOnStartup`: в фоне отрендерить и скомпилировать маленькое CV (`name: "Warm Up"`, одна работа) во
временной папке, затем удалить её. Первая компиляция на холодном кэше качает ~42 МБ и длится ~2 мин. Ошибки —
warning, на работу не влияют. Лог: «Tectonic package cache warmed up in N ms».

---

<a id="F72"></a>
## F72. Health check `tectonic`

`tectonic --version` (таймаут 10 с): exit 0 → Healthy (вывод версии); иначе Unhealthy «Tectonic '<path>' завершился
с кодом N. <stderr>»; не найден → «Tectonic не найден: '<path>'. Установите Tectonic или проверьте
Latex:Tectonic:ExecutablePath.»; таймаут → «Tectonic '<path>' не ответил за 10 с.»

---

<a id="F73"></a>
## F73. Инспекция PDF

Число страниц; проверка «первая страница — портретный A4 595×842 pt ±1 pt»; заполнение страницы — доля высоты
печатной области (A4 минус поле `MarginIn` сверху и снизу) от верхнего поля до самой нижней базовой линии первой
страницы, в [0, 1], 0 без текста (`IPdfInspector.GetFill`). Библиотека — PdfPig. Та же логика в
утилите `scripts/check-pdf.cs` ([F149](10-configuration-ops.md#F149)).
