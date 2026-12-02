namespace PzlEv.Modules.Projects.Models;

/// <summary>Wiersz listy Programy (ekran webowy, Projects.GetList): kod, nazwa, typ (kod i nazwa), folder, ostatni przebieg (null – brak).</summary>
public sealed record ProjectListEntry(string Code, string Name, string Type, string TypeLabel, string Folder, ProjectRunView? LastRun);
