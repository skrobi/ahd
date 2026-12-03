namespace PzlEv.Modules.Projects.Models;

/// <summary>Definicja źródła programu (Administracja) na zakładce Konfiguracja ekranu webowego – tylko odczyt.</summary>
public sealed record SourceDefinitionView(string Code, string Prefix, string ReportType, string Parser, bool Active);
