namespace PzlEv.Modules.Import.Models;

/// <summary>Parametry Import.RunFile: plik ze sprawdzenia źródeł (nazwa lokalizacji i pliku) do wymuszonego importu.</summary>
public sealed record ImportFileRequest(string Location, string FileName);
