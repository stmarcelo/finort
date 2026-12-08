using Finort.Data;
using Finort.Models.Configuration;
using Finort.Models.Financeiro;
using Finort.Services;
using Microsoft.EntityFrameworkCore;

namespace Finort.Tests;

/// <summary>
/// Fatura e extrato leem por um contexto (serviço da tela) e gravam por outro
/// (LancamentoService). Depois de alternar "Confirmado", a releitura da tela precisa
/// enxergar o valor novo do banco, e não a entidade antiga rastreada pelo contexto de leitura.
/// </summary>
public class ConfirmacaoAtualizaLeituraTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly string _arquivo;
    private readonly Conta _conta;
    private readonly CartaoCredito _cartao;

    public ConfirmacaoAtualizaLeituraTests()
    {
        (_db, _arquivo) = TestDbContext.Create();
        _conta = new Conta { Nome = "Conta" };
        _db.Contas.Add(_conta);
        _cartao = new CartaoCredito
        {
            Banco = "Nubank",
            Ultimos4Digitos = "1234",
            MelhorDiaCompra = 5,
            DiaVencimento = 10,
            Limite = 5000m,
            Ativo = true,
            ContaId = _conta.Id
        };
        _db.CartoesCredito.Add(_cartao);
        _db.SaveChanges();
    }

    [Fact]
    public async Task Fatura_AlternarConfirmadoEmOutroContexto_ReleituraJaVemAtualizada()
    {
        await using var leitura = NovoContexto();
        await using var escrita = NovoContexto();
        var categoria = await escrita.Categorias.FirstAsync(c => c.Nome == "Receita");
        var criados = await new LancamentoService(escrita).CriarDespesaCartaoAsync(
            _cartao.Id, new DateOnly(2026, 8, 6), 50m, categoria.Id, null, null, null, null, null);
        var alvo = criados[0];
        var vencimento = alvo.DataVencimentoCartao ?? alvo.Data;

        var faturaLeitura = new FaturaService(leitura);
        var antes = await faturaLeitura.ObterLancamentosAsync(_cartao.Id, vencimento, vencimento);
        Assert.False(Assert.Single(antes).Confirmado);

        await new LancamentoService(escrita).AlternarConfirmadoAsync(alvo.Id);

        var depois = await faturaLeitura.ObterLancamentosAsync(_cartao.Id, vencimento, vencimento);
        Assert.True(Assert.Single(depois).Confirmado);
    }

    [Fact]
    public async Task Extrato_AlternarConfirmadoEmOutroContexto_ReleituraJaVemAtualizada()
    {
        await using var leitura = NovoContexto();
        await using var escrita = NovoContexto();
        var categoria = await escrita.Categorias.FirstAsync(c => c.Nome == "Receita");
        var lancamento = await new LancamentoService(escrita).CriarDespesaAsync(
            _conta.Id, new DateOnly(2026, 8, 6), 30m, categoria.Id, null, null);

        var extratoLeitura = new ExtratoContaService(leitura, new FaturaService(leitura));
        var antes = await extratoLeitura.ObterAsync(_conta.Id, 2026, 8);
        Assert.False(Assert.Single(antes.Lancamentos, l => l.Id == lancamento.Id).Confirmado);

        await new LancamentoService(escrita).AlternarConfirmadoAsync(lancamento.Id);

        var depois = await extratoLeitura.ObterAsync(_conta.Id, 2026, 8);
        Assert.True(Assert.Single(depois.Lancamentos, l => l.Id == lancamento.Id).Confirmado);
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
