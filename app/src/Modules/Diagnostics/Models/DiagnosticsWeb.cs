using PzlEv.Shared.Models.PzlProd;

namespace PzlEv.Modules.Diagnostics.Models;

// Ekran webowy Diagnostyka (Services/DiagnosticsApi, metody Diagnostics.*) – to, co dotąd ekran WPF (DiagnosticsView).

/// <summary>Pozycja opisu środowiska: etykieta i wartość (runtime, system, ścieżka, konto, wersja, środowisko, dane, foldery, serwer SQL).</summary>
public sealed record DiagnosticsInfo(string Label, string Value);

/// <summary>Migracje bazy: skrypty sql/mssql ze stanem i komunikat (ile do wykonania, wynik ostatniej migracji).</summary>
public sealed record DiagnosticsMigrations(IReadOnlyList<MigrationInfo> Scripts, string Status, int Pending);

/// <summary>PZLPROD: opis połączenia z pzl-ev.json, czy skonfigurowany, wynik sprawdzenia (liczby wierszy, znaczniki aktywności).</summary>
public sealed record DiagnosticsPzlProd(string Connection, bool Available, string Status, IReadOnlyList<PzlProdFlagValue> Flags);

public sealed record DiagnosticsOverview(IReadOnlyList<DiagnosticsInfo> Environment, IReadOnlyList<PackageInfo> Packages, DiagnosticsMigrations Migrations,
    DiagnosticsPzlProd PzlProd);
