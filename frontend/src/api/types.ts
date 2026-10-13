export type JobStatus = 'Queued' | 'Running' | 'AwaitingReview' | 'Succeeded' | 'Failed' | 'Cancelled';
export type StepStatus = 'Pending' | 'Running' | 'Succeeded' | 'Failed';
export interface AgentDto { id: string; displayName: string; models: string[] }
export interface CreateJobRequest { vacancyText: string; baseCv: unknown; agentId: string; modelId: string; review?: boolean }
export interface CreateJobResponse { jobId: string }
export interface JobStepDto {
  name: string; status: StepStatus; startedAt: string | null; finishedAt: string | null; message: string | null;
  /** Set once the step succeeded and saved its result (CV JSON, LaTeX source or PDF). */
  artifactUrl: string | null; artifactFileName: string | null;
  /** The step's report of what it did (Markdown), e.g. the adaptation agent's summary of changes. */
  summary: string | null;
}
export interface JobErrorDto { step: string; message: string; details: string | null }
export interface JobDto {
  id: string; status: JobStatus; agentId: string; modelId: string;
  createdAt: string; startedAt: string | null; finishedAt: string | null;
  currentStep: string | null; steps: JobStepDto[]; error: JobErrorDto | null;
  pdfUrl: string | null; fileName: string | null; reviewUrl: string | null;
}
/** Base and proposed CV, serialized identically by the server so a line diff shows only real changes. */
export interface JobReviewDto { baseCv: string; proposedCv: string }
export interface ProblemDetails { type?: string; title?: string; status?: number; detail?: string; traceId?: string }
export interface HealthDto { status: string; checks: { name: string; status: string; description?: string; durationMs?: number }[] }
