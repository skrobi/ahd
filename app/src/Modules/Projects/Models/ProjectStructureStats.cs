namespace PzlEv.Modules.Projects.Models;

/// <summary>Struktura programu w liczbach (ekran webowy): WP, CAM, elementy bez WP, WP bez budżetu, termin (Start – Finish z harmonogramu).</summary>
public sealed record ProjectStructureStats(int Wps, int Cams, int ElementsWithoutWp, int WpsWithoutBudget, string? Start, string? Finish);
