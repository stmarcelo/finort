using Finort.Data;
using Finort.Models.Financeiro;
using Microsoft.EntityFrameworkCore;

namespace Finort.Services;

public class FluxoService
{
    /// <summary>Piso da janela histórica de projeções (o loop começa na fronteira do sincronismo).</summary>
    private static readonly DateOnly PisoHistorico = new(2000, 1, 1);

    private readonly AppDbContext _db;
    private readonly Dictionary<(int Ano, int Mes, int Dias), FluxoMensal> _cache = new();
    private DateOnly? _primeiroDado;
    private bool _primeiroDadoCalculado;
    private List<FaturaInfo>? _faturas;
    private Dictionary<(Guid CartaoId, int Ano, int Mes), decimal>? _pagamentosPorCartaoMes;

    private sealed record FaturaInfo(Guid CartaoId, int Ano, int Mes, decimal ValorTotal);

    public FluxoService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>Agregados do mês: totais sem transferências, por cartão, saldo anterior e acumulado.</summary>
    public Task<FluxoMensal> ObterCardAsync(int ano, int mes, int diasAntecipacao = 0)
        => ObterCardInternoAsync(ano, mes, diasAntecipacao, 0);

    private async Task<FluxoMensal> ObterCardInternoAsync(int ano, int mes, int diasAntecipacao, int profundidade)
    {
        var chave = (ano, mes, diasAntecipacao);
        if (_cache.TryGetValue(chave, out var emCache))
            return emCache;

        var inicioMes = new DateOnly(ano, mes, 1);

        // A janela do mês é a mesma do Radar (JanelaFluxo): com antecipação, o mês M
        // vai de M/(D+1) até (M+1)/D.
        var (inicioJanela, fimJanela) = JanelaFluxo.DeMes(inicioMes, diasAntecipacao);

        var lancamentos = await _db.Lancamentos
            .Where(l => l.CartaoCreditoId != null
                ? l.DataVencimentoCartao >= inicioJanela && l.DataVencimentoCartao <= fimJanela
                : l.Data >= inicioJanela && l.Data <= fimJanela)
            .Select(l => new
            {
                l.Id,
                l.Data,
                l.DataVencimentoCartao,
                l.Tipo,
                l.Valor,
                l.Confirmado,
                l.ContaId,
                l.CartaoCreditoId,
                BancoCartao = l.CartaoCredito != null ? l.CartaoCredito.Banco : null,
                DigitosCartao = l.CartaoCredito != null ? l.CartaoCredito.Ultimos4Digitos : null
            })
            .ToListAsync();

        // Provisões só projetam do mês corrente para frente; meses passados não têm
        // projeções e não precisam recarregar provisões/meses fechados.
        var mesCorrente = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var projecoesMes = fimJanela < mesCorrente
            ? new List<(DateOnly Data, Provisao Provisao)>()
            : await ProvisaoAgenda.ProjetarAsync(_db, inicioJanela, fimJanela);

        // Despesas de conta: janela (da+1/m até da/m+1), SEM despesas de cartão
        // (faturas de cartão são exibidas separadamente e subtraídas do saldo do mês)
        var despesasDoMes = lancamentos
            .Where(l => l.Data >= inicioJanela && l.Data <= fimJanela
                        && l.Tipo == LancamentoTipo.Despesa && l.CartaoCreditoId == null)
            .ToList();

        // Receitas normais: janela (da+1/m até da/m+1).
        // Reembolsos pendentes vivem na tabela Reembolsos (sem receita até o fechamento).
        var receitasNormais = lancamentos
            .Where(l => l.Data >= inicioJanela && l.Data <= fimJanela
                        && l.Tipo == LancamentoTipo.Receita)
            .ToList();

        // Reembolsos pendentes por vencimento (previsão até o fechamento da fatura).
        var reembolsosPendentes = await _db.Reembolsos
            .Where(r => !r.Fechado && r.Vencimento >= inicioJanela && r.Vencimento <= fimJanela)
            .ToListAsync();
        var totalReembolsos = reembolsosPendentes.Sum(r => r.Valor);

        // Label para exibição
        var labelReembolsos = diasAntecipacao > 0
            ? $"Reembolsos (inclui até {fimJanela.Day:D2}/{fimJanela.Month:D2})"
            : "Reembolsos";

        var receitas = receitasNormais.Sum(l => l.Valor) + totalReembolsos
            + projecoesMes.Where(p => p.Data >= inicioJanela && p.Data <= fimJanela
                                      && p.Provisao.Onde == ProvisaoOnde.Receita)
                .Sum(p => p.Provisao.Valor);

        var receitasReais = receitasNormais;
        var receitasPagas = receitasReais.Count > 0 && receitasReais.All(l => l.Confirmado);
        var despesasPagas = despesasDoMes.Count > 0 && despesasDoMes.All(l => l.Confirmado);

        var despesas = -despesasDoMes.Sum(l => l.Valor)
            + projecoesMes.Where(p => p.Data >= inicioJanela && p.Data <= fimJanela
                                      && p.Provisao.Onde != ProvisaoOnde.Receita
                                      && p.Provisao.Onde != ProvisaoOnde.DebitoCartao)
                .Sum(p => p.Provisao.Valor);

        // Cartões de crédito: usar DataVencimentoCartao para atribuição ao mês
        var despesasCartaoMes = lancamentos
            .Where(l => l.CartaoCreditoId != null && l.Tipo == LancamentoTipo.Despesa &&
                        l.DataVencimentoCartao.HasValue &&
                        l.DataVencimentoCartao >= inicioJanela && l.DataVencimentoCartao <= fimJanela)
            .ToList();
        var projecoesCartaoMes = projecoesMes
            .Where(p => p.Provisao.Onde == ProvisaoOnde.DebitoCartao &&
                        p.Provisao.CartaoCreditoId != null &&
                        DataVencimentoCartao(p) >= inicioJanela && DataVencimentoCartao(p) <= fimJanela)
            .ToList();

        var itensCartao = despesasCartaoMes
            .Select(l => (Id: l.CartaoCreditoId!.Value, l.BancoCartao, l.DigitosCartao,
                Vencimento: l.DataVencimentoCartao!.Value, Magnitude: -l.Valor))
            .Concat(projecoesCartaoMes
                .Select(p => (Id: p.Provisao.CartaoCreditoId!.Value,
                    BancoCartao: p.Provisao.CartaoCredito != null ? p.Provisao.CartaoCredito.Banco : null,
                    DigitosCartao: p.Provisao.CartaoCredito != null ? p.Provisao.CartaoCredito.Ultimos4Digitos : null,
                    Vencimento: DataVencimentoCartao(p),
                    Magnitude: p.Provisao.Valor)))
            .GroupBy(x => x.Id)
            .Select(g => new
            {
                g.Key,
                Nome = RotuloCartao(g.First().BancoCartao, g.First().DigitosCartao),
                Total = g.Sum(x => x.Magnitude),
                MesesVencimento = g.Select(x => x.Vencimento).Distinct().ToList()
            })
            .OrderBy(x => x.Nome)
            .ToList();

        var itensComStatus = new List<TotalCartao>();
        foreach (var item in itensCartao)
        {
            var pago = true;
            foreach (var venc in item.MesesVencimento)
                if (!await FaturaPagaAsync(item.Key, venc.Year, venc.Month))
                {
                    pago = false;
                    break;
                }
            itensComStatus.Add(new TotalCartao(item.Key, item.Nome, item.Total, pago));
        }

        var mesAnterior = mes == 1 ? 12 : mes - 1;
        var anoAnterior = mes == 1 ? ano - 1 : ano;

        // Invariante do fluxo: SaldoAnterior(M) == SaldoAcumulado(M-1).
        // O saldo anterior é SEMPRE o acumulado do mês anterior (mesma janela de
        // antecipação). Fechamentos de conta (MesFechado) NÃO entram aqui: são
        // contabilidade por conta (FechamentoService/Extrato) enquanto o fluxo é
        // visão gerencial (janela D, cartões por vencimento, inclui pendentes e
        // projeções). Misturar os dois conceitos quebrava o transporte entre meses.
        decimal saldoAnterior;
        var primeiroDado = await PrimeiroDadoAsync();
        var recuar = profundidade < 120;
        if (recuar && primeiroDado is not null)
        {
            // O mês anterior só precisa ser calculado se a janela dele ainda alcança
            // o dado mais antigo (a antecipação puxa dias do mês seguinte).
            var (_, fimJanelaAnterior) = JanelaFluxo.DeMes(
                new DateOnly(anoAnterior, mesAnterior, 1), diasAntecipacao);
            recuar = fimJanelaAnterior >= primeiroDado.Value;
        }
        if (recuar)
        {
            var cardAnterior = await ObterCardInternoAsync(anoAnterior, mesAnterior, diasAntecipacao, profundidade + 1);
            saldoAnterior = cardAnterior.SaldoAcumulado;
        }
        else
        {
            saldoAnterior = 0m;
        }

        // Saldo do mês = receitas - despesas - faturas dos cartões
        var totalCartoes = itensComStatus.Sum(c => c.Total);
        var saldoMes = receitas - despesas - totalCartoes;

        var resultado = new FluxoMensal(ano, mes, receitas, despesas, itensComStatus,
            saldoAnterior, saldoMes, saldoAnterior + saldoMes,
            ReceitasPagas: receitasPagas, DespesasPagas: despesasPagas,
            TotalReembolsos: totalReembolsos,
            LabelReembolsos: labelReembolsos);
        _cache[chave] = resultado;
        return resultado;
    }

    /// <summary>Data mais antiga com dados. Limita a recursão do saldo anterior ao período
    /// real, em vez de varrer os 120 meses fixos (o que dominava o tempo no MySQL remoto).</summary>
    private async Task<DateOnly?> PrimeiroDadoAsync()
    {
        if (_primeiroDadoCalculado) return _primeiroDado;
        _primeiroDadoCalculado = true;

        DateOnly? menor = null;
        void Considerar(DateOnly? d)
        {
            if (d is not null && (menor is null || d < menor)) menor = d;
        }

        Considerar(await _db.Lancamentos.MinAsync(l => (DateOnly?)l.Data));
        Considerar(await _db.Reembolsos.MinAsync(r => (DateOnly?)r.Vencimento));
        Considerar(await _db.MesesFechados
            .OrderBy(m => m.Ano).ThenBy(m => m.Mes)
            .Select(m => (DateOnly?)new DateOnly(m.Ano, m.Mes, 1))
            .FirstOrDefaultAsync());
        Considerar(await _db.Faturas
            .OrderBy(f => f.AnoReferencia).ThenBy(f => f.MesReferencia)
            .Select(f => (DateOnly?)new DateOnly(f.AnoReferencia, f.MesReferencia, 1))
            .FirstOrDefaultAsync());

        _primeiroDado = menor;
        return _primeiroDado;
    }

    private async Task<bool> FaturaPagaAsync(Guid cartaoId, int ano, int mes)
    {
        await CarregarDadosFaturasAsync();
        var fatura = _faturas!.FirstOrDefault(f =>
            f.CartaoId == cartaoId && f.Ano == ano && f.Mes == mes);
        if (fatura is null) return false;

        _pagamentosPorCartaoMes!.TryGetValue((cartaoId, ano, mes), out var pago);
        return pago >= Math.Abs(fatura.ValorTotal);
    }

    private async Task CarregarDadosFaturasAsync()
    {
        if (_faturas is not null) return;

        _faturas = await _db.Faturas.AsNoTracking()
            .Where(f => f.Fechada)
            .Select(f => new FaturaInfo(f.CartaoCreditoId, f.AnoReferencia, f.MesReferencia, f.ValorTotal))
            .ToListAsync();

        var pagamentos = await _db.Lancamentos.AsNoTracking()
            .Where(l => l.Tipo == LancamentoTipo.Transferencia && l.CartaoCreditoId != null && l.Valor > 0m)
            .Select(l => new { CartaoId = l.CartaoCreditoId!.Value, l.Data, l.Valor })
            .ToListAsync();

        _pagamentosPorCartaoMes = pagamentos
            .GroupBy(p => (p.CartaoId, p.Data.Year, p.Data.Month))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Valor));
    }

    private static DateOnly DataVencimentoCartao((DateOnly Data, Provisao Provisao) projecao)
        => projecao.Provisao.CartaoCredito is { } cartao
            ? new DateOnly(projecao.Data.Year, projecao.Data.Month,
                Math.Min(cartao.DiaVencimento, DateTime.DaysInMonth(projecao.Data.Year, projecao.Data.Month)))
            : projecao.Data;

    private static decimal SinalProjecao((DateOnly Data, Provisao Provisao) projecao)
        => projecao.Provisao.Onde == ProvisaoOnde.Receita
            ? projecao.Provisao.Valor
            : -projecao.Provisao.Valor;

    private static string RotuloCartao(string? banco, string? digitos)
        => $"{banco ?? "Cartão"} ••{digitos}";
}
