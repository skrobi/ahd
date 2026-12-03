// Administracja (F08; dotąd ekran WPF) – app/src/Modules/Administration (Models/AdministrationWeb.cs, Services/AdministrationApi.cs):
// definicje źródeł, parsery i lokalizacje RABIT z historią. Walidacja, konflikty wersji i dziennik – SourceConfigService.

type Versioned = { id: number; version: number; active: boolean; recordedAt: string; recordedBy: string; supersededAt: string | null; supersededBy: string | null };

export type SourceDefinition = Versioned & { definitionId: number; code: string; prefix: string; reportType: string; parser: string; isCurrent: boolean };
export type SourceLocation = Versioned & { locationId: number; name: string; path: string; isCurrent: boolean };
export type ParserField = { field: string; column: string; type: string; length: number | null; padDigits: number | null; required: boolean; slot: string | null };
export type Parser = Versioned & { parserId: number; code: string; name: string; table: string; fields: ParserField[]; slotUsage: string };

export type AdminOption = { value: string; label: string };
export type AdminView = { definitions: SourceDefinition[]; locations: SourceLocation[]; parsers: Parser[]; fieldTypes: AdminOption[]; defaultTextLength: number };

export type ConfigIssue = { level: 'pass' | 'warning' | 'error'; message: string; element: string | null };
export type ConfigSaveResult = { success: boolean; issues: ConfigIssue[]; message: string };

/** Pole parsera na ekranie – długość i „zera do” jako tekst (błędną wartość zgłasza walidacja zapisu). */
export type ParserFieldInput = { field: string; column: string; type: string; length: string; padDigits: string; required: boolean; slot: string };
export type ParserFieldView = ParserFieldInput & { sample: string };

export type DefinitionInput = { definitionId: number | null; version: number | null; code: string; prefix: string; reportType: string; parser: string; active: boolean };
export type LocationInput = { locationId: number | null; version: number | null; name: string; path: string; active: boolean };
export type ParserInput = { parserId: number | null; version: number | null; code: string; name: string; fields: ParserFieldInput[]; active: boolean };

export type AdministrationMethods = {
  'Admin.Get': { params: void; result: AdminView };
  /** Wersje od najnowszej. */
  'Admin.DefinitionHistory': { params: { id: number }; result: SourceDefinition[] };
  'Admin.SaveDefinition': { params: DefinitionInput; result: ConfigSaveResult };
  'Admin.DeleteDefinition': { params: { definitionId: number; version: number }; result: ConfigSaveResult };
  'Admin.SaveLocation': { params: LocationInput; result: ConfigSaveResult };
  'Admin.DeleteLocation': { params: { id: number; version: number }; result: ConfigSaveResult };
  'Admin.ParserHistory': { params: { id: number }; result: Parser[] };
  'Admin.SaveParser': { params: ParserInput; result: ConfigSaveResult };
  /** Odmowa – parser wskazany przez definicję albo ACTUALS (raporty i procedury w bazie). */
  'Admin.DeleteParser': { params: { id: number; version: number }; result: ConfigSaveResult };
  /** „Kolumny z pliku…” – okno pliku otwiera C#; done false – anulowano albo błąd odczytu (message). */
  'Admin.ColumnsFromFile': { params: { fields: ParserFieldInput[] }; result: { done: boolean; message: string; fields: ParserFieldView[] } };
};
