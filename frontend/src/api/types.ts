export type JobStatus = 'Queued' | 'Running' | 'AwaitingSkills' | 'AwaitingReview' | 'Succeeded' | 'Failed' | 'Cancelled';
export type StepStatus = 'Pending' | 'Running' | 'Succeeded' | 'Failed';
export interface AgentDto { id: string; displayName: string; models: string[] }
/** An LLM provider; `agents` is null for one without agents: its models come from `GET /api/providers/{id}/models`. */
export interface ProviderDto { id: string; displayName: string; defaultModelId: string | null; agents: AgentDto[] | null }
/** A model of a provider without agents; prices are USD per million tokens. */
export interface ModelDto {
  id: string; name: string | null; contextLength: number | null; promptPrice: number | null; completionPrice: number | null
}
/** Categories of content the agent may invent when they are absent from the candidate's data. */
export interface InventionPolicy { skills: boolean; metrics: boolean; achievements: boolean }
export interface CreateJobRequest {
  /** `agentId` is left out for a provider without agents. */
  vacancyText: string; baseCv: unknown; providerId: string; agentId?: string; modelId: string; review?: boolean;
  /** Optional; recorded in the application history. */
  companyName?: string; vacancyUrl?: string;
  /** The user's instructions for this vacancy, appended to the adaptation prompt; optional. */
  extraPrompt?: string;
  /** What the agent may invent beyond the candidate's data, by category; left out — nothing. */
  invention?: InventionPolicy;
  /** The CV must fit one A4 page; left out — yes. `false` — no page limit, the PDF may have several pages. */
  onePage?: boolean;
  /** Pause after the vacancy skills are extracted until the user chooses which to claim; left out — no pause. */
  selectSkills?: boolean;
  /** With `onePage`: shorten a CV over the character limit with the LLM; left out — yes. `false` — the step is skipped. */
  compress?: boolean;
  /**
   * Regenerate with an edited choice: the terms of an earlier job and the choice among them. The job uses them instead of
   * extracting the terms and does not pause for a choice.
   */
  skills?: PresetSkillsRequest;
}
/**
 * The terms as an earlier job returned them (`JobDto.jobKeywords`, with its `inCv` marks, which carry over) and the
 * choice among them, as on confirmation.
 */
export interface PresetSkillsRequest { keywords: JobKeywordsDto; selected: string[]; excluded: string[] }
export interface CreateJobResponse { jobId: string }
/**
 * The vacancy terms extracted for the job; in `AwaitingSkills` — what the user chooses from. `inCv` — the terms the base
 * CV already has, with the CV text they were found by; empty without marks.
 */
export interface JobKeywordsDto {
  role: string | null
  requiredSkills: string[]
  preferredSkills: string[]
  keywords: string[]
  inCv: SkillInCvDto[]
}
/** A vacancy term found in the base CV: `evidence` is the CV text it was found by, e.g. "ASP.NET Core" for ".NET". */
export interface SkillInCvDto { term: string; evidence: string }
/**
 * The user's choice of vacancy skills. `unselectedAllowed` — the agent may still use unselected ones if space allows
 * (skill invention was on); otherwise they must not be in the CV. `excluded` must never be in the CV.
 */
export interface SkillSelectionDto { selected: string[]; unselected: string[]; unselectedAllowed: boolean; excluded: string[] }
/** An unselected skill left in the CV: `path` is the JSON path of the field, e.g. `work[0].highlights[1]`. */
export interface SkillViolationDto { term: string; path: string }
export interface JobStepDto {
  name: string; status: StepStatus; startedAt: string | null; finishedAt: string | null; message: string | null;
  /** Set once the step succeeded and saved its result (CV JSON, LaTeX source or PDF). */
  artifactUrl: string | null; artifactFileName: string | null;
  /** The step's report of what it did (Markdown), e.g. the adaptation agent's summary of changes. */
  summary: string | null;
}
/** Components of the ATS score, 0–100; null — the component could not be evaluated. */
export interface AtsSubScoresDto {
  keywordMatch: number; skillsCoverage: number; titleMatch: number | null; sectionCompleteness: number;
  dateConsistency: number | null
}
/** Match of the final CV with the vacancy, by the Resume Matcher formula; `baseOverall` is the base CV's score. */
export interface AtsScoreDto {
  overall: number; baseOverall: number; subScores: AtsSubScoresDto; missingKeywords: string[]; injectableKeywords: string[]
}
export interface JobErrorDto { step: string; message: string; details: string | null }
export interface JobDto {
  id: string; status: JobStatus; providerId: string; agentId: string | null; modelId: string;
  companyName: string | null; vacancyUrl: string | null;
  /** The job keeps the CV to one A4 page (`CreateJobRequest.onePage`). */
  onePage: boolean;
  /** What the agent may invent (`CreateJobRequest.invention`); all false when nothing. */
  invention: InventionPolicy;
  createdAt: string; startedAt: string | null; finishedAt: string | null;
  currentStep: string | null; steps: JobStepDto[]; error: JobErrorDto | null;
  pdfUrl: string | null; fileName: string | null; reviewUrl: string | null;
  /** Set once the CV is marked as sent («Отправлено») and recorded in the history. */
  applicationId: number | null;
  /** The «Описание правок» an agent is working on now; set only while the CV is being refined. */
  refinementPrompt: string | null;
  /** Null until calculated, or when it could not be: the step's message tells why. */
  atsScore: AtsScoreDto | null;
  /** Visible characters of the CV on review (then of the approved one); null until counted and for older jobs. */
  cvLength: number | null;
  /** The one-page limit of visible characters; null without the page limit (`onePage: false`) and for older jobs. */
  cvLengthLimit: number | null;
  /** The extracted vacancy terms; null when they were not extracted. */
  jobKeywords: JobKeywordsDto | null;
  /** The user's choice of vacancy skills; null for a job without one. */
  skillSelection: SkillSelectionDto | null;
  /** Unselected skills left in the CV; null without a choice, empty when there are none. */
  skillViolations: SkillViolationDto[] | null;
}
/** `POST /api/cv/length`: visible characters of a CV, as the one-page limit counts them. */
export interface CvLengthResponse { length: number }
/** Base and proposed CV, serialized identically by the server so a line diff shows only real changes. */
export interface JobReviewDto { baseCv: string; proposedCv: string }
export interface ProblemDetails { type?: string; title?: string; status?: number; detail?: string; traceId?: string }
export interface HealthDto { status: string; checks: { name: string; status: string; description?: string; durationMs?: number }[] }
/** «Отправлено»: the succeeded job and an optional comment recorded with it. */
export interface CreateApplicationRequest { jobId: string; comment?: string; fallback?: ApplicationFallback }
/**
 * The job as the browser saw it; recorded instead when the job is gone from the server (expired or lost on a restart).
 * `pdfBase64` is the PDF the browser downloaded, if any.
 */
export interface ApplicationFallback {
  companyName: string | null; vacancyUrl: string | null; vacancyText: string; providerId: string; agentId: string | null
  modelId: string; adaptedAt: string | null; pdfFileName: string | null; pdfBase64: string | null; atsScore: AtsScoreDto | null
}
export interface CreateApplicationResponse { id: number }
/**
 * A sent CV in the history. `vacancyText` is set only when a single application is requested. `isIgnored`
 * («Проигнорировали») is set by the server for an old application without a reply; an answer or a rejection clears it.
 */
export interface ApplicationDto {
  id: number; jobId: string; companyName: string | null; vacancyUrl: string | null;
  providerId: string; agentId: string | null; modelId: string; adaptedAt: string; submittedAt: string;
  /** `pdfUrl` and `cvUrl` are null for an application recorded after its job was lost, without the PDF or the CV. */
  pdfFileName: string; pdfUrl: string | null; cvUrl: string | null; vacancyText: string | null;
  comment: string | null; color: ApplicationColor | null; isFavorite: boolean; isRejected: boolean;
  isAnswered: boolean; isIgnored: boolean; atsScore: AtsScoreDto | null;
}
export type ApplicationColor = 'red' | 'orange' | 'yellow' | 'green' | 'blue' | 'purple';
/** Omitted fields stay as they are; an empty string clears the comment or the color. */
export interface UpdateApplicationRequest {
  comment?: string; color?: ApplicationColor | ''; isFavorite?: boolean; isRejected?: boolean
  isAnswered?: boolean
}
/** A placeholder the prompt text may use; replaced with `value` (a file name) when a job starts. */
export interface PromptPlaceholderDto { name: string; value: string; description: string }
/** An editable AI prompt: the current text (the user's or the default), the default text and its placeholders. */
export interface PromptDto {
  id: string; title: string; description: string; text: string; defaultText: string;
  isCustomized: boolean; version: string; placeholders: PromptPlaceholderDto[]
}
/** The candidate's data kept on the server between jobs: `baseCv` is null until saved. */
export interface ProfileDto { baseCv: string | null }
/** Where vacancies are looked for. `name` is free text (a link, a channel name); `lastCheckedOn` is `yyyy-MM-dd`. */
export interface SourceDto { id: number; name: string; lastCheckedOn: string | null; comment: string | null }
/** Replaces everything on a source. */
export interface SaveSourceRequest { name: string; lastCheckedOn: string | null; comment: string | null }
