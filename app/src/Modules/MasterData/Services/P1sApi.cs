using PzlEv.Modules.MasterData.Models;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Modules.MasterData.Services;

/// <summary>
/// „Struktura P1S (PZLPROD)” na ekranie webowym Słowniki – jak P1sStructureViewModel (WPF): drzewo LOG.WBS
/// Z_KAT_ZBIORCZA → Z_KATEGORIA → Z_OPIS → PROJORG → elementy (P1sTreeBuilder), tylko do odczytu, wczytywane przy pierwszym
/// otwarciu („Odśwież” – ponowny odczyt); szukanie po kodzie i opisie elementu (od 2 znaków, pierwsze 200 trafień).
/// <list type="bullet">
/// <item>P1s.Get – drzewo (refresh – ponowny odczyt z PZLPROD);</item>
/// <item>P1s.Search – elementy pasujące do frazy (etykieta „kod – opis”).</item>
/// </list>
/// </summary>
public sealed class P1sApi(IPzlProdSource? source)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "master-data");

    public const string NoPzlProd = "Brak połączenia z PZLPROD – dodaj sekcję PzlProd w pzl-ev.json (Environments.<Env>.PzlProd: Server, Database, Schema).";
    public const int SearchLimit = 200;

    private readonly object _lock = new();
    private IReadOnlyList<P1sElement>? _elements;
    private P1sTreeView? _tree;

    public void Register(BridgeRouter router)
    {
        router.Register<P1sGetRequest, P1sTreeView>("P1s.Get", (request, _) => Task.FromResult(Get(request.Refresh)));
        router.Register<P1sSearchRequest, IReadOnlyList<string>>("P1s.Search", (request, _) =>
        {
            lock (_lock)
                return Task.FromResult(Search(_elements ?? [], request.Text ?? ""));
        });
    }

    public P1sTreeView Get(bool refresh)
    {
        if (source is null)
            return new P1sTreeView(false, NoPzlProd, []);
        lock (_lock)
        {
            if (_tree is not null && !refresh)
                return _tree;
            try
            {
                var elements = source.Elements();
                _elements = elements;
                _tree = new P1sTreeView(true, $"{elements.Count} elementów LOG.WBS", P1sTreeBuilder.Build(elements).Select(View).ToList());
                return _tree;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Error(ex, "Struktura P1S – odczyt PZLPROD nieudany");
                return new P1sTreeView(false, $"Odczyt PZLPROD (LOG.WBS) nieudany: {ex.Message}", []);
            }
        }
    }

    /// <summary>Szukanie jak P1sStructureViewModel.Find: kod albo opis zawiera frazę (bez wielkości liter), wg kodu.</summary>
    public static IReadOnlyList<string> Search(IEnumerable<P1sElement> elements, string text)
    {
        text = text.Trim();
        if (text.Length < 2)
            return [];
        return elements
            .Where(e => e.WbsElement.Contains(text, StringComparison.OrdinalIgnoreCase) || e.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.WbsElement, StringComparer.Ordinal)
            .Take(SearchLimit)
            .Select(e => e.Label)
            .ToList();
    }

    public static P1sNodeView View(P1sNode node) => new(node.Title, node.IsGreyed, node.Children.Select(View).ToList());
}
