namespace PzlEv.Modules.Projects.Models;

/// <summary>Parametry Projects.ExportReport: kod programu i raport – „costs” (raport kosztów) albo „casCosts” (raport kosztów CES, CAS).</summary>
public sealed record ProjectReportRequest(string Code, string Report);
