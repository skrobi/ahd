using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Okna otwierane przez C# dla ekranu webowego struktury (wątek okna – ProjectsModule): zapis / wybór pliku Excel,
/// logowanie do SharePoint przed importem źródeł, okno „Zmiany ACWP”. Ekran nie dostaje ścieżek do wyboru ani dostępu do plików.
/// </summary>
public sealed record StructureUi(
    Func<string, string, string?> SaveExcel,
    Func<string, string?> OpenExcel,
    Func<ISourceImport, Task<bool>> SignIn,
    Action<IAcwpChanges, AcwpChangesRequest> ShowAcwp);
