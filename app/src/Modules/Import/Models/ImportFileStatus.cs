namespace PzlEv.Modules.Import.Models;

/// <summary>Ostatni status pliku w trwającym imporcie (etap z postępem albo decyzja z opisem).</summary>
public sealed record ImportFileStatus(string Location, string FileName, string Status);
