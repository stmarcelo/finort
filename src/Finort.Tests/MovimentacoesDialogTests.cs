namespace Finort.Tests;

public class MovimentacoesDialogTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Fact]
    public void HistoricoDeMovimentacoes_TemScrollHorizontal()
    {
        var dialog = FonteDoWebApp("Components", "Dialogs", "MovimentacoesDialog.razor");
        var css = FonteDoWebApp("wwwroot", "app.css");

        Assert.Contains("movimentacoes-scroll", dialog);
        Assert.Contains(".movimentacoes-scroll", css);
        Assert.Contains("overflow-x: auto", css);
        Assert.Contains("overflow-y: auto", css);
        Assert.Contains("max-height: 60vh", css);
        Assert.Contains("min-width: max-content", css);
    }
}
