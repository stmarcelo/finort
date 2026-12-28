namespace Finort.Tests;

public class ContasTextoTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Fact]
    public void Contas_MostraSaldoTotalRealEPrevistoDeFormaDiscreta()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "Contas.razor");

        Assert.Contains("Total nas contas", pagina);
        Assert.Contains("TotalReal", pagina);
        Assert.Contains("TotalPrevisto", pagina);
        Assert.Contains("Typo.caption", pagina);
    }
}
