import { appMocks } from './appMocks';
import { mockTransport } from './mockTransport';
import { previewMocks } from './previewMocks';

/** Atrapa wszystkich metod – nowy moduł dopisuje swoje atrapy tutaj. */
export const createMockTransport = () => mockTransport({ ...appMocks, ...previewMocks });
