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

    [Fact]
    public async Task Lancamento_EditadoEmOutroContexto_ListagemRecarregaValorAtualizado()
    {
        var categoria = _db.Categorias.First();
        var conta = _db.Contas.Single();
        var lancamento = new Models.Financeiro.Lancamento
        {
            Data = new DateOnly(2026, 12, 5),
            Tipo = Models.Financeiro.LancamentoTipo.Despesa,
            Valor = -100m,
            ContaId = conta.Id,
            CategoriaId = categoria.Id
        };
        _db.Lancamentos.Add(lancamento);
        await _db.SaveChangesAsync();

        await using var pagina = NovoContexto();
        var svcPagina = new LancamentoService(pagina);
        var antes = (await svcPagina.ListarAsync(mes: 12, ano: 2026))
            .Single(l => l.Id == lancamento.Id);
        Assert.Equal(-100m, antes.Valor);

        await using var dialogo = NovoContexto();
        var svcDialogo = new LancamentoService(dialogo);
        await svcDialogo.AtualizarValorAsync(lancamento.Id, 250m);

        var depois = (await svcPagina.ListarAsync(mes: 12, ano: 2026))
            .Single(l => l.Id == lancamento.Id);
        Assert.Equal(-250m, depois.Valor);
    }

    [Fact]
    public async Task Provisao_EditadaEmOutroContexto_ListagemRecarregaCartaoAtualizado()
    {
        var cartaoAntigo = new Models.Financeiro.CartaoCredito
        {
            Banco = "Antigo", Ultimos4Digitos = "1111", MelhorDiaCompra = 5,
            DiaVencimento = 10, Limite = 1000m, Ativo = true
        };
        var cartaoNovo = new Models.Financeiro.CartaoCredito
        {
            Banco = "Novo", Ultimos4Digitos = "2222", MelhorDiaCompra = 5,
            DiaVencimento = 10, Limite = 1000m, Ativo = true
        };
        _db.CartoesCredito.AddRange(cartaoAntigo, cartaoNovo);
        var categoria = _db.Categorias.First();
        var provisao = new Models.Financeiro.Provisao
        {
            Onde = Models.Financeiro.ProvisaoOnde.DebitoCartao,
            Frequencia = Models.Financeiro.ProvisaoFrequencia.Mensal,
            Dia = 10,
            Valor = 100m,
            CartaoCreditoId = cartaoAntigo.Id,
            CategoriaId = categoria.Id
        };
        _db.Provisoes.Add(provisao);
        await _db.SaveChangesAsync();

        await using var pagina = NovoContexto();
        var svcPagina = new ProvisaoService(pagina);
        var carregada = (await svcPagina.ListarAsync()).Single(p => p.Id == provisao.Id);
        Assert.Equal(cartaoAntigo.Id, carregada.CartaoCreditoId);

        await using var dialogo = NovoContexto();
        var svcDialogo = new ProvisaoService(dialogo);
        var dados = new Models.Financeiro.Provisao
        {
            Onde = Models.Financeiro.ProvisaoOnde.DebitoCartao,
            Frequencia = Models.Financeiro.ProvisaoFrequencia.Mensal,
            Dia = 10,
            Valor = 100m,
            CartaoCreditoId = cartaoNovo.Id,
            CategoriaId = categoria.Id
        };
        await svcDialogo.AtualizarAsync(carregada, dados);

        var recarregada = (await svcPagina.ListarAsync()).Single(p => p.Id == provisao.Id);
        Assert.Equal(cartaoNovo.Id, recarregada.CartaoCreditoId);
        Assert.Equal("Novo", recarregada.CartaoCredito?.Banco);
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
