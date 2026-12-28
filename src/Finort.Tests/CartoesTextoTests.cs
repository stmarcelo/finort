namespace Finort.Tests;

public class CartoesTextoTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Fact]
    public void Cartoes_MostraTotalUtilizadoEDisponivelDeFormaDiscreta()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "Cartoes.razor");

        Assert.Contains("Total nos cartões", pagina);
        Assert.Contains("TotalUtilizado", pagina);
        Assert.Contains("TotalDisponivel", pagina);
        Assert.Contains("Typo.caption", pagina);
    }

    [Fact]
    public void Cartoes_MostraTotalFechadoEAbertoDoMesAtual()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "Cartoes.razor");

        Assert.Contains("Mês atual", pagina);
        Assert.Contains("ObterTotaisMesAsync", pagina);
        Assert.Contains("_totalFechadoMes", pagina);
        Assert.Contains("_totalAbertoMes", pagina);
    }
}
