using Finort.Data;
using Finort.Models.Configuration;
using Finort.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Finort.Tests;

public class DatabaseSwitchServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"cf-switch-{Guid.NewGuid():N}");
    private readonly AppDbContext _origem;
    private readonly string _destinoPath;

    public DatabaseSwitchServiceTests()
    {
        Directory.CreateDirectory(_dir);
        (_origem, _) = TestDbContext.Create();
        _destinoPath = Path.Combine(_dir, "destino.db");
    }

    private DatabaseConfig ConfigDestino() => new()
    {
        Provider = "Sqlite",
        Sqlite = new DatabaseConnectionSettings { ConnectionString = $"Data Source={_destinoPath}" }
    };

    private DatabaseSwitchService CriarServico(DatabaseConfigStore store)
        => new(_origem, store, NullLogger<DatabaseSwitchService>.Instance);

    [Fact]
    public async Task Executar_CopiaTodosDadosEDestinoZeradoAntes()
    {
        var pessoa = new Models.Financeiro.Pessoa { Nome = "Ana" };
        var conta = new Models.Financeiro.Conta { Nome = "Banco" };
        _origem.Pessoas.Add(pessoa);
        _origem.Contas.Add(conta);
        var projeto = new Models.Financeiro.Projeto
        {
            Descricao = "Reforma",
            Pessoa = pessoa,
            DataContratacao = new DateOnly(2026, 8, 25),
            ValorContratado = 1000m
        };
        _origem.Projetos.Add(projeto);
        _origem.Lancamentos.Add(new Models.Financeiro.Lancamento
        {
            Data = new DateOnly(2026, 8, 25),
            Tipo = Models.Financeiro.LancamentoTipo.Receita,
            Valor = 100m,
            Conta = conta,
            CategoriaId = _origem.Categorias.First(c => c.Nome == "Receita").Id,
            Projeto = projeto
        });
        _origem.SaveChanges();

        var destinoCfg = ConfigDestino();
        var destinoPre = new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(destinoCfg));
        new DatabaseMigrator(destinoPre, NullLogger<DatabaseMigrator>.Instance).Migrate();
        destinoPre.Pessoas.Add(new Models.Financeiro.Pessoa { Nome = "LIXO-PREEXISTENTE" });
        destinoPre.SaveChanges();
        destinoPre.Dispose();
        SqliteConnection.ClearAllPools();

        var dirStore = new DatabaseConfigStore(_dir);
        var svc = CriarServico(dirStore);
        await svc.ExecutarAsync(destinoCfg);

        var destino = new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(destinoCfg));
        Assert.Equal(1, await destino.Pessoas.CountAsync());
        Assert.Equal("Ana", (await destino.Pessoas.SingleAsync()).Nome);
        Assert.Equal(await _origem.Categorias.CountAsync(), await destino.Categorias.CountAsync());
        var projetoDestino = await destino.Projetos.SingleAsync();
        Assert.Equal("Reforma", projetoDestino.Descricao);
        Assert.Equal(pessoa.Id, projetoDestino.PessoaId);
        var lancamentoDestino = await destino.Lancamentos.SingleAsync();
        Assert.Equal(projetoDestino.Id, lancamentoDestino.ProjetoId);
        Assert.Equal("Sqlite", new DatabaseConfigStore(_dir).Get().Provider);
        destino.Dispose();

        Assert.Equal(1, _origem.Pessoas.Count());
    }

    [Fact]
    public async Task Executar_DestinoNuncaMigrado_CriaSchemaECopiaDados()
    {
        _origem.Pessoas.Add(new Models.Financeiro.Pessoa { Nome = "Bruno" });
        _origem.SaveChanges();

        var destinoCfg = ConfigDestino();
        var svc = CriarServico(new DatabaseConfigStore(_dir));
        await svc.ExecutarAsync(destinoCfg);

        var destino = new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(destinoCfg));
        Assert.Equal(1, await destino.Pessoas.CountAsync());
        Assert.Equal("Bruno", (await destino.Pessoas.SingleAsync()).Nome);
        Assert.Equal(await _origem.Categorias.CountAsync(), await destino.Categorias.CountAsync());
        destino.Dispose();

        Assert.Equal("Sqlite", new DatabaseConfigStore(_dir).Get().Provider);
    }

    private sealed class ServicoComFalhaNaCopia : DatabaseSwitchService
    {
        public ServicoComFalhaNaCopia(AppDbContext origem, DatabaseConfigStore store)
            : base(origem, store, NullLogger<DatabaseSwitchService>.Instance) { }

        protected override async Task CopiarDadosAsync(AppDbContext destino, bool ehMySql)
        {
            destino.Pessoas.Add(new Models.Financeiro.Pessoa { Nome = "PARCIAL" });
            await destino.SaveChangesAsync();
            throw new IOException("falha simulada durante a cópia");
        }
    }

    [Fact]
    public async Task Executar_FalhaNaCopia_FazRollbackEProviderInalterado()
    {
        var destinoCfg = ConfigDestino();
        var dirStore = new DatabaseConfigStore(_dir);
        var providerOriginal = dirStore.Get().Provider;
        var svc = new ServicoComFalhaNaCopia(_origem, dirStore);

        await Assert.ThrowsAnyAsync<IOException>(() => svc.ExecutarAsync(destinoCfg));

        var destino = new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(destinoCfg));
        Assert.Equal(0, await destino.Pessoas.CountAsync());
        Assert.Equal(0, await destino.Configuracoes.CountAsync());
        destino.Dispose();

        Assert.Equal(providerOriginal, dirStore.Get().Provider);
    }

    [Fact]
    public async Task TestarConexao_SqliteValida_NaoLanca()
    {
        var svc = CriarServico(new DatabaseConfigStore(_dir));
        await svc.TestarConexaoAsync(ConfigDestino());
    }

    [Fact]
    public async Task Executar_FalhaSaveChanges_MensagemIncluiEntidadeTabelaEInner()
    {
        _origem.Pessoas.Add(new Models.Financeiro.Pessoa { Nome = "Ana" });
        _origem.SaveChanges();

        var destinoCfg = ConfigDestino();
        var destinoPre = new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(destinoCfg));
        new DatabaseMigrator(destinoPre, NullLogger<DatabaseMigrator>.Instance).Migrate();
        await using (var cmd = destinoPre.Database.GetDbConnection().CreateCommand())
        {
            if (cmd.Connection!.State != System.Data.ConnectionState.Open) cmd.Connection.Open();
            cmd.CommandText = "CREATE TRIGGER falha_pessoas BEFORE INSERT ON Pessoas "
                            + "BEGIN SELECT RAISE(ABORT, 'FALHA_DE_PROVA'); END;";
            cmd.ExecuteNonQuery();
        }
        destinoPre.Dispose();
        SqliteConnection.ClearAllPools();

        var svc = CriarServico(new DatabaseConfigStore(_dir));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => svc.ExecutarAsync(destinoCfg));

        var contextual = Assert.IsType<InvalidOperationException>(ex);
        Assert.StartsWith("Falha ao copiar Pessoa (Pessoas) no provedor ", contextual.Message);
        Assert.Contains("Pessoa", ex.Message);
        Assert.Contains("Pessoas", ex.Message);
        Assert.Contains("Sqlite", ex.Message);
        Assert.Contains("FALHA_DE_PROVA", ex.Message);

        var inner = ex.InnerException;
        while (inner is not null && !inner.Message.Contains("FALHA_DE_PROVA"))
            inner = inner.InnerException;
        Assert.NotNull(inner);
    }

    [Fact]
    public async Task Executar_CopiaTodasAsEntidadesDoModeloSemListaHardcoded()
    {
        var pessoa = new Models.Financeiro.Pessoa { Nome = "Ana" };
        _origem.Pessoas.Add(pessoa);
        _origem.Lembretes.Add(new Models.Financeiro.Lembrete
        {
            Pessoa = pessoa,
            Texto = "Lembrete de teste",
            Data = new DateOnly(2026, 12, 3)
        });
        _origem.Projetos.Add(new Models.Financeiro.Projeto
        {
            Descricao = "Projeto de teste",
            Pessoa = pessoa,
            DataContratacao = new DateOnly(2026, 12, 1),
            ValorContratado = 10m
        });
        _origem.SaveChanges();
        Assert.Equal(1, _origem.Lembretes.Count());

        var destinoCfg = ConfigDestino();
        await CriarServico(new DatabaseConfigStore(_dir)).ExecutarAsync(destinoCfg);

        using var destino = new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(destinoCfg));

        var entidadesVerificadas = new List<string>();
        foreach (var entityType in _origem.Model.GetEntityTypes())
        {
            var tabela = entityType.GetTableName();
            if (string.IsNullOrEmpty(tabela)) continue;

            var metodo = typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!
                .MakeGenericMethod(entityType.ClrType);
            var origemQuery = (IQueryable)metodo.Invoke(_origem, null)!;
            var destinoQuery = (IQueryable)metodo.Invoke(destino, null)!;
            var totalOrigem = Contar(origemQuery);
            var totalDestino = Contar(destinoQuery);

            Assert.True(totalOrigem == totalDestino,
                $"Entidade {entityType.DisplayName()} (tabela {tabela}): " +
                $"origem={totalOrigem}, destino={totalDestino}.");
            entidadesVerificadas.Add(tabela);
        }

        // Garante que a verificação não passou vazia e que as tabelas com dados
        // de fato foram conferidas, inclusive as de zero linhas.
        Assert.NotEmpty(entidadesVerificadas);
        Assert.Contains("Lembretes", entidadesVerificadas);
        Assert.Equal(1, destino.Set<Models.Financeiro.Lembrete>().Count());
    }

    [Fact]
    public void DescobrirEntidades_RetornaTodasAsEntidadesComNomeDeTabela()
    {
        var esperadas = _origem.Model.GetEntityTypes()
            .Where(e => !string.IsNullOrEmpty(e.GetTableName()))
            .Select(e => (Entidade: e.DisplayName(), Tabela: e.GetTableName()))
            .OrderBy(t => t.Entidade, StringComparer.Ordinal)
            .ToList();

        var obtidas = DatabaseSwitchService.DescobrirEntidades(_origem.Model)
            .Select(e => (Entidade: e.DisplayName(), Tabela: e.GetTableName()))
            .OrderBy(t => t.Entidade, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(esperadas);
        Assert.Equal(esperadas, obtidas);
    }

    private static int Contar(IQueryable query)
    {
        var metodo = typeof(DatabaseSwitchServiceTests)
            .GetMethod(nameof(ContarGenerico),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(query.ElementType);
        return (int)metodo.Invoke(null, new object[] { query })!;
    }

    private static int ContarGenerico<T>(IQueryable query) => ((IQueryable<T>)query).Count();

    public void Dispose()
    {
        _origem.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }
}
