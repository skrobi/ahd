// Ekran demonstracyjny – app/src/Modules/WebPreview (Models, Services/PreviewApi.cs).

export type PreviewStatus = 'ok' | 'warning' | 'error' | 'running';

export type PreviewRow = {
  id: number;
  name: string;
  source: string;
  status: PreviewStatus;
  rows: number;
  startedAt: string;
  user: string;
};

export type PreviewTaskRef = { taskId: string };
export type PreviewProgress = { taskId: string; step: number; steps: number; message: string };
export type PreviewCompleted = { taskId: string; ok: boolean; cancelled: boolean; message: string };

export type PreviewMethods = {
  'Preview.GetRows': { params: void; result: PreviewRow[] };
  'Preview.StartTask': { params: { steps: number; failAtStep?: number | null }; result: PreviewTaskRef };
  'Preview.CancelTask': { params: PreviewTaskRef; result: boolean };
  'Preview.Fail': { params: void; result: boolean };
};

export type PreviewEvents = {
  'Preview.Progress': PreviewProgress;
  'Preview.Completed': PreviewCompleted;
  'Preview.Error': PreviewCompleted;
};
