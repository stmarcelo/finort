using Finort.Data;
using Finort.Models.Configuration;
using Finort.Services;

namespace Finort.Tests;

/// <summary>Cada componente/serviço tem o próprio DbContext. A entidade editada vem de
/// outro contexto (página → dialog); o serviço deve anexá-la antes de salvar.</summary>
public class EdicaoContextosSeparadosTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly string _arquivo;

    public EdicaoContextosSeparadosTests()
    {
        (_db, _arquivo) = TestDbContext.Create();
        _db.Pessoas.Add(new Models.Financeiro.Pessoa { Nome = "Ana" });
        _db.Contas.Add(new Models.Financeiro.Conta { Nome = "Banco" });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Pessoa_EditadaEmOutroContexto_Persiste()
    {
        await using var pagina = NovoContexto();
        var svcPagina = new PessoaService(pagina);
        var pessoa = (await svcPagina.ListarAsync()).Single();

        await using var dialogo = NovoContexto();
        var svcDialogo = new PessoaService(dialogo);
        await svcDialogo.AtualizarAsync(pessoa, "Ana Editada", "#000000", null);

        await using var verificacao = NovoContexto();
        var atual = await verificacao.Pessoas.FindAsync(pessoa.Id);
        Assert.Equal("Ana Editada", atual!.Nome);
    }

    [Fact]
    public async Task Conta_EditadaEmOutroContexto_Persiste()
    {
        await using var pagina = NovoContexto();
        var svcPagina = new ContaService(pagina);
        var conta = (await svcPagina.ListarAsync()).Single();

        await using var dialogo = NovoContexto();
        var svcDialogo = new ContaService(dialogo);
        await svcDialogo.AtualizarAsync(conta, "Banco Editado", null, null, null);

        await using var verificacao = NovoContexto();
        var atual = await verificacao.Contas.FindAsync(conta.Id);
        Assert.Equal("Banco Editado", atual!.Nome);
    }

    private AppDbContext NovoContexto()
    {
        var config = new DatabaseConfig
        {
            Provider = "Sqlite",
            Sqlite = new DatabaseConnectionSettings { ConnectionString = $"Data Source={_arquivo}" }
        };
        return new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(config));
    }

    public void Dispose() => TestDbContext.Cleanup(_db, _arquivo);
}
