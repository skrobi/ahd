namespace PzlEv.Modules.Import.Models;

/// <summary>Parametr Import.DeleteFile – zapisana wersja pliku (META_SourceFile.FileId).</summary>
public sealed record StoredFileRequest(long FileId);

/// <summary>Wynik Import.DeleteFile: usunięto albo powód odmowy.</summary>
public sealed record StoredFileDeleted(bool Deleted, string Message);
