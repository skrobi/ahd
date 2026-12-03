import { acwpMocks } from './acwpMocks';
import { administrationMocks } from './administrationMocks';
import { appMocks } from './appMocks';
import { camMocks } from './camMocks';
import { dashboardMocks } from './dashboardMocks';
import { diagnosticsMocks } from './diagnosticsMocks';
import { dictionariesMocks } from './dictionariesMocks';
import { importMocks } from './importMocks';
import { objectivesMocks } from './objectivesMocks';
import { structureMocks } from './structureMocks';
import { runsMocks } from './runsMocks';
import { runDetailsMocks } from './runDetailsMocks';
import { runTemplatesMocks } from './runTemplatesMocks';
import { projectsMocks } from './projectsMocks';
import { mockTransport, type MockHandler } from './mockTransport';
import { previewMocks } from './previewMocks';
import { wizardMocks } from './wizardMocks';

/** Atrapa wszystkich metod – nowy moduł dopisuje swoje atrapy tutaj; overrides – np. Shell.Navigate w podglądzie powłoki. */
export const createMockTransport = (overrides: Record<string, MockHandler> = {}) => mockTransport({ ...acwpMocks, ...administrationMocks, ...appMocks, ...camMocks, ...dashboardMocks, ...diagnosticsMocks, ...dictionariesMocks, ...importMocks, ...projectsMocks, ...objectivesMocks, ...structureMocks, ...runsMocks, ...runDetailsMocks, ...runTemplatesMocks, ...previewMocks, ...wizardMocks, ...overrides });
