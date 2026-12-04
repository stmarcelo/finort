namespace Finort.Tests;

/// <summary>
/// Ligações de texto da tela de configuração de banco: MySQL habilitado, overlay
/// com fases e erros completos via <c>DescritorErro</c>. Lê o .razor do projeto web
/// a partir da saída dos testes, como os demais testes de tela.
/// </summary>
public class ConfiguracoesBancoTelasTests
{
    private static string Pagina() => File.ReadAllText(Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "aspnet", "Components", "Pages", "Configuracoes.razor")));

    [Fact]
    public void RadioMySql_EstaHabilitado()
    {
        var pagina = Pagina();
        Assert.Contains("Value=\"@(\"MySql\")\">MySQL", pagina);
        Assert.DoesNotContain("Value=\"@(\"MySql\")\" Disabled", pagina);
    }

    [Fact]
    public void TrocarBanco_ForcaRenderAntesDoTrabalhoEUsaFases()
    {
        var pagina = Pagina();
        Assert.Contains("await Task.Yield()", pagina);
        Assert.Contains("_fase = \"Testando conexão...\"", pagina);
        Assert.Contains("_fase = \"Migrando e copiando dados...\"", pagina);
        Assert.Contains("@_fase", pagina);
        Assert.Contains("switch-overlay", pagina);
    }

    [Fact]
    public void BlocosCatch_UsamDescritorErro()
    {
        var pagina = Pagina();
        Assert.Contains("DescritorErro.Descrever", pagina);
        var ocorrencias = pagina.Split("DescritorErro.Descrever").Length - 1;
        Assert.Equal(5, ocorrencias);
        Assert.Contains("@using Finort.Services", pagina);
    }

    [Fact]
    public void MySql_UsaCamposSeparadosESenhaMascarada()
    {
        var pagina = Pagina();
        Assert.Contains("_mysqlServidor", pagina);
        Assert.Contains("_mysqlPorta", pagina);
        Assert.Contains("_mysqlBanco", pagina);
        Assert.Contains("_mysqlUsuario", pagina);
        Assert.Contains("_mysqlSenha", pagina);
        Assert.Contains("InputType=\"InputType.Password\"", pagina);
        Assert.DoesNotContain("Label=\"Connection string\"", pagina);
        Assert.Contains("MontarConnectionStringMySql", pagina);
    }
}
