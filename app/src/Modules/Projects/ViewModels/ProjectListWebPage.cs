namespace PzlEv.Modules.Projects.ViewModels;

/// <summary>Strona modułu: lista programów jako ekran webowy (ProjectsModule pokazuje wtedy ekran webowy zamiast stron WPF).</summary>
public sealed class ProjectListWebPage
{
    public static ProjectListWebPage Instance { get; } = new();

    private ProjectListWebPage()
    {
    }
}
