namespace PzlEv.Modules.Import.Models;

/// <summary>Plik po sprawdzeniu źródeł (z FileCheck) dla ekranu webowego: Note – jak zostanie potraktowany („zostanie zaimportowany”).</summary>
public sealed record ImportFileView(string Location, string FileName, long Size, DateTimeOffset Modified, string Recognition, string Note, bool Matches)
{
    public static ImportFileView From(FileCheck f) => new(f.Location, f.FileName, f.Size, f.Modified, f.Recognition, f.Note, f.Matches);
}
