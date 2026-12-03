namespace PzlEv.Modules.Projects.Models;

/// <summary>Parametry Projects.Open / Projects.Delete: kod programu.</summary>
public sealed record ProjectCodeRequest(string Code);

/// <summary>„Popraw w aplikacji”: słownik z kolumny Slownik wyniku reguły przebiegu.</summary>
public sealed record FixTargetRequest(string? Dictionary);

/// <summary>Słownik do poprawy: zakres (program / global), kod słownika, zakładka ekranu programu (dictionaries / configuration; globalny – null).</summary>
public sealed record FixTargetView(string Scope, string Dictionary, string? Tab);

