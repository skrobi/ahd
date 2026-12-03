namespace PzlEv.Shared.Models.Sources;

/// <summary>
/// Parser definicji źródła: kod parsera z meta.Parser (pola i tabela danych kanonicznych – Administracja → Parsery)
/// albo brak – zapisywana jest tylko wersja pliku (bez danych) (docs/zrodla-danych.md, rozdz. 2).
/// </summary>
public static class SourceParsers
{
    /// <summary>Brak parsera – zapisywana jest tylko wersja pliku (bez danych).</summary>
    public const string None = "";

    /// <summary>Parser kosztów ACTUALS – korzystają z niego raporty i procedury w bazie (sql/mssql), więc nie można go usunąć.</summary>
    public const string Actuals = "ACTUALS";
}
