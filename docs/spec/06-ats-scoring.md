# 06. ATS score

Детерминированная оценка совпадения CV с вакансией по формуле **Resume Matcher v1.4.0** (Apache-2.0;
`apps/backend/app/services/ats.py` и функции ключевых слов `services/refiner.py`). Без LLM, дёшево. Score
**необязателен**: любая ошибка (кроме отмены задачи) даёт `null`, задача продолжается.

Текущая реализация: `backend/src/CvAccelerator.Scoring/`; эталоны совместимости —
`backend/tests/CvAccelerator.Scoring.Tests/Golden/` (`cases.json`, `expected.json`, `generate.py` считает их
настоящим кодом upstream). **Эталоны переносятся в новую систему как приёмочные тесты.**

---

<a id="F74"></a>
## F74. Контракт оценки и когда она считается

**Вход.** Базовое CV, оцениваемое CV, `JobKeywords?` ([F35](03-adaptation.md#F35)).
**Выход.** `AtsScoreResult?`:
```
{ overall, baseOverall,                      // 0–100, 1 знак
  subScores: { keywordMatch, skillsCoverage, titleMatch?, sectionCompleteness, dateConsistency? },
  missingKeywords[],                         // нет ни в CV, ни в базовом CV (≤ 10, порядок вакансии)
  injectableKeywords[] }                     // нет в CV, но есть в базовом CV (≤ 10)
```
`keywords == null` → `null`. Исключение при расчёте → warning «ATS score not calculated…», `null`.
Лог: «ATS score: base CV X, final CV Y».

**Где считается:**
1. Шаг `review` — до паузы (и без паузы, если ревью выключено) ([F36](03-adaptation.md#F36)).
2. Процессор при возобновлении после approve — по подтверждённому CV ([F25](02-pipeline-jobs.md#F25)).
3. Процессор после доработки агентом — по новому предложенному CV.
Во 2–3 используются ключевые слова, сохранённые в снимке на паузе (новый вызов LLM не делается).

**Выбор навыков.** Если пользователь выбрал навыки вакансии ([F37a](03-adaptation.md#F37a)), во всех трёх местах
score считается по `JobKeywords.Restrict(selection)`: в каждом из трёх списков остаются только отмеченные термины,
`role` сохраняется. Неотмеченный или исключённый навык не влияет на score и не попадает в `missingKeywords`/`injectableKeywords`.
Без выбора — все извлечённые термины, как раньше.

**Куда попадает:** `JobDto.atsScore`, `ApplicationDto.atsScore`, колонки `applications.ats_score`, `ats_score_base`,
`ats_details` (JSON всего результата), CSV-экспорт, UI ([F128](09-frontend.md#F128)).

**Ограничения (продуктовые):** это дословное совпадение со словами вакансии, а не балл конкретной ATS и не проверка
правдивости; `meta` не учитывается; при разных языках вакансии и CV совпадение низкое.

---

<a id="F75"></a>
## F75. Проекция CV для оценки (`ScoringResume`)

Только видимый в PDF текст, даты — в том же формате, что в PDF ([F64](05-rendering-pdf.md#F64)); `meta` **исключён**
(иначе `atsKeywords` раздули бы совпадение).

| Поле | Из CV |
|---|---|
| `Name`, `Title`, `Email`, `Phone`, `Summary` | `basics.name`, `basics.label`, `email`, `phone`, `summary` |
| `Location` | `city, region` (непустые через `", "`) |
| `WorkExperience[]` | `{Title=position, Company=name, Location, Years=Format(start,end), Description=[description ?? summary, ...highlights] (непустые)}` |
| `Education[]` | `{Institution, Degree="studyType area", Years, Description=null}` |
| `Projects[]` | `{Name, Role=roles через ", ", Years, Description=[description, ...highlights]}` |
| `TechnicalSkills[]` | для каждого навыка — его `keywords`, а если их нет — `name`; пустые отброшены |
| `Languages[]`, `Certifications[]`, `Awards[]` | `language`, `certificates.name`, `awards.title` |

---

<a id="F76"></a>
## F76. Совпадение ключевых слов и анализ пробелов

- **Термины вакансии** = `required_skills ++ preferred_skills ++ keywords`, уникальные (ordinal).
- **Текст «refiner»** (для keyword match): summary; работы (title, company, description); образование (degree,
  institution, description); проекты (name, role, description); навыки, сертификаты, языки, награды; пустые отброшены;
  нижний регистр. **Без контактов и дат.**
- **Совпадение термина (refiner):** термин обрезан и в нижнем регистре; если содержит CJK-символ (Han, Kana, Hangul) —
  подстрока; иначе regex «целое слово»: слева не `\w` или CJK-символ, справа не `\w` или CJK-символ. Реализация —
  `Core/Scoring/TermMatcher.Contains`; ею же пользуется проверка выбора навыков ([F37a](03-adaptation.md#F37a)).
- `keywordMatch = 100 × найдено / всего` (0, если терминов нет), clamp [0, 100].
- **Пробелы:** для каждого термина, отсутствующего в CV: есть в базовом → `injectable`, нет → `missing`. Оба списка
  сортируются в порядке появления в вакансии (затем по алфавиту), берутся первые 10.

---

<a id="F77"></a>
## F77. Остальные компоненты

- **`skillsCoverage`** (20%): навыки = required ++ preferred; нет → 0. Совпадение: точное (без регистра) с одним из
  `TechnicalSkills` **или** целое слово (`ats.py`: `(?<!\w)term(?!\w)`) во «всём тексте» (все строки CV, включая
  контакты, даты, языки). `min(100, 100 × совпало / всего)`.
- **`titleMatch`** (15%): `role` пуст → `null` (компонент не оценивается). Целое слово в `Title` → 100; в `Summary`
  → 75; иначе пересечение токенов (`[^\W_]+`, нижний регистр, без стоп-слов `a an and the of for in to at &`) роли и
  `Title`: `round1(доля × 50)`; токенов роли нет → 0.
- **`sectionCompleteness`** (15%): разделы = [summary непуст, есть опыт, есть образование, есть навыки];
  контакт = email или телефон. Если найден ≥ 1 раздел: `(разделы + контакт) × 100 / 5`. Иначе (неструктурированные
  данные) — по заголовкам во всём тексте (`summary|objective|profile|about`, `experience|work history|employment`,
  `education|academic|degree`, `skills|technologies|competencies|technical`): с контактом `(найдено+1)×100/5`, без —
  `найдено×100/4`.
- **`dateConsistency`** (10%): все `Years` опыта, образования, проектов; каждое совпадение regex-а относится к одному
  стилю: `iso` (`yyyy-M`/`yyyy/M`), `numeric` (`M/yyyy`, `M.yyyy`, `M-yyyy`), `name_year` (англ. месяц [.,] год),
  `name_short_year` (месяц `'yy`), `year` (19xx/20xx). Всего совпадений < 2 → `null`; иначе
  `100 × max(частота стиля) / всего`. Только английские месяцы распознаются.

---

<a id="F78"></a>
## F78. Итоговый балл и округление

- Веса: keyword 0.40, skills 0.20, title 0.15, sections 0.15, dates 0.10.
- Компоненты со значением `null` исключаются, их вес **перераспределяется** (делим на сумму весов оценённых).
- `overall = Σ(value × weight) / Σweight` (0, если весов нет).
- Округление до 1 знака **банковское** (half-to-even) — для `overall` и всех подоценок.
- `baseOverall` = тот же расчёт для базового CV (базовое CV в роли и оцениваемого, и «master»).

---

<a id="F79"></a>
## F79. Совместимость с эталонами

Для каждого случая из `Golden/cases.json` результат должен совпасть с `Golden/expected.json` (сгенерирован
upstream-кодом Resume Matcher). При обновлении формулы — сверить с upstream `ats.py` и пересобрать эталоны
`generate.py`. Тест-проект: `backend/tests/CvAccelerator.Scoring.Tests/AtsScoreTests.cs`.
