namespace Finort.Tests;

public class MobileUxTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Fact]
    public void Lancamentos_TemRotulosNasCelulasMobile()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "Lancamentos.razor");

        Assert.Contains("DataLabel=\"Data\"", pagina);
        Assert.Contains("DataLabel=\"Valor\"", pagina);
        Assert.Contains("DataLabel=\"Confirmado\"", pagina);
        Assert.Contains("DataLabel=\"Ações\"", pagina);
        Assert.Contains("HideSmall", pagina);
    }

    [Fact]
    public void Provisoes_TemRotulosNasCelulasMobile()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "Provisoes.razor");

        Assert.Contains("DataLabel=\"Onde\"", pagina);
        Assert.Contains("DataLabel=\"Destino\"", pagina);
        Assert.Contains("DataLabel=\"Valor\"", pagina);
        Assert.Contains("DataLabel=\"Ações\"", pagina);
    }

    [Fact]
    public void FecharMes_TemEspacamentoEntreLinhasMobile()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "FecharMes.razor");
        var css = FonteDoWebApp("wwwroot", "app.css");

        Assert.Contains("fechar-mes-grid", pagina);
        Assert.Contains(".mud-table.fechar-mes-grid", css);
        Assert.Contains("margin-bottom: 10px", css);
    }

    [Fact]
    public void Botoes_NaoQuebramTexto()
    {
        var css = FonteDoWebApp("wwwroot", "app.css");
        var inicio = css.IndexOf(".mud-button-root {", StringComparison.Ordinal);
        Assert.True(inicio >= 0);
        var fim = css.IndexOf('}', inicio);
        var bloco = css[inicio..fim];

        Assert.Contains("white-space: nowrap", bloco);
    }

    [Fact]
    public void CabecalhosMobile_NaoEstouram()
    {
        var contas = FonteDoWebApp("Components", "Pages", "Contas.razor");
        var investimentos = FonteDoWebApp("Components", "Pages", "Investimentos.razor");
        var fecharMes = FonteDoWebApp("Components", "Pages", "FecharMes.razor");
        var extrato = FonteDoWebApp("Components", "Pages", "ExtratoConta.razor");
        var fatura = FonteDoWebApp("Components", "Pages", "FaturaConferencia.razor");
        var css = FonteDoWebApp("wwwroot", "app.css");

        Assert.Contains("page-toolbar", contas);
        Assert.Contains("page-toolbar", investimentos);
        Assert.Contains("fechar-mes-header", fecharMes);
        Assert.Contains("fechar-mes-nav", fecharMes);
        Assert.Contains("page-toolbar page-toolbar-detail", extrato);
        Assert.Contains("page-toolbar-actions", extrato);
        Assert.Contains("page-toolbar page-toolbar-detail", fatura);
        Assert.Contains(".mud-toolbar.page-toolbar", css);
        Assert.Contains(".fechar-mes-nav", css);
    }

    [Fact]
    public void Menu_MantemApenasUmGrupoExpandido()
    {
        var layout = FonteDoWebApp("Components", "Layout", "MainLayout.razor");

        Assert.Contains("_grupoExpandido", layout);
        Assert.Contains("OnGrupoExpandidoChanged", layout);
    }

    [Fact]
    public void Menu_Mobile_LiberaScrollDentroDoGrupoExpandido()
    {
        var css = FonteDoWebApp("wwwroot", "app.css");

        Assert.Contains(".mud-navgroup-collapse .mud-collapse-wrapper", css);
        Assert.Contains(".mud-navgroup-collapse .mud-navmenu", css);
        Assert.Contains("overflow: visible", css);
    }
}
