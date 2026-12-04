using PzlEv.Shared.Models.Db;

namespace PzlEv.Modules.Import.Models;

/// <summary>Szczegóły importu (Import.GetBatchDetails): wpis historii, decyzje dla plików, otwarte problemy importu.</summary>
public sealed record ImportBatchDetails(ImportBatchRow? Batch, IReadOnlyList<SourceFileSeenRow> Files, IReadOnlyList<ImportIssueView> Problems);
