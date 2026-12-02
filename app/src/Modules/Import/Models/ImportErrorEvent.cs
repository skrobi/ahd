namespace PzlEv.Modules.Import.Models;

/// <summary>Zdarzenie Import.Error: import nie rozpoczęty albo przerwany błędem (logowanie anulowane, trwa import innej osoby, wyjątek).</summary>
public sealed record ImportErrorEvent(string Message);
