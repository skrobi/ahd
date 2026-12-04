using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Shared.Web;

/// <summary>Zasoby ekranów webowych z exe (WebAssets): ścieżki adresu, typy MIME, brak wyjścia poza listę zasobów.</summary>
public class WebAssetsTests
{
    [Theory]
    [InlineData("/", "index.html")]
    [InlineData("/index.html", "index.html")]
    [InlineData("/assets/index-abc.js?v=1", "assets/index-abc.js")]
    [InlineData("/assets/style.css#x", "assets/style.css")]
    [InlineData("/assets/a%20b.css", "assets/a b.css")]
    public void Normalize_maps_url_path_to_resource_key(string path, string key) =>
        Assert.Equal(key, WebAssets.Normalize(path));

    [Theory]
    [InlineData("/../secret.txt")]
    [InlineData("/assets/../../x")]
    [InlineData("/assets/%2e%2e/x")]
    [InlineData("/assets//x.js")]
    [InlineData("/C:/Windows/win.ini")]
    [InlineData("/assets\\..\\x")]
    public void Normalize_rejects_paths_outside_assets(string path) =>
        Assert.Null(WebAssets.Normalize(path));

    [Theory]
    [InlineData("/assets/x.js", "text/javascript; charset=utf-8")]
    [InlineData("/assets/x.css", "text/css; charset=utf-8")]
    [InlineData("/", "text/html; charset=utf-8")]
    [InlineData("/x.svg", "image/svg+xml")]
    [InlineData("/x.exe", "application/octet-stream")]
    public void ContentType_by_extension(string path, string type) =>
        Assert.Equal(type, WebAssets.ContentType(path));

    [Fact]
    public void Assembly_without_web_resources_is_not_available()
    {
        var assets = new WebAssets(typeof(WebAssetsTests).Assembly);

        Assert.False(assets.Available);
        Assert.Null(assets.Open("/index.html", out _));
    }
}
