using Finort.Data;
using Finort.Models.Configuration;
using Finort.Services;
using Microsoft.EntityFrameworkCore;

namespace Finort.Tests;

/// <summary>
/// Select components inicializam em paralelo no Blazor Server. Cada leitura de seleção
/// deve usar um contexto próprio, senão o EF lança "A second operation was started...".
/// </summary>
public class LeituraConcorrenteTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly string _arquivo;

    public LeituraConcorrenteTests()
    {
        (_db, _arquivo) = TestDbContext.Create();
        for (var i = 0; i < 100; i++)
            _db.Pessoas.Add(new Models.Financeiro.Pessoa { Nome = $"Pessoa {i}" });
        _db.SaveChanges();
    }

    [Fact]
    public async Task SelecaoLeitura_LeiturasConcorrentes_NaoLancaSegundaOperacao()
    {
        var service = new SelecaoLeituraService(new FabricaSqlite(_arquivo));

        var tarefas = Enumerable.Range(0, 12)
            .SelectMany(_ => new Task[]
            {
                service.PessoasAsync(),
                service.ContasAsync(),
                service.CartoesAsync(),
                service.CategoriasAsync(),
                service.ProjetosAtivosAsync()
            })
            .ToArray();

        await Task.WhenAll(tarefas);
    }

    [Fact]
    public async Task SelecaoLeitura_RetornaDados()
    {
        var service = new SelecaoLeituraService(new FabricaSqlite(_arquivo));

        var pessoas = await service.PessoasAsync();

        Assert.Equal(100, pessoas.Count);
    }

    private sealed class FabricaSqlite : IDbContextFactory<AppDbContext>
    {
        private readonly string _arquivo;
        public FabricaSqlite(string arquivo) => _arquivo = arquivo;

        public AppDbContext CreateDbContext()
        {
            var config = new DatabaseConfig
            {
                Provider = "Sqlite",
                Sqlite = new DatabaseConnectionSettings { ConnectionString = $"Data Source={_arquivo}" }
            };
            return new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(config));
        }
    }

    public void Dispose()
    {
        TestDbContext.Cleanup(_db, _arquivo);
    }
}
