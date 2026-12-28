namespace Finort.Tests;

/// <summary>
/// Regras de tela do extrato da conta. O conteúdo vem do .razor do projeto web,
/// a mesma técnica dos testes de fatura.
/// </summary>
public class ExtratoContaTextoTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Fact]
    public void Extrato_TemBotaoMarcarDesmarcarTodos()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "ExtratoConta.razor");

        Assert.Contains("AlternarTodosConfirmadosAsync", pagina);
        Assert.Contains("Confirmar todos", pagina);
        Assert.Contains("Desconfirmar todos", pagina);
    }

    [Fact]
    public void Extrato_PerguntaAntesDeExcluirLancamentoComRepeticao()
    {
        var pagina = FonteDoWebApp("Components", "Pages", "ExtratoConta.razor");

        Assert.Contains("ParcelamentoId.HasValue", pagina);
        Assert.Contains("RecorrenciaId.HasValue", pagina);
        Assert.Contains("Sim, apagar todos", pagina);
        Assert.Contains("ExcluirAsync(lancamento.Id, excluirTodos)", pagina);
    }
}
