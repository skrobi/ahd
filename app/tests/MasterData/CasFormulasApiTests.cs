using PzlEv.Modules.MasterData.Services;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.MasterData;

/// <summary>
/// Ekran webowy Słowniki – „Formuły narzutów CAS” (CasFormulasApi: pola macierzy, problemy jak okno WPF) i „Struktura P1S”
/// (P1sApi: drzewo, szukanie, brak PZLPROD). Zapis formuł – DictionaryService (testy słowników).
/// </summary>
public class CasFormulasApiTests
{
    private static readonly IReadOnlyList<CasBurden.Pool> Pools = [new(1, "Fringe", 1, false), new(2, "Overhead", 2, false), new(3, "G&A", 3, true)];

    private static IReadOnlyList<CasFormula.Token> F(string text) => CasFormula.Parse(text)!;

    [Fact]
    public void Pola_grupy_formula_do_czytania_i_brak_problemu()
    {
        var cells = CasFormulasApi.Cells(new Dictionary<long, IReadOnlyList<CasFormula.Token>> { [1] = F("base * r:1"), [2] = F("( base + p:1 ) * r:2") }, Pools);
        Assert.Equal([1L, 2L], cells.Select(c => c.Pool));
        Assert.Equal(["base", "*", "r:1"], cells[0].Tokens);
        Assert.Equal("Base cost elements × wskaźnik Fringe", cells[0].Readable);
        Assert.Equal("(Base cost elements + Fringe) × wskaźnik Overhead", cells[1].Readable);
        Assert.All(cells, c => Assert.Null(c.Problem));
    }

    [Fact]
    public void Zapetlenie_narzut_wlasny_i_bledna_budowa()
    {
        var cells = CasFormulasApi.Cells(new Dictionary<long, IReadOnlyList<CasFormula.Token>>
        {
            [1] = F("base * r:1 + p:2"),
            [2] = F("p:1 * r:2"),
            [3] = F("base + p:3"),
        }, Pools);
        Assert.Equal(CasFormulasApi.Cycle, cells[0].Problem);
        Assert.Equal(CasFormulasApi.Cycle, cells[1].Problem);
        Assert.Contains("nie może zależeć od niego samego", cells[2].Problem);

        var bad = CasFormulasApi.Cells(new Dictionary<long, IReadOnlyList<CasFormula.Token>> { [1] = F("base *"), [2] = F(""), [3] = F("base * r:99") }, Pools);
        Assert.Contains("kończyć się operatorem", bad[0].Problem);
        Assert.Contains("pusta", bad[1].Problem);
        Assert.Contains("usunięta", bad[2].Problem);
    }

    [Fact]
    public void Formuly_puli_usunietej_ze_slownika_nie_sa_polami_macierzy()
    {
        var cells = CasFormulasApi.Cells(new Dictionary<long, IReadOnlyList<CasFormula.Token>> { [9] = F("base") }, Pools);
        Assert.Empty(cells);
    }

    [Fact]
    public void Nieznany_klocek_to_blad_parametrow()
    {
        Assert.Equal(3, CasFormulasApi.Parse(["base", "*", "r:2"]).Count);
        Assert.Empty(CasFormulasApi.Parse([]));
        var ex = Assert.Throws<BridgeException>(() => CasFormulasApi.Parse(["base", "x"]));
        Assert.Equal(BridgeErrorCodes.InvalidParams, ex.Code);
        Assert.Throws<BridgeException>(() => CasFormulasApi.Parse(["base * r:1"]));   // klocek ze spacją – nie jeden klocek
    }

    [Fact]
    public void Macierz_grupy_wg_nazwy_i_komunikat_braku_grup()
    {
        var groups = new List<CasBurden.Group>
        {
            new(20, "Zespół B", null, new Dictionary<long, IReadOnlyList<CasFormula.Token>> { [1] = F("base * r:1") }),
            new(10, "Administracja", "opis", new Dictionary<long, IReadOnlyList<CasFormula.Token>>()),
        };
        var view = CasFormulasApi.View(Pools, groups, "");
        Assert.Equal(["Administracja", "Zespół B"], view.Groups.Select(g => g.Name));
        Assert.Equal("", view.Groups[1].Description);
        Assert.True(view.Pools[2].IsFccom);
        Assert.Equal("", view.Message);
        Assert.Contains("Brak grup", CasFormulasApi.View(Pools, [], "").Message);
    }

    private sealed class FakePzlProd(IReadOnlyList<P1sElement> elements) : IPzlProdSource
    {
        public int Reads { get; private set; }
        public IReadOnlyList<P1sElement> Elements() { Reads++; return elements; }
        public IReadOnlyList<P1sGroup> Groups() => [];
        public PzlProdCheck Check() => throw new NotSupportedException();
        public IReadOnlyList<ProductionValues> Production(IReadOnlyCollection<string> pspnrs, IReadOnlyCollection<VirtualRule> rules, ProductionParameters parameters) =>
            throw new NotSupportedException();
    }

    [Fact]
    public void Struktura_P1S_odczyt_raz_odswiez_i_szukanie()
    {
        var source = new FakePzlProd(P1sSample.Elements);
        var api = new P1sApi(source);
        var tree = api.Get(refresh: false);
        Assert.True(tree.Available);
        Assert.Equal($"{P1sSample.Elements.Count} elementów LOG.WBS", tree.Message);
        Assert.NotEmpty(tree.Tree);
        api.Get(refresh: false);
        Assert.Equal(1, source.Reads);
        api.Get(refresh: true);
        Assert.Equal(2, source.Reads);

        var first = P1sSample.Elements[0];
        var found = P1sApi.Search(P1sSample.Elements, first.WbsElement);
        Assert.Contains(first.Label, found);
        Assert.Empty(P1sApi.Search(P1sSample.Elements, "x"));   // od 2 znaków
    }

    [Fact]
    public void Struktura_P1S_bez_PZLPROD()
    {
        var tree = new P1sApi(null).Get(refresh: false);
        Assert.False(tree.Available);
        Assert.Equal(P1sApi.NoPzlProd, tree.Message);
    }
}
