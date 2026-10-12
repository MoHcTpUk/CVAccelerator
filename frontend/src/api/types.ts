export type JobStatus = 'Queued' | 'Running' | 'Succeeded' | 'Failed';
export type StepStatus = 'Pending' | 'Running' | 'Succeeded' | 'Failed';
export interface AgentDto { id: string; displayName: string; models: string[] }
export interface CreateJobRequest { vacancyText: string; baseCv: unknown; agentId: string; modelId: string }
export interface CreateJobResponse { jobId: string }
export interface JobStepDto { name: string; status: StepStatus; startedAt: string | null; finishedAt: string | null; message: string | null }
export interface JobErrorDto { step: string; message: string; details: string | null }
export interface JobDto {
  id: string; status: JobStatus; agentId: string; modelId: string;
  createdAt: string; startedAt: string | null; finishedAt: string | null;
  currentStep: string | null; steps: JobStepDto[]; error: JobErrorDto | null;
  pdfUrl: string | null; fileName: string | null;
}
export interface ProblemDetails { type?: string; title?: string; status?: number; detail?: string; traceId?: string }
export interface HealthDto { status: string; checks: { name: string; status: string; description?: string; durationMs?: number }[] }
