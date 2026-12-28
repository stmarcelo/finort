namespace Finort.Tests;

public class ExclusaoLancamentoTextoTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Theory]
    [InlineData("ExtratoConta.razor")]
    [InlineData("Lancamentos.razor")]
    [InlineData("FaturaConferencia.razor")]
    public void Tela_UsaDialogoCompartilhadoDeExclusao(string arquivo)
    {
        var pagina = FonteDoWebApp("Components", "Pages", arquivo);

        Assert.Contains("ExclusaoLancamentoDialogo.ConfirmarAsync", pagina);
        Assert.Contains("ResultadoExclusaoLancamento.TodosDoGrupo", pagina);
    }

    [Fact]
    public void DialogoCompartilhado_PerguntaSeApagaTodosOsNaoConfirmados()
    {
        var dialogo = FonteDoWebApp("Components", "Shared", "ExclusaoLancamentoDialogo.cs");

        Assert.Contains("Sim, apagar todos", dialogo);
        Assert.Contains("Não, apenas este", dialogo);
        Assert.Contains("TodosDoGrupo", dialogo);
        Assert.Contains("TemOutrosNaoConfirmadosNoGrupoAsync", dialogo);
    }
}
