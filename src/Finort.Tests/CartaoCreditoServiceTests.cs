using Finort.Data;
using Finort.Models.Financeiro;
using Finort.Services;

namespace Finort.Tests;

public class CartaoCreditoServiceTests
{
    private static async Task<(AppDbContext Db, string File, CartaoCreditoService Service, Conta Conta)> SetupAsync()
    {
        var (db, file) = TestDbContext.Create();
        var contaService = new ContaService(db);
        var conta = await contaService.CriarAsync("Conta pagamento", null, null, null);
        return (db, file, new CartaoCreditoService(db), conta);
    }

    [Fact]
    public async Task CriarAsync_PersisteEPodeListar()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);

            var carregado = Assert.Single(await service.ListarAsync());
            Assert.Equal(cartao.Id, carregado.Id);
            Assert.Equal("Nubank", carregado.Banco);
            Assert.Equal("1234", carregado.Ultimos4Digitos);
            Assert.True(carregado.Ativo);
            Assert.Equal(conta.Id, carregado.ContaId);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public async Task CriarAsync_DiaInvalido_LancaArgumento(int diaInvalido)
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            await Assert.ThrowsAsync<ArgumentException>(
                () => service.CriarAsync("X", "1234", diaInvalido, 10, 100m, conta.Id));
            await Assert.ThrowsAsync<ArgumentException>(
                () => service.CriarAsync("X", "1234", 5, diaInvalido, 100m, conta.Id));
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Theory]
    // compra dia 1 < melhorDia 5 → vencimento neste mês
    [InlineData("2026-08-01", 2026, 8, 10)]
    // compra dia 5 = melhorDia 5 → abre novo ciclo, vencimento mês+1
    [InlineData("2026-08-05", 2026, 9, 10)]
    // compra dia 6 >= melhorDia 5 → vencimento mês+1
    [InlineData("2026-08-06", 2026, 9, 10)]
    public void CalcularVencimento_UsaMelhorDiaEVencimento(
        string compra, int anoEsperado, int mesEsperado, int diaEsperado)
    {
        var cartao = new CartaoCredito { MelhorDiaCompra = 5, DiaVencimento = 10 };

        var vencimento = CartaoCreditoService.CalcularVencimento(cartao, DateOnly.Parse(compra));

        Assert.Equal(new DateOnly(anoEsperado, mesEsperado, diaEsperado), vencimento);
    }

    [Fact]
    public void CalcularVencimento_DiaMaiorQueOMes_ClampaUltimoDia()
    {
        var cartao = new CartaoCredito { MelhorDiaCompra = 1, DiaVencimento = 31 };

        // compra 02/12/2025 (dia >= melhorDia 1) → ciclo dez/2025, vencimento 31/12/2025
        var vencimento = CartaoCreditoService.CalcularVencimento(cartao, new DateOnly(2025, 12, 2));

        Assert.Equal(new DateOnly(2025, 12, 31), vencimento);
    }

    [Fact]
    public async Task ExcluirAsync_ComLancamento_LancaExcecao()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("X", "1234", 5, 10, 100m, conta.Id);
            var renda = db.Categorias.First(c => c.Nome == "Receita");
            db.Lancamentos.Add(new Lancamento
            {
                Data = new DateOnly(2026, 8, 10),
                Tipo = LancamentoTipo.Despesa,
                Valor = -50m,
                CartaoCreditoId = cartao.Id,
                CategoriaId = renda.Id
            });
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExcluirAsync(cartao.Id));
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ExcluirAsync_ComProvisaoVinculada_LancaExcecao()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("X", "1234", 5, 10, 100m, conta.Id);
            db.Provisoes.Add(new Provisao
            {
                Onde = ProvisaoOnde.DebitoCartao,
                Frequencia = ProvisaoFrequencia.Mensal,
                Dia = 10,
                Valor = 100m,
                ValorVariante = false,
                CartaoCreditoId = cartao.Id,
                CategoriaId = db.Categorias.First(c => c.Nome == "Receita").Id
            });
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExcluirAsync(cartao.Id));
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task AtivarAsync_AlternaFlag()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("X", "1234", 5, 10, 100m, conta.Id);

            await service.AtivarAsync(cartao.Id, false);

            Assert.False((await service.ObterAsync(cartao.Id))!.Ativo);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public void CalcularVencimento_DiaCompraMaiorQueVencimento_VaiProMesSeguinte()
    {
        var cartao = new CartaoCredito { MelhorDiaCompra = 20, DiaVencimento = 10 };
        var dataCompra = new DateOnly(2026, 9, 12);

        var resultado = CartaoCreditoService.CalcularVencimento(cartao, dataCompra);

        Assert.Equal(new DateOnly(2026, 10, 10), resultado);
    }

    [Fact]
    public void CalcularVencimento_DiaCompraMenorQueAmbos_VaiProMesSeguinte()
    {
        var cartao = new CartaoCredito { MelhorDiaCompra = 15, DiaVencimento = 10 };
        var dataCompra = new DateOnly(2026, 9, 5);

        var resultado = CartaoCreditoService.CalcularVencimento(cartao, dataCompra);

        // ciclo 15/08–14/09 com vencimento dia 10 < melhor dia → +1 mês = 10/10
        Assert.Equal(new DateOnly(2026, 10, 10), resultado);
    }

    [Fact]
    public void CalcularVencimento_DiaCompraMaiorQueMelhorDia_VaiProMesSeguinte()
    {
        var cartao = new CartaoCredito { MelhorDiaCompra = 15, DiaVencimento = 10 };
        var dataCompra = new DateOnly(2026, 9, 18);

        var resultado = CartaoCreditoService.CalcularVencimento(cartao, dataCompra);

        // 18 >= 15 (MelhorDiaCompra) → mês+2
        Assert.Equal(new DateOnly(2026, 11, 10), resultado);
    }

    [Theory]
    // MelhorDiaCompra=27, DiaVencimento=4
    // compra 26/05: 26 < 27 e 26 > 4 → mês+1 = 04/06
    [InlineData("2026-05-26", 2026, 6, 4)]
    // compra 27/05: 27 >= 27 → mês+2 = 04/07
    [InlineData("2026-05-27", 2026, 7, 4)]
    // compra 28/05: 28 >= 27 → mês+2 = 04/07
    [InlineData("2026-05-28", 2026, 7, 4)]
    // compra 26/06: 26 < 27 e 26 > 4 → mês+1 = 04/07
    [InlineData("2026-06-26", 2026, 7, 4)]
    // compra 27/06: 27 >= 27 → mês+2 = 04/08
    [InlineData("2026-06-27", 2026, 8, 4)]
    public void CalcularVencimento_CicloCompleto_MelhorDia27_Vencimento4(
        string compra, int anoEsperado, int mesEsperado, int diaEsperado)
    {
        var cartao = new CartaoCredito { MelhorDiaCompra = 27, DiaVencimento = 4 };

        var vencimento = CartaoCreditoService.CalcularVencimento(cartao, DateOnly.Parse(compra));

        Assert.Equal(new DateOnly(anoEsperado, mesEsperado, diaEsperado), vencimento);
    }

    private static async Task CriarFaturaFechadaAsync(AppDbContext db, Guid contaId, CartaoCredito cartao,
        int ano, int mes, decimal valor, decimal? pagoEm)
    {
        db.Lancamentos.Add(new Lancamento
        {
            Data = new DateOnly(ano, mes, 5),
            Tipo = LancamentoTipo.Despesa,
            Valor = -valor,
            CartaoCreditoId = cartao.Id,
            DataVencimentoCartao = new DateOnly(ano, mes, 5),
            CategoriaId = db.Categorias.First(c => c.Nome == "Receita").Id,
            Confirmado = true
        });
        await db.SaveChangesAsync();

        var faturaService = new FaturaService(db);
        await faturaService.FecharAsync(cartao.Id, ano, mes);
        if (pagoEm is not null)
            await faturaService.PagarAsync(cartao.Id, ano, mes, contaId, new DateOnly(ano, mes, 10), pagoEm.Value);
    }

    [Fact]
    public async Task ListarComSaldoAsync_UltimaFaturaPaga_MaisRecentePagaEProximaFechada()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 8, 50m, pagoEm: 50m);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 9, 80m, pagoEm: 40m); // parcial

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var fp = Assert.IsType<FaturaSituacao>(resumo.UltimaFaturaPaga);
            Assert.Equal(2026, fp.AnoReferencia);
            Assert.Equal(8, fp.MesReferencia);
            Assert.True(fp.Paga);
            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 9), (pf.AnoReferencia, pf.MesReferencia));
            Assert.Equal(80m, pf.Valor);
            Assert.True(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_SemFaturaPaga_AmbosNulos()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            // fechada e NÃO paga: não é linha 1 e não gera linha 2
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 8, 60m, pagoEm: null);

            var resumo = (await service.ListarComSaldoAsync()).Single();

            Assert.Null(resumo.UltimaFaturaPaga);
            Assert.Null(resumo.ProximaFatura);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_SemFaturaPaga_ComLancamentosEmAberto_MostraFaturaAberta()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            var categoriaId = db.Categorias.First(c => c.Nome == "Receita").Id;
            db.Lancamentos.AddRange(
                new Lancamento
                {
                    Data = new DateOnly(2026, 9, 5),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -70m,
                    CartaoCreditoId = cartao.Id,
                    DataVencimentoCartao = new DateOnly(2026, 9, 15),
                    CategoriaId = categoriaId,
                    ProvisaoId = Guid.NewGuid()
                },
                new Lancamento
                {
                    Data = new DateOnly(2026, 10, 5),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -9.90m,
                    CartaoCreditoId = cartao.Id,
                    DataVencimentoCartao = new DateOnly(2026, 10, 15),
                    CategoriaId = categoriaId,
                    ProvisaoId = Guid.NewGuid()
                });
            await db.SaveChangesAsync();

            var resumo = (await service.ListarComSaldoAsync()).Single();

            Assert.Null(resumo.UltimaFaturaPaga);
            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 9), (pf.AnoReferencia, pf.MesReferencia));
            Assert.Equal(70m, pf.Valor);
            Assert.False(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_FaturaZeroFechada_ContaComoPaga()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await new FaturaService(db).FecharAsync(cartao.Id, 2026, 8);

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var fp = Assert.IsType<FaturaSituacao>(resumo.UltimaFaturaPaga);
            Assert.Equal((2026, 8), (fp.AnoReferencia, fp.MesReferencia));
            Assert.Equal(0m, fp.Pago);
            Assert.True(fp.Paga);
            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 9), (pf.AnoReferencia, pf.MesReferencia));
            Assert.False(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_SemFaturaFechada_AmbosNulos()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);

            var resumo = (await service.ListarComSaldoAsync()).Single();

            Assert.Null(resumo.UltimaFaturaPaga);
            Assert.Null(resumo.ProximaFatura);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_ProximaFatura_AbertaCalculadaDoMes()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 8, 50m, pagoEm: 50m);
            // parcela com vencimento em 09/2026 SEM fatura fechada
            db.Lancamentos.Add(new Lancamento
            {
                Data = new DateOnly(2026, 9, 5),
                Tipo = LancamentoTipo.Despesa,
                Valor = -70m,
                CartaoCreditoId = cartao.Id,
                DataVencimentoCartao = new DateOnly(2026, 9, 15),
                CategoriaId = db.Categorias.First(c => c.Nome == "Receita").Id,
                Confirmado = true
            });
            await db.SaveChangesAsync();

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 9), (pf.AnoReferencia, pf.MesReferencia));
            Assert.Equal(70m, pf.Valor);
            Assert.False(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_ProximaFatura_IncluiLancamentoGeradoPorProvisao()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 8, 50m, pagoEm: 50m);
            var categoriaId = db.Categorias.First(c => c.Nome == "Receita").Id;
            db.Lancamentos.AddRange(
                new Lancamento
                {
                    Data = new DateOnly(2026, 9, 5),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -70m,
                    CartaoCreditoId = cartao.Id,
                    DataVencimentoCartao = new DateOnly(2026, 9, 15),
                    CategoriaId = categoriaId,
                    Confirmado = true
                },
                new Lancamento
                {
                    Data = new DateOnly(2026, 9, 6),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -9.90m,
                    CartaoCreditoId = cartao.Id,
                    DataVencimentoCartao = new DateOnly(2026, 9, 16),
                    CategoriaId = categoriaId,
                    Confirmado = true,
                    ProvisaoId = Guid.NewGuid()
                });
            await db.SaveChangesAsync();

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal(79.90m, pf.Valor);
            Assert.Equal(-79.90m, resumo.TotalNaoPago);
            Assert.Equal(-79.90m, await new FaturaService(db).SomarAsync(cartao.Id, 2026, 9));
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_ProximaFatura_SemLancamento_ValorZero()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 8, 50m, pagoEm: 50m);

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 9), (pf.AnoReferencia, pf.MesReferencia));
            Assert.Equal(0m, pf.Valor);
            Assert.False(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_ProximaFatura_ViradaDeAno()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2025, 12, 90m, pagoEm: 90m);

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 1), (pf.AnoReferencia, pf.MesReferencia));
            Assert.Equal(0m, pf.Valor);
            Assert.False(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ObterTotaisMesAsync_SomaFechadasEAbertasDoMesInformado()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartaoA = await service.CriarAsync("A", "1111", 5, 10, 1000m, conta.Id);
            var cartaoB = await service.CriarAsync("B", "2222", 5, 10, 1000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartaoA, 2026, 12, 100m, pagoEm: null);
            await CriarFaturaFechadaAsync(db, conta.Id, cartaoA, 2026, 11, 50m, pagoEm: null);
            var categoriaId = db.Categorias.First(c => c.Nome == "Receita").Id;
            db.Lancamentos.AddRange(
                new Lancamento
                {
                    Data = new DateOnly(2026, 12, 5),
                    DataVencimentoCartao = new DateOnly(2026, 12, 10),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -70m,
                    CartaoCreditoId = cartaoB.Id,
                    CategoriaId = categoriaId
                },
                new Lancamento
                {
                    Data = new DateOnly(2026, 12, 6),
                    DataVencimentoCartao = new DateOnly(2026, 12, 10),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -30m,
                    CartaoCreditoId = cartaoB.Id,
                    CategoriaId = categoriaId
                },
                new Lancamento
                {
                    Data = new DateOnly(2026, 11, 5),
                    DataVencimentoCartao = new DateOnly(2026, 11, 10),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -40m,
                    CartaoCreditoId = cartaoB.Id,
                    CategoriaId = categoriaId
                });
            await db.SaveChangesAsync();

            var totais = await service.ObterTotaisMesAsync(2026, 12);

            Assert.Equal(100m, totais.Fechado);
            Assert.Equal(100m, totais.Aberto);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }

    [Fact]
    public async Task ListarComSaldoAsync_DuasFaturasPagas_Linha1EAMaisRecenteEProximaAvanca()
    {
        var (db, file, service, conta) = await SetupAsync();
        try
        {
            var cartao = await service.CriarAsync("Nubank", "1234", 5, 10, 5000m, conta.Id);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 8, 50m, pagoEm: 50m);
            await CriarFaturaFechadaAsync(db, conta.Id, cartao, 2026, 9, 80m, pagoEm: 80m);

            var resumo = (await service.ListarComSaldoAsync()).Single();

            var fp = Assert.IsType<FaturaSituacao>(resumo.UltimaFaturaPaga);
            Assert.Equal((2026, 9), (fp.AnoReferencia, fp.MesReferencia));
            Assert.True(fp.Paga);
            var pf = Assert.IsType<FaturaCardLinha>(resumo.ProximaFatura);
            Assert.Equal((2026, 10), (pf.AnoReferencia, pf.MesReferencia));
            Assert.False(pf.Fechada);
        }
        finally { TestDbContext.Cleanup(db, file); }
    }
}
