namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Kolumna tabeli struktury (z StructureColumns) dla ekranu webowego; Editor – rodzaj edycji: text, date, number, check (WP),
/// cam, category, mpk (listy wyboru); null – tylko do odczytu.
/// </summary>
public sealed record StructureColumnView(string Key, string Header, string Group, string Description, double Width, bool Mono, bool Right, string? Editor);
