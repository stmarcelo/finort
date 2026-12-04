namespace Finort.Tests;

/// <summary>Calendário e Fluxo podem demorar em MySQL remoto; as telas precisam mostrar
/// carregamento em vez de ficarem paradas.</summary>
public class CarregamentoTelasTests
{
    private static string Pagina(string nome) => File.ReadAllText(Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet", "Components", "Pages", nome)));

    [Fact]
    public void Calendario_MostraCarregamento()
    {
        var pagina = Pagina("Home.razor");
        Assert.Contains("_carregando", pagina);
        Assert.Contains("MudProgressLinear", pagina);
        Assert.Contains("await Task.Yield()", pagina);
    }

    [Fact]
    public void Fluxo_MostraCarregamento()
    {
        var pagina = Pagina("Fluxo.razor");
        Assert.Contains("_carregando", pagina);
        Assert.Contains("MudProgressLinear", pagina);
        Assert.Contains("await Task.Yield()", pagina);
    }
}
