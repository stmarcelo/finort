namespace Finort.Tests;

/// <summary>
/// O botão de voltar ao topo precisa funcionar em toda navegação: nada de script
/// inline (só executa no carregamento inicial da página) nem estado global sem
/// limpeza entre páginas.
/// </summary>
public class ScrollToTopTests
{
    private static string FonteDoWebApp(params string[] caminho)
    {
        var raiz = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet"));
        return File.ReadAllText(Path.Combine(new[] { raiz }.Concat(caminho).ToArray()));
    }

    [Fact]
    public void ScrollToTop_NaoUsaScriptInline()
    {
        var componente = FonteDoWebApp("Components", "Shared", "ScrollToTop.razor");

        Assert.DoesNotContain("<script", componente);
    }

    [Fact]
    public void ScrollToTop_LimpaInteropAoDesmontar()
    {
        var componente = FonteDoWebApp("Components", "Shared", "ScrollToTop.razor");

        Assert.Contains("DisposeAsync", componente);
        Assert.Contains("finortScrollToTopInterop.dispose", componente);
        Assert.Contains("_dotnetRef?.Dispose()", componente);
    }

    [Fact]
    public void ScrollToTop_InteropEmArquivoEstaticoComRegistroPorPagina()
    {
        var js = FonteDoWebApp("wwwroot", "scrollToTop.js");

        Assert.Contains("addEventListener('scroll'", js);
        // Registro por instância (e não um único callback global): a página que
        // sai remove o próprio registro sem derrubar as demais.
        Assert.Contains("callbacks", js);
        Assert.Contains("dispose", js);
    }
}
