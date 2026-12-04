using System.Data.Common;
using Finort.Data;
using Finort.Models.Financeiro;
using Finort.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit.Abstractions;

namespace Finort.Tests;

/// <summary>O Fluxo já recursou 120 meses por card e disparava centenas de queries no
/// MySQL remoto. Este teste trava a quantidade de comandos para o período com dados.</summary>
public class FluxoPerformanceTests
{
    private readonly ITestOutputHelper _out;
    public FluxoPerformanceTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public async Task ObterCardAsync_TresMeses_ExecutaPoucasQueries()
    {
        var (db, file) = TestDbContext.Create();
        try
        {
            var cat = db.Categorias.First(c => c.Nome == "Contas de casa").Id;
            var conta = new Conta { Nome = "Banco" };
            db.Contas.Add(conta);
            var hoje = DateOnly.FromDateTime(DateTime.Today);
            for (var i = 0; i < 24; i++)
            {
                var mes = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-i);
                db.Lancamentos.Add(new Lancamento
                {
                    Data = mes.AddDays(4),
                    Tipo = LancamentoTipo.Despesa,
                    Valor = -100m,
                    CategoriaId = cat,
                    ContaId = conta.Id
                });
            }
            await db.SaveChangesAsync();

            var contador = new ContandoInterceptor();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={file}")
                .AddInterceptors(contador)
                .Options;
            await using var dbContado = new AppDbContext(options);
            var service = new FluxoService(dbContado);

            var selecionado = new DateOnly(hoje.Year, hoje.Month, 1);
            await service.ObterCardAsync(selecionado.AddMonths(-1).Year, selecionado.AddMonths(-1).Month);
            await service.ObterCardAsync(selecionado.Year, selecionado.Month);
            await service.ObterCardAsync(selecionado.AddMonths(1).Year, selecionado.AddMonths(1).Month);

            // 24 meses com dados; cada mês custa poucas queries. O modelo antigo
            // recursava 120 meses e passava de 300 comandos.
            _out.WriteLine($"Comandos SQL para 3 meses (24 meses com dados): {contador.Comandos}");
            Assert.InRange(contador.Comandos, 1, 150);
        }
        finally
        {
            TestDbContext.Cleanup(db, file);
        }
    }

    private sealed class ContandoInterceptor : DbCommandInterceptor
    {
        public int Comandos;

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Comandos++;
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Comandos++;
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
        {
            Comandos++;
            return result;
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Comandos++;
            return ValueTask.FromResult(result);
        }
    }
}
