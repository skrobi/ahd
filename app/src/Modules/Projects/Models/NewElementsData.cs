namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Nowe elementy PSP z ACTUALS (migracja 063): elementy CES spoza struktury każdego programu o tym samym Project definition
/// (z danych ACTUALS) co elementy struktury programu – do decyzji w edycji struktury, nie liczą się do kosztów programu.
/// Rows – element, jego Project definition, ACWP (pole kwoty programu), godziny i nazwa (CO object name z ACTUALS); Known – elementy struktury programu
/// z Project definition ich wierszy ACTUALS (miejsce propozycji: obok elementu z tym samym Project definition).
/// </summary>
public sealed record NewElementsData(IReadOnlyList<NewElementActuals> Rows, IReadOnlyList<ElementDefinition> Known)
{
    public static NewElementsData Empty { get; } = new([], []);
}

public sealed record NewElementActuals(string WbsElement, string? ProjectDefinition, decimal Amount, decimal Hours, string? Name = null);

public sealed record ElementDefinition(string WbsElement, string ProjectDefinition);
