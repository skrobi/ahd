namespace PzlEv.Modules.Import.Models;

/// <summary>Parametry Import.GetHistory: liczba najnowszych importów (1–500).</summary>
public sealed record HistoryRequest(int Count);
