# Часть 2/8 — Backend: каркас решения, Core, Infrastructure

> ТЗ для агента-исполнителя. Выполняй только эту часть.

## 0. Перед началом

1. Прочитай `docs/architecture.md` (§3 «Структура», §4 «Пайплайн», §8 «Обработка ошибок», §10 «Docker») и
   `docs/plan/PROGRESS.md`.
2. Проверь окружение: `dotnet --list-sdks` (нужен 10.0.x).
3. Общие правила:
   - Источник истины — `docs/architecture.md` и этот файл. Если существующий код расходится с описанием,
     важнее код: адаптируйся и зафиксируй расхождение в PROGRESS.md.
   - Не реализуй функциональность других частей (раздел «Вне объёма»).
   - Код, идентификаторы, логи — на английском. Сообщения об ошибках для пользователя — на русском.
   - Никаких абсолютных путей и машинно-специфичных значений в коде.
   - Внешние процессы — только через `IProcessRunner`, аргументы списком.
   - Повторов и обходных путей нет: ошибка шага → исключение → задача `Failed`.
   - Форматирование для LaTeX/JSON/имён файлов — `CultureInfo.InvariantCulture`.
   - Не делай `git commit`/`push`, если об этом явно не попросили.

## 1. Контекст

CV Accelerator берёт базовое CV (JSON Resume) и текст вакансии, адаптирует CV через LLM (Orca CLI) и выдаёт
одностраничный PDF A4. Бэкенд — ASP.NET Core (.NET 10) с пайплайном шагов `adapt → render-latex → export-pdf`.

Эта часть закладывает фундамент: структуру решения, модель CV, пайплайн с проверкой цепочки, модель задач,
абстракции внешних процессов, рабочих папок и хранилища задач и их реализации. Сами шаги пайплайна
и HTTP API делают следующие части.

## 2. Результат

- `dotnet build backend/CvAccelerator.slnx` — 0 предупреждений, `dotnet test backend/CvAccelerator.slnx` — зелёный.
- Core и Infrastructure реализованы и покрыты тестами; Api запускается и отвечает на `GET /health`.
- `samples/base-cv.json` — базовое CV пользователя в формате JSON Resume.

## 3. Структура решения

```
global.json                          # { "sdk": { "version": "10.0.100", "rollForward": "latestFeature" } }
backend/
  CvAccelerator.slnx                 # формат по умолчанию в .NET 10 SDK; поправь упоминание .sln в architecture.md §3
  Directory.Build.props              # net10.0, Nullable, ImplicitUsings, TreatWarningsAsErrors, LangVersion latest
  Directory.Packages.props           # Central Package Management: все версии пакетов только здесь
  src/
    CvAccelerator.Api/               # Microsoft.NET.Sdk.Web
    CvAccelerator.Core/
    CvAccelerator.Adaptation/        # пустой проект (часть 5)
    CvAccelerator.Llm.Orca/          # пустой проект (часть 5)
    CvAccelerator.Rendering.Latex/   # пустой проект (часть 3)
    CvAccelerator.Export.Pdf/        # пустой проект (часть 4)
    CvAccelerator.Infrastructure/
  tests/
    CvAccelerator.Core.Tests/
    CvAccelerator.Infrastructure.Tests/
    CvAccelerator.Architecture.Tests/
samples/
  base-cv.json
```

**Ссылки между проектами (строго):**

| Проект | Может ссылаться на |
|--------|--------------------|
| Core | ни на что. Из пакетов — только `Microsoft.Extensions.*.Abstractions` и `Microsoft.Extensions.Options` |
| Adaptation, Rendering.Latex, Export.Pdf, Infrastructure | Core |
| Llm.Orca | Core, Adaptation (реализует `ILlmClient` из Adaptation) |
| Api | все |

Абстракции, нужные нескольким проектам (`IProcessRunner`, `IWorkspaceFactory`, `IJobStore` …), объявляются в Core,
реализации — в Infrastructure. Так подсистемы зависят только от Core.

**Пакеты** (`Directory.Packages.props`; при необходимости обнови до последних стабильных):
CliWrap 3.10.5; Serilog.AspNetCore 10.0.0; Microsoft.Extensions.Logging.Abstractions, Microsoft.Extensions.Options,
Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Hosting.Abstractions,
Microsoft.Extensions.TimeProvider.Testing — 10.0.0. Для тестов: xunit.v3 4.0.2, xunit.runner.visualstudio 4.0.1,
Microsoft.NET.Test.Sdk 18.10.1, Shouldly 4.3.0. FluentAssertions 8+ не использовать (коммерческая лицензия).

Добавь в `.gitignore`: `bin/`, `obj/`, `TestResults/`, `*.user`, `.vs/`, `.idea/`.

## 4. Core — контракты

Ниже — обязательные публичные контракты: на них опираются части 3–6. Детали реализации — на твоё усмотрение.

### 4.1. Модель CV (`CvAccelerator.Core.Cv`)

Модель JSON Resume v1.0.0 (https://jsonresume.org/schema) на `sealed record`; свойства `{ get; init; }`, все nullable,
списки — `IReadOnlyList<T>?`, даты — `string?` (ISO 8601 переменной точности: `2022`, `2022-03`, `2022-03-15`).

- `CvDocument`: `Basics`, `Work`, `Volunteer`, `Education`, `Awards`, `Certificates`, `Publications`, `Skills`,
  `Languages`, `Interests`, `References`, `Projects`, `Meta`.
- `CvBasics`: `Name`, `Label`, `Image`, `Email`, `Phone`, `Url`, `Summary`, `Location` (`CvLocation`: `Address`,
  `PostalCode`, `City`, `CountryCode`, `Region`), `Profiles` (`CvProfile`: `Network`, `Username`, `Url`).
- `CvWork`: `Name`, `Location`, `Description`, `Position`, `Url`, `StartDate`, `EndDate`, `Summary`, `Highlights`.
- `CvVolunteer`: `Organization`, `Position`, `Url`, `StartDate`, `EndDate`, `Summary`, `Highlights`.
- `CvEducation`: `Institution`, `Url`, `Area`, `StudyType`, `StartDate`, `EndDate`, `Score`, `Courses`.
- `CvAward`: `Title`, `Date`, `Awarder`, `Summary`. `CvCertificate`: `Name`, `Date`, `Url`, `Issuer`.
- `CvPublication`: `Name`, `Publisher`, `ReleaseDate`, `Url`, `Summary`.
- `CvSkill`: `Name`, `Level`, `Keywords`. `CvLanguage`: `Language`, `Fluency`. `CvInterest`: `Name`, `Keywords`.
  `CvReference`: `Name`, `Reference`.
- `CvProject`: `Name`, `Description`, `Highlights`, `Keywords`, `StartDate`, `EndDate`, `Url`, `Roles`, `Entity`, `Type`.
- `CvMeta`: `Canonical`, `Version`, `LastModified` + **расширения CV Accelerator**: `TargetCompany`,
  `TargetPosition`, `AtsKeywords` (`IReadOnlyList<string>?`). Схема JSON Resume разрешает доп. поля в `meta`;
  их заполняет LLM (часть 5), они нужны для метаданных PDF и имени файла.
- В каждом типе — `[JsonExtensionData] Dictionary<string, JsonElement>?`: неизвестные поля (`$schema`, кастомные)
  переживают цикл «десериализация → сериализация». Если `init` не работает с `JsonExtensionData`, используй `set`.

`CvJson` — единая точка (де)сериализации:

```csharp
public static class CvJson
{
    public static JsonSerializerOptions Options { get; }   // Web defaults (camelCase), WhenWritingNull,
                                                           // AllowTrailingCommas, ReadCommentHandling.Skip,
                                                           // WriteIndented, Encoder = UnsafeRelaxedJsonEscaping
    public static CvDocument Parse(string json);           // бросает CvJsonException
    public static CvDocument Parse(JsonElement element);   // бросает CvJsonException
    public static string Serialize(CvDocument cv);
}
public sealed class CvJsonException : Exception { /* Message содержит текст JsonException: Path, LineNumber, BytePositionInLine */ }
```

Пустая строка, литерал `null` и корень не-объект (массив, строка) → `CvJsonException`. Других проверок нет:
архитектура требует «без дополнительной валидации».

### 4.2. Пайплайн (`CvAccelerator.Core.Pipeline`)

```csharp
public abstract class ArtifactKey { public string Name { get; } public Type ValueType { get; } } // равенство — по Name
public sealed class ArtifactKey<T> : ArtifactKey where T : notnull { public ArtifactKey(string name); }

public static class ArtifactKeys
{
    public static readonly ArtifactKey<CvDocument> AdaptedCv = new("adapted-cv");
    public static readonly ArtifactKey<byte[]> Pdf = new("pdf");
    // ArtifactKeys.Latex (LatexDocument) добавит часть 3
}

public sealed class ArtifactBag
{
    public void Set<T>(ArtifactKey<T> key, T value) where T : notnull;
    public T Get<T>(ArtifactKey<T> key) where T : notnull;        // нет значения → InvalidOperationException с именем ключа
    public bool TryGet<T>(ArtifactKey<T> key, [MaybeNullWhen(false)] out T value) where T : notnull;
    public bool Contains(ArtifactKey key);
}

public interface IPipelineStep
{
    string Name { get; }                                 // "adapt", "copy-base-cv", "render-latex", "export-pdf"
    IReadOnlyCollection<ArtifactKey> Reads { get; }
    IReadOnlyCollection<ArtifactKey> Writes { get; }
    Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken);
}

public sealed class PipelineContext
{
    public required JobId JobId { get; init; }
    public required AdaptationRequest Request { get; init; }     // вакансия, базовое CV, агент, модель
    public required DirectoryInfo WorkDir { get; init; }         // временная папка задачи
    public ArtifactBag Artifacts { get; } = new();
    public IProgress<StepProgress> Progress { get; init; } = /* no-op */;
}

public enum StepState { Started, Running, Succeeded, Failed }    // Running — промежуточное сообщение шага
public sealed record StepProgress(string Step, StepState State, string? Message = null, TimeSpan? Elapsed = null);

public sealed class PipelineOptions                              // секция "Pipeline"
{
    public List<string> Steps { get; set; } = [];
    public List<string> RequiredArtifacts { get; set; } = [];    // дефолт ["pdf"] применяется, если список пуст
}

public interface IPipelineRunner
{
    IReadOnlyList<string> StepNames { get; }
    void Validate();                                             // PipelineConfigurationException
    Task<PipelineResult> RunAsync(PipelineContext context, CancellationToken cancellationToken);
}
public sealed record PipelineError(string Step, string Message, string? Details);
public sealed record PipelineResult(bool Succeeded, PipelineError? Error);
```

**Подвох ConfigurationBinder:** не задавай элементы списков в инициализаторах свойств — при привязке элементы
из конфига дописываются к ним. Дефолты задавай в `appsettings.json` или через `PostConfigure`, если список пуст.

`PipelineRunner : IPipelineRunner` (singleton):
- Получает все зарегистрированные `IEnumerable<IPipelineStep>` и строит порядок по `PipelineOptions.Steps`.
  Шаги — stateless singletons.
- `Validate()` бросает `PipelineConfigurationException` с понятным текстом, если: имя шага не найдено;
  два зарегистрированных шага с одним именем; шаг читает артефакт, который не пишет ни один предыдущий шаг
  (в сообщении — имя шага и артефакта); после всех шагов нет одного из `RequiredArtifacts`. `Request` доступен
  всем шагам напрямую и артефактом не считается.
- `RunAsync`: шаги выполняются последовательно. Для каждого шага: `Started` → выполнение (Stopwatch) →
  лог `Step {Step} completed in {ElapsedMs} ms` → `Succeeded` с `Elapsed`. Повторов нет.
- Исключения ловятся один раз, на верхнем уровне: прогресс `Failed`, лог ошибки, возврат
  `PipelineResult(false, error)`; следующие шаги не выполняются. `error.Step` — имя выполнявшегося шага.
  `PipelineException` → `Message` и `Details` из исключения. Любое другое исключение → Message
  «Внутренняя ошибка шага '{step}': {ex.Message}», Details = `ex.ToString()`. Отмена по токену → Message
  «Выполнение отменено».

### 4.3. Ошибки (`CvAccelerator.Core.Pipeline`)

```csharp
public abstract class PipelineException : Exception
{
    protected PipelineException(string step, string message, string? details = null, Exception? innerException = null);
    public string Step { get; }
    public string? Details { get; }      // stderr Orca/Tectonic, выдержка из лога и т.п.
}
public sealed class PipelineConfigurationException : Exception { }
```

Наследники `PipelineException` создают подсистемы: `AdaptationException` и `OrcaInvocationException`
(часть 5), `LatexRenderException` (часть 3), `LatexCompilationException` и `OnePageFitException` (часть 4).

### 4.4. Задачи (`CvAccelerator.Core.Jobs`)

```csharp
public readonly record struct JobId(Guid Value) { public static JobId New(); public static bool TryParse(string? s, out JobId id); }
public sealed record AdaptationRequest(string VacancyText, CvDocument BaseCv, string AgentId, string ModelId);

public enum JobStatus { Queued, Running, Succeeded, Failed }
public enum JobStepStatus { Pending, Running, Succeeded, Failed }
public sealed record JobStepSnapshot(string Name, JobStepStatus Status, DateTimeOffset? StartedAt,
                                     DateTimeOffset? FinishedAt, string? Message);
public sealed record JobSnapshot
{
    public required JobId Id { get; init; }
    public required JobStatus Status { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public required string AgentId { get; init; }
    public required string ModelId { get; init; }
    public required IReadOnlyList<JobStepSnapshot> Steps { get; init; }
    public string? CurrentStep { get; init; }
    public PipelineError? Error { get; init; }
    public string? PdfFileName { get; init; }

    public static JobSnapshot CreateQueued(JobId id, AdaptationRequest request, IEnumerable<string> stepNames, DateTimeOffset now);
    public JobSnapshot Apply(StepProgress progress, DateTimeOffset now);   // чистая функция
}

public interface IJobStore
{
    Task CreateAsync(JobSnapshot snapshot, AdaptationRequest request, CancellationToken ct = default);
    Task<JobSnapshot?> GetAsync(JobId id, CancellationToken ct = default);
    Task<AdaptationRequest?> GetRequestAsync(JobId id, CancellationToken ct = default);
    Task<JobSnapshot> UpdateAsync(JobId id, Func<JobSnapshot, JobSnapshot> update, CancellationToken ct = default); // нет задачи → KeyNotFoundException
    Task SavePdfAsync(JobId id, byte[] pdf, CancellationToken ct = default);
    Task<byte[]?> GetPdfAsync(JobId id, CancellationToken ct = default);
}
```

`Apply`: `Started` → шаг `Running`, `StartedAt`, `CurrentStep = step`; `Running` → обновляется `Message`;
`Succeeded`/`Failed` → статус шага, `FinishedAt`, `Message` (если передан). Если активных шагов нет, `CurrentStep = null`.
Статус задачи (`Queued → Running → Succeeded/Failed`) меняет обработчик задач (часть 6), не `Apply`.

### 4.5. Внешние процессы (`CvAccelerator.Core.Processes`)

```csharp
public sealed record ProcessSpec
{
    public required string FileName { get; init; }
    public IReadOnlyList<string> Arguments { get; init; } = [];
    public string? WorkingDirectory { get; init; }
    public TimeSpan? Timeout { get; init; }
    public IReadOnlyDictionary<string, string?>? Environment { get; init; }  // значение null = удалить переменную
    public string? StandardInput { get; init; }
}
public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, TimeSpan Duration);
public interface IProcessRunner { Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default); }
public sealed class ProcessTimeoutException : Exception { /* Spec, Timeout, PartialStandardOutput, PartialStandardError */ }
public sealed class ProcessStartException : Exception { /* Spec; исполняемый файл не найден или не запускается */ }
```

Ненулевой код возврата — не исключение: его интерпретирует вызывающий.

### 4.6. Рабочие папки и пути

```csharp
namespace CvAccelerator.Core.Workspaces;
public interface IJobWorkspace : IAsyncDisposable { DirectoryInfo Directory { get; } }
public interface IWorkspaceFactory { Task<IJobWorkspace> CreateAsync(JobId jobId, CancellationToken ct = default); }

namespace CvAccelerator.Core.IO;
public static class PathResolver
{
    // "~/x" → $HOME/x; относительный путь → от baseDirectory (по умолчанию AppContext.BaseDirectory); результат нормализован
    public static string Resolve(string path, string? baseDirectory = null);
}
```

### 4.7. DI

`services.AddCvCore(IConfiguration)`: `PipelineOptions` (секция `Pipeline`, `RequiredArtifacts` по умолчанию
`["pdf"]`), `IPipelineRunner` → `PipelineRunner` (singleton), `TimeProvider.System`.

## 5. Infrastructure

- **`CliWrapProcessRunner : IProcessRunner`.** Через CliWrap: `WithValidation(None)`, буферизация stdout/stderr
  (UTF-8), рабочая папка, переменные окружения (в CliWrap значение `null` удаляет переменную), stdin.
  Таймаут — связанный `CancellationTokenSource`. Сработал таймаут, а не внешний токен → процесс убит,
  `ProcessTimeoutException` с частичным выводом. Внешняя отмена → `OperationCanceledException`.
  Ошибка запуска (`Win32Exception` и т.п.) → `ProcessStartException`. Debug-лог: файл, аргументы
  (каждый обрезан до 200 символов), код возврата, длительность.
- **`FileSystemWorkspaceFactory`** + `WorkspaceOptions` (секция `Workspace`: `Root`, `KeepWorkDirs = false`,
  `OrphanMaxAge = 24h`). Пустой `Root` → `Path.Combine(Path.GetTempPath(), "cv-accelerator", "jobs")`, иначе
  `PathResolver.Resolve`. Папка задачи — `<Root>/<jobId:N>`. `DisposeAsync` удаляет её рекурсивно, если
  не `KeepWorkDirs`; ошибки удаления логируются, не бросаются. `WorkspaceJanitorService` (hosted) при старте
  удаляет осиротевшие подпапки старше `OrphanMaxAge`.
- **`InMemoryJobStore : IJobStore`** + `JobsOptions` (секция `Jobs`: `Ttl = 2h`, `CleanupInterval = 5min`; часть 6
  добавит сюда `MaxConcurrency` и `QueueCapacity`). Хранилище — `ConcurrentDictionary`; `UpdateAsync` атомарен
  (lock на запись). Истечение TTL: удаляются только завершённые задачи (`Succeeded`/`Failed`), у которых с
  `FinishedAt` прошло больше `Ttl`. Просроченная, но ещё не вычищенная задача из `GetAsync` не возвращается.
  Метод `int EvictExpired()` вызывает `JobStoreCleanupService` (hosted, `PeriodicTimer` от `TimeProvider`). Время — только через `TimeProvider`.
- `services.AddInfrastructure(IConfiguration)` регистрирует всё перечисленное.

## 6. Api (каркас)

- `Program.cs`: Serilog из конфигурации (`ReadFrom.Configuration`, `Enrich.FromLogContext`, Console),
  `AddCvCore`, `AddInfrastructure`, временная заглушка `GET /health` → `200 {"status":"Healthy"}` (настоящие проверки — часть 6).
  В конце — `public partial class Program { }` (для `WebApplicationFactory` в части 6).
- `Properties/launchSettings.json`: `http://localhost:5080`.
- `appsettings.json`: `Serilog`, `Workspace`, `Jobs`, `Pipeline.Steps = ["adapt", "render-latex", "export-pdf"]`.
  Самих шагов пока нет, поэтому `Validate()` при старте **не** вызывай — это подключит часть 6.

## 7. `samples/base-cv.json`

Сконвертируй `cv_template/resume_faangpath.tex` в JSON Resume.
Тексты переноси дословно. LaTeX → Unicode: `---` → «—», `--` → «–», `\#` → `#`, `\&` → `&`; `\textbf`/`\textit` убрать.

| Поле | Значение |
|------|----------|
| `$schema` | `https://raw.githubusercontent.com/jsonresume/resume-schema/v1.0.0/schema.json` (проверка round-trip доп. полей) |
| `basics.name` / `label` | `Shmatkov Oleg` / `Senior Software Engineer` |
| `basics.phone` / `email` | из `\address` |
| `basics.location` | `{ "city": "Chișinău", "region": "Moldova", "countryCode": "MD" }` |
| `basics.profiles` | `[{ "network": "LinkedIn", "username": "shmatkov-oleg-199bab205", "url": "https://www.linkedin.com/in/shmatkov-oleg-199bab205" }]` |
| `basics.summary` | текст секции Summary |
| `skills` | `[{ "name": "Technical Skills", "keywords": [15 пунктов] }, { "name": "Soft Skills", "keywords": [5 фраз] }]` |
| `languages` | `[{ "language": "English", "fluency": "B2" }, { "language": "Russian", "fluency": "Native" }]` |
| `work[]` | 3 места работы: `name` (компания), `position`, `location` (`"Dublin, Ireland"`), `description` (строка курсивом под должностью), `startDate`/`endDate` (`"2022-03"`; у текущей работы `endDate` нет), `highlights` |
| `education[0]` | `institution`, `studyType: "Bachelor's degree"`, `area: "Software Engineering"`, `startDate: "2013"`, `endDate: "2017"` |

## 8. Тесты

**Core.Tests**
- `CvJson`: round-trip `samples/base-cv.json` (сравнение через `JsonNode.DeepEquals`; файл подключи в тестовый
  проект как `None`/`Content` с `CopyToOutputDirectory`); сохранение неизвестных полей в корне и во вложенных
  объектах; `meta.targetCompany`/`atsKeywords` сериализуются в camelCase; битый JSON → `CvJsonException`
  с позицией ошибки; `""`, `null`, `[]` → `CvJsonException`; trailing commas и комментарии допускаются.
- `ArtifactBag`: set/get/tryGet; отсутствующий ключ → исключение с именем ключа.
- `PipelineRunner` (фейковые шаги): порядок из конфига; каждая ошибка `Validate()` из §4.2; последовательность
  прогресса `Started → (Running) → Succeeded`; `PipelineException` → `PipelineResult` с Step/Message/Details,
  следующие шаги не выполняются; обычное исключение → обёрнутое сообщение и `Details` со стеком; отмена → «Выполнение отменено».
- `JobSnapshot.CreateQueued`/`Apply`: переходы статусов шагов и `CurrentStep`.
- `PathResolver`: `~`, относительный, абсолютный путь.

**Infrastructure.Tests** (тесты процессов — Unix; на Windows `Assert.Skip`)
- `CliWrapProcessRunner`: `sh -c "exit 3"` → `ExitCode == 3` без исключения; захват stdout/stderr; stdin (`cat`);
  `sleep 10` с `Timeout = 300ms` → `ProcessTimeoutException` быстрее 3 с; отмена токеном →
  `OperationCanceledException`; переменная задана и удалена (`/usr/bin/env`); несуществующий файл → `ProcessStartException`.
- `FileSystemWorkspaceFactory`: создание под `Root`; `DisposeAsync` удаляет; `KeepWorkDirs` сохраняет; janitor
  удаляет только старые папки.
- `InMemoryJobStore`: create/get/update; update несуществующей → `KeyNotFoundException`; 100 параллельных
  `UpdateAsync` без потерь; PDF save/get; TTL с `FakeTimeProvider` (завершённая старше TTL удаляется, Running —
  нет; просроченная не отдаётся из `GetAsync` до очистки).

**Architecture.Tests**
- Найти `backend/src` подъёмом от `AppContext.BaseDirectory` до `CvAccelerator.slnx`, разобрать все `*.csproj`
  как XML. Проверить: `ProjectReference` соответствуют таблице §3; `PackageReference` в Core — только из
  разрешённого списка.

## 9. Вне объёма

Шаги пайплайна (`adapt`, `copy-base-cv`, `render-latex`, `export-pdf`), шаблоны LaTeX, Orca, HTTP-эндпоинты
задач, очередь задач и фоновый обработчик, настоящий health check, frontend.

## 10. Критерии приёмки

- `dotnet build backend/CvAccelerator.slnx` — 0 warnings, 0 errors.
- `dotnet test backend/CvAccelerator.slnx` — все тесты зелёные.
- `dotnet run --project backend/src/CvAccelerator.Api` → `curl -s localhost:5080/health` возвращает 200.
- `samples/base-cv.json` проходит round-trip-тест и содержит все данные эталонного `.tex`.

## 11. Завершение

Добавь запись в `docs/plan/PROGRESS.md`: что сделано, отклонения от контрактов §4 (если были — точные
итоговые сигнатуры), версии пакетов, команды проверки, известные проблемы.
