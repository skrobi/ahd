using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Sources;

namespace PzlEv.Modules.Administration.Models;

// Ekran webowy Administracja (Services/AdministrationApi, metody Admin.*) – to, co dotąd ekran WPF (AdministrationView):
// definicje źródeł, parsery i lokalizacje RABIT z historią.

/// <summary>Wynik „Kolumny z pliku…”: pola parsera z nowymi z pliku, przykład wartości przy każdym polu, liczba nowych pól, podsumowanie.</summary>
public sealed record ParserColumns(IReadOnlyList<ParserField> Fields, IReadOnlyList<string> Samples, int Added, string Message);

public sealed record AdminOption(string Value, string Label);

/// <summary>Bieżące definicje, lokalizacje i parsery; typy pól parsera i domyślna długość tekstu.</summary>
public sealed record AdminView(IReadOnlyList<SourceDefinitionRow> Definitions, IReadOnlyList<SourceLocationRow> Locations, IReadOnlyList<ParserRow> Parsers,
    IReadOnlyList<AdminOption> FieldTypes, int DefaultTextLength);

public sealed record AdminIdRequest(long Id);

public sealed record AdminDeleteDefinitionRequest(long DefinitionId, int Version);

/// <summary>Usunięcie parsera albo lokalizacji: identyfikator logiczny (ParserId / LocationId) i bieżąca wersja.</summary>
public sealed record AdminDeleteRequest(long Id, int Version);

/// <summary>Pole parsera z ekranu: długość i dopełnianie zerami jako tekst – błędną wartość zgłasza walidacja zapisu (jak ekran WPF).</summary>
public sealed record ParserFieldInput(string? Field, string? Column, string? Type, string? Length, string? PadDigits, bool Required, string? Slot);

public sealed record AdminParserRequest(long? ParserId, int? Version, string? Code, string? Name, IReadOnlyList<ParserFieldInput>? Fields, bool Active);

public sealed record AdminColumnsRequest(IReadOnlyList<ParserFieldInput>? Fields);

/// <summary>Pole parsera na ekranie (długości jako tekst) z przykładem z pliku.</summary>
public sealed record ParserFieldView(string Field, string Column, string Type, string Length, string PadDigits, bool Required, string Slot, string Sample);

/// <summary>Kolumny z pliku: Done false – anulowano albo błąd odczytu (Message), Fields – pola po porównaniu.</summary>
public sealed record AdminColumnsResult(bool Done, string Message, IReadOnlyList<ParserFieldView> Fields);
