using Finort.Data;
using Finort.Models.Financeiro;
using Microsoft.EntityFrameworkCore;

namespace Finort.Services;

public class LancamentoConfirmadoException : InvalidOperationException
{
    public IReadOnlyList<Lancamento> Confirmados { get; }

    public LancamentoConfirmadoException(IReadOnlyList<Lancamento> confirmados)
        : base("Não é possível alterar lançamentos confirmados.")
    {
        Confirmados = confirmados;
    }
}

public class LancamentoService
{
    private readonly AppDbContext _db;

    public LancamentoService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<Lancamento> CriarReceitaAsync(
        Guid? contaId, DateOnly data, decimal valor, Guid categoriaId, Guid? subcategoriaId, Guid? pessoaId,
        Guid? projetoId = null, bool confirmado = false, string? observacao = null)
    {
        Validar(valor, data);
        await GarantirMesAbertoAsync(data, contaId);
        var lancamento = new Lancamento
        {
            Data = data,
            Tipo = LancamentoTipo.Receita,
            Valor = Math.Abs(valor),
            ContaId = contaId,
            CategoriaId = categoriaId,
            SubcategoriaId = subcategoriaId,
            PessoaId = pessoaId,
            ProjetoId = projetoId,
            Confirmado = confirmado,
            Observacao = observacao
        };
        _db.Lancamentos.Add(lancamento);
        await _db.SaveChangesAsync();
        return lancamento;
    }

    public async Task<Lancamento> CriarDespesaAsync(
        Guid? contaId, DateOnly data, decimal valor, Guid categoriaId, Guid? subcategoriaId, Guid? pessoaId,
        Guid? projetoId = null, bool confirmado = false, string? observacao = null)
    {
        Validar(valor, data);
        await GarantirMesAbertoAsync(data, contaId);
        var lancamento = new Lancamento
        {
            Data = data,
            Tipo = LancamentoTipo.Despesa,
            Valor = -Math.Abs(valor),
            ContaId = contaId,
            CategoriaId = categoriaId,
            SubcategoriaId = subcategoriaId,
            PessoaId = pessoaId,
            ProjetoId = projetoId,
            Confirmado = confirmado,
            Observacao = observacao
        };
        _db.Lancamentos.Add(lancamento);
        await _db.SaveChangesAsync();
        return lancamento;
    }

    public async Task<(Lancamento Origem, Lancamento Destino)> CriarTransferenciaAsync(
        Guid contaOrigemId, Guid contaDestinoId, DateOnly data, decimal valor)
    {
        Validar(valor, data);
        await GarantirMesAbertoAsync(data, contaOrigemId);
        await GarantirMesAbertoAsync(data, contaDestinoId);
        var transferencia = await _db.Subcategorias.FirstOrDefaultAsync(s => s.IsProtected && s.Nome == "Transferência")
            ?? throw new InvalidOperationException("Categoria de transferência não encontrada no seed.");

        var referenciaId = Guid.NewGuid();
        var origem = new Lancamento
        {
            Data = data,
            Tipo = LancamentoTipo.Transferencia,
            Valor = -Math.Abs(valor),
            ContaId = contaOrigemId,
            CategoriaId = transferencia.CategoriaId,
            SubcategoriaId = transferencia.Id,
            ReferenciaId = referenciaId,
            Confirmado = true
        };
        var destino = new Lancamento
        {
            Data = data,
            Tipo = LancamentoTipo.Transferencia,
            Valor = Math.Abs(valor),
            ContaId = contaDestinoId,
            CategoriaId = transferencia.CategoriaId,
            SubcategoriaId = transferencia.Id,
            ReferenciaId = referenciaId,
            Confirmado = true
        };
        _db.Lancamentos.AddRange(origem, destino);
        await _db.SaveChangesAsync();
        return (origem, destino);
    }

    public async Task<Lancamento?> ObterAsync(Guid id)
        => await _db.Lancamentos.FindAsync(id);

    public Task<bool> TemLancamentosFuturosNoGrupoAsync(Guid lancamentoId, Guid grupoId)
        => TemOutrosNaoConfirmadosNoGrupoAsync(lancamentoId, grupoId);

    public async Task<bool> TemOutrosNaoConfirmadosNoGrupoAsync(Guid lancamentoId, Guid grupoId)
    {
        return await _db.Lancamentos.AnyAsync(l =>
            l.Id != lancamentoId
            && (l.ParcelamentoId == grupoId || l.RecorrenciaId == grupoId)
            && !l.Confirmado);
    }

    public async Task<bool> TemLancamentosConfirmadosNoGrupoAsync(Guid lancamentoId, Guid grupoId)
    {
        // Check if any lancamento in the group is confirmed
        return await _db.Lancamentos.AnyAsync(l =>
            l.Id != lancamentoId
            && (l.ParcelamentoId == grupoId || l.RecorrenciaId == grupoId)
            && l.Confirmado);
    }

    public async Task<List<Lancamento>> ObterPernasAsync(Guid id)
    {
        var lancamento = await _db.Lancamentos.FindAsync(id)
            ?? throw new InvalidOperationException("Lançamento não encontrado.");

        if (lancamento.ReferenciaId is null) return new List<Lancamento> { lancamento };

        return await _db.Lancamentos
            .Where(l => l.ReferenciaId == lancamento.ReferenciaId)
            .ToListAsync();
    }

    public async Task AtualizarReceitaDespesaAsync(
        Guid id, Guid? contaId, DateOnly data, decimal valor, Guid categoriaId, Guid? subcategoriaId, Guid? pessoaId,
        Guid? projetoId = null, bool atualizarFuturos = false, string? observacao = null,
        Guid? reembolsoPessoaId = null, DateOnly? reembolsoData = null)
    {
        Validar(valor, data);
        var lancamento = await _db.Lancamentos.FindAsync(id)
            ?? throw new InvalidOperationException("Lançamento não encontrado.");

        await GarantirNaoConfirmadoAsync(new[] { lancamento });
        await GarantirMesAbertoAsync(lancamento.Data, lancamento.ContaId);
        await GarantirMesAbertoAsync(data, contaId);

        var dataOriginal = lancamento.Data;
        var futuros = new List<Lancamento>();
        var intervalo = 1;

        if (atualizarFuturos)
        {
            Guid? grupoId = lancamento.ParcelamentoId ?? lancamento.RecorrenciaId;
            if (grupoId.HasValue)
            {
                futuros = await _db.Lancamentos
                    .Where(l => l.Id != lancamento.Id
                        && ((l.ParcelamentoId == grupoId) || (l.RecorrenciaId == grupoId))
                        && !l.Confirmado
                        && l.Data > dataOriginal)
                    .OrderBy(l => l.Data)
                    .ToListAsync();

                if (lancamento.RecorrenciaId.HasValue)
                {
                    var datasGrupo = (await _db.Lancamentos
                            .Where(l => l.Id != lancamento.Id
                                && (l.RecorrenciaId == grupoId || l.ParcelamentoId == grupoId))
                            .Select(l => l.Data)
                            .ToListAsync())
                        .Append(dataOriginal)
                        .OrderBy(d => d)
                        .ToList();

                    var deltas = new List<int>();
                    for (var i = 1; i < datasGrupo.Count; i++)
                        deltas.Add((datasGrupo[i].Year - datasGrupo[i - 1].Year) * 12
                            + datasGrupo[i].Month - datasGrupo[i - 1].Month);

                    deltas.Sort();
                    if (deltas.Count > 0)
                        intervalo = Math.Max(1, deltas[deltas.Count / 2]);
                }
            }
        }

        // Valida todas as datas novas ANTES de alterar qualquer entidade (mês checado na conta de destino).
        for (var i = 0; i < futuros.Count; i++)
            await GarantirMesAbertoAsync(data.AddMonths(intervalo * (i + 1)), contaId);

        // ---------- Reembolso: espelho de receita pareado via ReferenciaId ----------
        var ehDespesaComEspelho = lancamento.Tipo == LancamentoTipo.Despesa;
        var baseReembolso = reembolsoData ?? data;

        if (ehDespesaComEspelho && reembolsoPessoaId.HasValue && reembolsoData.HasValue
            && reembolsoData.Value < data)
            throw new ArgumentException("A data do reembolso não pode ser anterior à data da despesa.");

        var alvosEspelho = new List<(Lancamento Despesa, int Indice)>
        {
            (lancamento, 0)
        };
        for (var i = 0; i < futuros.Count; i++)
            alvosEspelho.Add((futuros[i], i + 1));

        // Pré-carrega TODOS os espelhos existentes e valida de uma vez, ANTES de qualquer mutação,
        // para que uma recusa (espelho confirmado) não deixe alterações rastreadas no ChangeTracker.
        var espelhosPorAlvo = new Dictionary<Guid, Lancamento?>();
        if (ehDespesaComEspelho)
        {
            foreach (var (alvo, _) in alvosEspelho)
            {
                espelhosPorAlvo[alvo.Id] = alvo.ReferenciaId is null
                    ? null
                    : await _db.Lancamentos
                        .FirstOrDefaultAsync(l => l.ReferenciaId == alvo.ReferenciaId && l.Id != alvo.Id
                            && l.Tipo == LancamentoTipo.Receita);
            }
            await GarantirNaoConfirmadoAsync(espelhosPorAlvo.Values.Where(e => e is not null).Select(e => e!));
        }

        if (ehDespesaComEspelho && reembolsoPessoaId is null)
        {
            foreach (var (alvo, _) in alvosEspelho)
            {
                var espelhoRemover = espelhosPorAlvo[alvo.Id];
                if (espelhoRemover is null) { alvo.ReferenciaId = null; continue; }
                _db.Lancamentos.Remove(espelhoRemover);
                alvo.ReferenciaId = null;
            }
        }
        else if (ehDespesaComEspelho && reembolsoPessoaId.HasValue)
        {
            // Valida os meses das datas de espelho ANTES de qualquer mutação.
            foreach (var (_, indice) in alvosEspelho)
            {
                var dataEspelho = baseReembolso.AddMonths(intervalo * indice);
                await GarantirMesAbertoAsync(dataEspelho, contaId);
            }
        }

        lancamento.Data = data;
        lancamento.Valor = lancamento.Tipo == LancamentoTipo.Despesa ? -Math.Abs(valor) : Math.Abs(valor);
        lancamento.ContaId = contaId;
        lancamento.CategoriaId = categoriaId;
        lancamento.SubcategoriaId = subcategoriaId;
        lancamento.PessoaId = pessoaId;
        lancamento.ProjetoId = projetoId;
        lancamento.Observacao = observacao;
        await GarantirFaturaAbertaAsync(lancamento);

        for (var i = 0; i < futuros.Count; i++)
        {
            var f = futuros[i];
            f.Data = data.AddMonths(intervalo * (i + 1));
            f.Valor = f.Tipo == LancamentoTipo.Despesa ? -Math.Abs(valor) : Math.Abs(valor);
            f.ContaId = contaId;
            f.CategoriaId = categoriaId;
            f.SubcategoriaId = subcategoriaId;
            f.PessoaId = pessoaId;
            f.ProjetoId = projetoId;
            f.Observacao = observacao;
        }

        // Cria/sincroniza o espelho após as mutações para refletir os novos valores; persiste no SaveChanges final.
        if (ehDespesaComEspelho && reembolsoPessoaId.HasValue)
        {
            foreach (var (alvo, indice) in alvosEspelho)
            {
                var dataEspelho = baseReembolso.AddMonths(intervalo * indice);
                var espelho = espelhosPorAlvo[alvo.Id];

                if (espelho is null)
                {
                    espelho = new Lancamento
                    {
                        Data = dataEspelho,
                        Tipo = LancamentoTipo.Receita,
                        Valor = Math.Abs(alvo.Valor),
                        ContaId = alvo.ContaId,
                        CategoriaId = alvo.CategoriaId,
                        SubcategoriaId = alvo.SubcategoriaId,
                        PessoaId = reembolsoPessoaId,
                        ProjetoId = alvo.ProjetoId,
                        Observacao = alvo.Observacao,
                        Confirmado = false
                    };
                    var referencia = Guid.NewGuid();
                    espelho.ReferenciaId = referencia;
                    alvo.ReferenciaId = referencia;
                    _db.Lancamentos.Add(espelho);
                }
                else
                {
                    espelho.Data = dataEspelho;
                    espelho.Valor = Math.Abs(alvo.Valor);
                    espelho.ContaId = alvo.ContaId;
                    espelho.CategoriaId = alvo.CategoriaId;
                    espelho.SubcategoriaId = alvo.SubcategoriaId;
                    espelho.PessoaId = reembolsoPessoaId;
                    espelho.ProjetoId = alvo.ProjetoId;
                    espelho.Observacao = alvo.Observacao;
                }
            }
        }

        await _db.SaveChangesAsync();
    }

    public async Task AtualizarTransferenciaAsync(
        Guid id, Guid contaOrigemId, Guid contaDestinoId, DateOnly data, decimal valor)
    {
        Validar(valor, data);
        var pernas = await ObterPernasAsync(id);
        if (pernas.Count != 2)
            throw new InvalidOperationException("Lançamento não é uma transferência.");
        await GarantirNaoPagamentoFaturaAsync(pernas);

        await GarantirNaoConfirmadoAsync(pernas);
        await GarantirMesAbertoAsync(pernas[0].Data, contaOrigemId);
        await GarantirMesAbertoAsync(pernas[1].Data, contaDestinoId);
        await GarantirMesAbertoAsync(data, contaOrigemId);
        await GarantirMesAbertoAsync(data, contaDestinoId);

        foreach (var perna in pernas)
        {
            perna.Data = data;
            perna.ContaId = perna.Valor < 0 ? contaOrigemId : contaDestinoId;
            perna.Valor = perna.Valor < 0 ? -Math.Abs(valor) : Math.Abs(valor);
        }
        foreach (var perna in pernas) await GarantirFaturaAbertaAsync(perna);
        await _db.SaveChangesAsync();
    }

    public async Task ExcluirAsync(Guid id)
    {
        var pernas = await ObterPernasAsync(id);
        await GarantirNaoPagamentoFaturaAsync(pernas);
        foreach (var perna in pernas) await GarantirFaturaAbertaAsync(perna);
        foreach (var perna in pernas) await GarantirMesAbertoAsync(perna.Data, perna.ContaId);
        await GarantirNaoConfirmadoAsync(pernas);

        var proventoIds = pernas.Select(p => p.Id).ToList();
        var proventos = await _db.InvestimentosProventos
            .Where(p => p.LancamentoId.HasValue && proventoIds.Contains(p.LancamentoId.Value))
            .ToListAsync();
        _db.InvestimentosProventos.RemoveRange(proventos);

        var reembolsos = await _db.Reembolsos
            .Where(r => proventoIds.Contains(r.LancamentoId))
            .ToListAsync();
        if (reembolsos.Any(r => r.Fechado))
            throw new InvalidOperationException("Reembolso já fechado na fatura; reabra a fatura para alterar.");

        _db.Reembolsos.RemoveRange(reembolsos);
        _db.Lancamentos.RemoveRange(pernas);
        await _db.SaveChangesAsync();
    }

    public async Task ExcluirAsync(Guid id, bool excluirNaoConfirmadosDoGrupo)
    {
        if (excluirNaoConfirmadosDoGrupo)
        {
            var lancamento = await _db.Lancamentos.AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == id)
                ?? throw new InvalidOperationException("Lançamento não encontrado.");

            if (lancamento.ParcelamentoId is Guid parcelamentoId)
            {
                await ExcluirGrupoAsync(parcelamentoId, ehParcelamento: true);
                return;
            }

            if (lancamento.RecorrenciaId is Guid recorrenciaId)
            {
                await ExcluirGrupoAsync(recorrenciaId, ehParcelamento: false);
                return;
            }
        }

        await ExcluirAsync(id);
    }

    public async Task AlternarConfirmadoAsync(Guid id)
    {
        var lancamento = await _db.Lancamentos.FindAsync(id)
            ?? throw new InvalidOperationException("Lançamento não encontrado.");
        if (!lancamento.Confirmado && lancamento.ContaId is null && lancamento.CartaoCreditoId is null)
            throw new InvalidOperationException(
                "Vincule uma conta ou um cartão antes de confirmar o lançamento.");
        await GarantirNaoPagamentoFaturaAsync(new[] { lancamento });
        await GarantirFaturaAbertaAsync(lancamento);
        await GarantirMesAbertoAsync(lancamento.Data, lancamento.ContaId);
        lancamento.Confirmado = !lancamento.Confirmado;
        await _db.SaveChangesAsync();
    }

    public async Task<List<Lancamento>> ListarAsync(
        Guid? contaId = null, LancamentoTipo? tipo = null, int? mes = null, int? ano = null,
        bool? confirmado = null, Guid? pessoaId = null, Guid? cartaoId = null,
        bool somenteSemConta = false, Guid? categoriaId = null)
    {
        var query = _db.Lancamentos
            .AsNoTracking()
            .Include(l => l.Conta)
            .Include(l => l.Pessoa)
            .Include(l => l.Categoria)
            .Include(l => l.Subcategoria)
            .Include(l => l.CartaoCredito)
            .Include(l => l.Projeto)
            .AsQueryable();

        if (contaId.HasValue) query = query.Where(l => l.ContaId == contaId.Value);
        if (tipo.HasValue) query = query.Where(l => l.Tipo == tipo.Value);
        if (mes.HasValue) query = query.Where(l => l.Data.Month == mes.Value);
        if (ano.HasValue) query = query.Where(l => l.Data.Year == ano.Value);
        if (confirmado.HasValue) query = query.Where(l => l.Confirmado == confirmado.Value);
        if (pessoaId.HasValue) query = query.Where(l => l.PessoaId == pessoaId.Value);
        if (cartaoId.HasValue) query = query.Where(l => l.CartaoCreditoId == cartaoId.Value);
        if (somenteSemConta) query = query.Where(l => l.ContaId == null && l.CartaoCreditoId == null);
        // Filtro por categoria inclui as subcategorias dela (mesma regra do relatório de despesas).
        if (categoriaId.HasValue)
            query = query.Where(l => l.CategoriaId == categoriaId.Value
                || (l.SubcategoriaId.HasValue && l.Subcategoria!.CategoriaId == categoriaId.Value));

        return await query.OrderBy(l => l.Data).ToListAsync();
    }

    // ---------- Fase 4a ----------

    public async Task<List<Lancamento>> CriarDespesaCartaoAsync(
        Guid cartaoId, DateOnly dataCompra, decimal valorTotal, Guid categoriaId, Guid? subcategoriaId,
        Guid? pessoaId, int? parcelas, Guid? reembolsoPessoaId, DateOnly? reembolsoVencimento = null,
        DateOnly? vencimentoExato = null, Guid? reembolsoContaId = null, bool ehEntrada = false,
        Guid? projetoId = null, Guid? reembolsoCategoriaId = null, Guid? reembolsoSubcategoriaId = null,
        string? observacao = null)
    {
        Validar(valorTotal, dataCompra);
        if (ehEntrada && parcelas is not null)
            throw new ArgumentException("Entrada na fatura não suporta parcelamento.");
        if (parcelas is < 1 or > 48)
            throw new ArgumentException("Quantidade de parcelas inválida.");

        // Conta/categoria de reembolso e vencimento manual são ignorados (removidos dos callers na Task 4):
        // vencimento do reembolso é sempre DataVencimentoCartao menos 1 dia.
        _ = reembolsoContaId;
        _ = reembolsoCategoriaId;
        _ = reembolsoSubcategoriaId;
        _ = reembolsoVencimento;

        var cartao = await _db.CartoesCredito.FindAsync(cartaoId)
            ?? throw new InvalidOperationException("Cartão não encontrado.");

        var quantidade = parcelas ?? 1;
        var grupoId = quantidade > 1 ? Guid.NewGuid() : (Guid?)null;
        var valores = DividirValor(valorTotal, quantidade);

        var datasVencimento = new List<DateOnly>();
        var baseVencimento = vencimentoExato ?? CartaoCreditoService.CalcularVencimento(cartao, dataCompra);
        for (var i = 0; i < quantidade; i++)
        {
            datasVencimento.Add(baseVencimento.AddMonths(i));
        }

        foreach (var data in datasVencimento) await GarantirMesAbertoAsync(data, null);

        var criados = new List<Lancamento>();
        for (var i = 0; i < quantidade; i++)
        {
            var dataVencimento = datasVencimento[i];
            var dataLancamento = dataCompra.AddMonths(i);
            await GarantirFaturaAbertaAsync(new Lancamento { CartaoCreditoId = cartaoId, Data = dataVencimento, DataVencimentoCartao = dataVencimento });
            var despesa = new Lancamento
            {
                Data = dataLancamento,
                DataCompra = dataCompra,
                DataVencimentoCartao = dataVencimento,
                Tipo = LancamentoTipo.Despesa,
                Valor = ehEntrada ? valores[i] : -valores[i],
                CartaoCreditoId = cartaoId,
                CategoriaId = categoriaId,
                SubcategoriaId = subcategoriaId,
                PessoaId = pessoaId,
                ParcelamentoId = grupoId,
                ParcelaAtual = quantidade > 1 ? i + 1 : null,
                TotalParcelas = quantidade > 1 ? quantidade : null,
                ProjetoId = projetoId,
                Observacao = observacao
            };

            _db.Lancamentos.Add(despesa);
            await _db.SaveChangesAsync();

            if (reembolsoPessoaId.HasValue)
            {
                _db.Reembolsos.Add(new Reembolso
                {
                    PessoaId = reembolsoPessoaId.Value,
                    CartaoCreditoId = cartaoId,
                    LancamentoId = despesa.Id,
                    ParcelaAtual = quantidade > 1 ? i + 1 : null,
                    TotalParcelas = quantidade > 1 ? quantidade : null,
                    Valor = ehEntrada ? -valores[i] : valores[i],
                    Vencimento = dataVencimento.AddDays(-1)
                });
                await _db.SaveChangesAsync();
            }

            criados.Add(despesa);
        }

        return criados;
    }

    public async Task<List<Lancamento>> AtualizarDespesaCartaoAsync(
        Guid lancamentoId, Guid cartaoId, DateOnly dataCompra, decimal valorTotal,
        Guid categoriaId, Guid? subcategoriaId, Guid? pessoaId, int? parcelas,
        Guid? reembolsoPessoaId, DateOnly? reembolsoVencimento = null,
        DateOnly? vencimentoExato = null, Guid? reembolsoContaId = null, bool ehEntrada = false,
        Guid? projetoId = null,         Guid? reembolsoCategoriaId = null, Guid? reembolsoSubcategoriaId = null,
        bool atualizarFuturos = false, string? observacao = null)
    {
        var antigo = await _db.Lancamentos.FindAsync(lancamentoId)
            ?? throw new InvalidOperationException("Lançamento não encontrado.");
        if (antigo.Tipo != LancamentoTipo.Despesa || antigo.CartaoCreditoId is null)
            throw new InvalidOperationException("Lançamento não é despesa de cartão.");

        if (ehEntrada && parcelas is not null)
            throw new ArgumentException("Entrada na fatura não suporta parcelamento.");
        if (parcelas is < 1 or > 48)
            throw new ArgumentException("Quantidade de parcelas inválida.");

        // Conta/categoria de reembolso e vencimento manual são ignorados (removidos dos callers na Task 4).
        _ = reembolsoContaId;
        _ = reembolsoCategoriaId;
        _ = reembolsoSubcategoriaId;
        _ = reembolsoVencimento;

        var cartao = await _db.CartoesCredito.FindAsync(cartaoId)
            ?? throw new InvalidOperationException("Cartão não encontrado.");

        // Non-first installment: update in-place, preserving ParcelamentoId and syncing Reembolso
        if (antigo.ParcelamentoId.HasValue && antigo.ParcelaAtual is > 1 && !atualizarFuturos)
        {
            await GarantirFaturaAbertaAsync(antigo);
            antigo.Data = dataCompra;
            antigo.Valor = antigo.Valor < 0 ? -Math.Abs(valorTotal) : Math.Abs(valorTotal);
            antigo.DataCompra = dataCompra;
            antigo.DataVencimentoCartao = vencimentoExato
                ?? CartaoCreditoService.CalcularVencimento(cartao, dataCompra);
            antigo.Observacao = observacao ?? antigo.Observacao;

            await GarantirFaturaAbertaAsync(antigo);
            await SincronizarReembolsoAsync(antigo);
            await _db.SaveChangesAsync();
            return new List<Lancamento> { antigo };
        }

        // First installment or non-parceled: delete-and-recreate strategy
        var lancamentosParaExcluir = new List<Lancamento>();
        if (antigo.ParcelamentoId.HasValue)
        {
            if (atualizarFuturos)
            {
                // Delete all unconfirmed future installments + current
                lancamentosParaExcluir = await _db.Lancamentos
                    .Where(l => l.ParcelamentoId == antigo.ParcelamentoId.Value
                        && (!l.Confirmado || l.Id == lancamentoId))
                    .ToListAsync();
            }
            else
            {
                // Delete only current
                lancamentosParaExcluir.Add(antigo);
            }
        }
        else
        {
            lancamentosParaExcluir.Add(antigo);
        }

        // Delete linked reembolsos first
        var idsParaExcluir = lancamentosParaExcluir.Select(l => l.Id).ToList();
        var reembolsosVinculados = await _db.Reembolsos
            .Where(r => idsParaExcluir.Contains(r.LancamentoId))
            .ToListAsync();
        if (reembolsosVinculados.Any(r => r.Fechado))
            throw new InvalidOperationException("Reembolso já fechado na fatura; reabra a fatura para alterar.");
        _db.Reembolsos.RemoveRange(reembolsosVinculados);
        _db.Lancamentos.RemoveRange(lancamentosParaExcluir);
        await _db.SaveChangesAsync();

        // Create new installments with updated data
        return await CriarDespesaCartaoAsync(
            cartaoId, dataCompra, valorTotal, categoriaId, subcategoriaId,
            pessoaId, parcelas, reembolsoPessoaId, reembolsoVencimento,
            vencimentoExato, reembolsoContaId, ehEntrada, projetoId,
            reembolsoCategoriaId, reembolsoSubcategoriaId, observacao: observacao);
    }

    public async Task<List<Lancamento>> CriarParceladoAsync(
        LancamentoTipo tipo, Guid contaId, DateOnly primeiraData, decimal valorTotal, int parcelas,
        Guid categoriaId, Guid? subcategoriaId, Guid? pessoaId, Guid? projetoId = null)
    {
        Validar(valorTotal, primeiraData);
        if (parcelas < 1 || parcelas > 48)
            throw new ArgumentException("Quantidade de parcelas inválida.");

        var grupoId = parcelas > 1 ? Guid.NewGuid() : (Guid?)null;
        var valores = DividirValor(valorTotal, parcelas);
        var criados = new List<Lancamento>();

        for (var i = 0; i < parcelas; i++) await GarantirMesAbertoAsync(primeiraData.AddMonths(i), contaId);

        for (var i = 0; i < parcelas; i++)
        {
            var lancamento = new Lancamento
            {
                Data = primeiraData.AddMonths(i),
                Tipo = tipo,
                Valor = tipo == LancamentoTipo.Despesa ? -valores[i] : valores[i],
                ContaId = contaId,
                CategoriaId = categoriaId,
                SubcategoriaId = subcategoriaId,
                PessoaId = pessoaId,
                ParcelamentoId = grupoId,
                ParcelaAtual = parcelas > 1 ? i + 1 : null,
                TotalParcelas = parcelas > 1 ? parcelas : null,
                ProjetoId = projetoId
            };
            _db.Lancamentos.Add(lancamento);
            criados.Add(lancamento);
        }

        await _db.SaveChangesAsync();
        return criados;
    }

    public async Task<List<Lancamento>> CriarRecorrenteAsync(
        LancamentoTipo tipo, Guid? contaId, DateOnly primeiraData, decimal valor,
        RecorrenciaFrequencia frequencia, int repeticoes, Guid categoriaId, Guid? subcategoriaId, Guid? pessoaId,
        Guid? projetoId = null, bool confirmado = false, string? observacao = null)
    {
        Validar(valor, primeiraData);
        if (repeticoes < 1 || repeticoes > 120)
            throw new ArgumentException("Quantidade de repetições inválida.");

        var intervalo = frequencia switch
        {
            RecorrenciaFrequencia.Trimestral => 3,
            RecorrenciaFrequencia.Semestral => 6,
            RecorrenciaFrequencia.Anual => 12,
            _ => 1
        };
        var recorrenciaId = repeticoes > 1 ? Guid.NewGuid() : (Guid?)null;
        var criados = new List<Lancamento>();

        for (var i = 0; i < repeticoes; i++) await GarantirMesAbertoAsync(primeiraData.AddMonths(intervalo * i), contaId);

        for (var i = 0; i < repeticoes; i++)
        {
            var lancamento = new Lancamento
            {
                Data = primeiraData.AddMonths(intervalo * i),
                Tipo = tipo,
                Valor = tipo == LancamentoTipo.Despesa ? -Math.Abs(valor) : Math.Abs(valor),
                ContaId = contaId,
                CategoriaId = categoriaId,
                SubcategoriaId = subcategoriaId,
                PessoaId = pessoaId,
                RecorrenciaId = recorrenciaId,
                ParcelaAtual = repeticoes > 1 ? i + 1 : null,
                TotalParcelas = repeticoes > 1 ? repeticoes : null,
                ProjetoId = projetoId,
                Confirmado = confirmado,
                Observacao = observacao
            };
            _db.Lancamentos.Add(lancamento);
            criados.Add(lancamento);
        }

        await _db.SaveChangesAsync();
        return criados;
    }

    public async Task<List<Lancamento>> CriarDespesaComReembolsoAsync(
        Guid? contaId, DateOnly data, decimal valor, Guid categoriaId, Guid? subcategoriaId,
        Guid? pessoaId, Guid? projetoId, bool confirmado, string? observacao,
        int repeticoes, Guid reembolsoPessoaId, DateOnly reembolsoData)
    {
        if (reembolsoData < data)
            throw new ArgumentException("A data do reembolso não pode ser anterior à data da despesa.");

        var despesas = await CriarRecorrenteAsync(LancamentoTipo.Despesa, contaId, data, valor,
            RecorrenciaFrequencia.Mensal, repeticoes, categoriaId, subcategoriaId, pessoaId,
            projetoId, confirmado, observacao);
        var espelhos = await CriarRecorrenteAsync(LancamentoTipo.Receita, contaId, reembolsoData, valor,
            RecorrenciaFrequencia.Mensal, repeticoes, categoriaId, subcategoriaId, reembolsoPessoaId,
            projetoId, confirmado: false, observacao);

        for (var i = 0; i < despesas.Count; i++)
        {
            var referencia = Guid.NewGuid();
            despesas[i].ReferenciaId = referencia;
            espelhos[i].ReferenciaId = referencia;
        }
        await _db.SaveChangesAsync();
        return despesas;
    }

    public async Task AtualizarValorAsync(Guid id, decimal valorPositivo)
    {
        var lancamento = await _db.Lancamentos.FindAsync(id)
            ?? throw new InvalidOperationException("Lançamento não encontrado.");
        if (valorPositivo <= 0)
            throw new ArgumentException("Informe um valor maior que zero.");

        await GarantirFaturaAbertaAsync(lancamento);
        await GarantirMesAbertoAsync(lancamento.Data, lancamento.ContaId);
        await GarantirNaoConfirmadoAsync(new[] { lancamento });

        lancamento.Valor = lancamento.Valor < 0
            ? -Math.Abs(valorPositivo)
            : Math.Abs(valorPositivo);
        await SincronizarReembolsoAsync(lancamento);
        await _db.SaveChangesAsync();
    }

    public async Task ExcluirGrupoAsync(Guid grupoId, bool ehParcelamento)
    {
        var grupo = ehParcelamento
            ? await _db.Lancamentos.Where(l => l.ParcelamentoId == grupoId).ToListAsync()
            : await _db.Lancamentos.Where(l => l.RecorrenciaId == grupoId).ToListAsync();

        if (grupo.Count == 0)
            throw new InvalidOperationException("Grupo não encontrado.");

        var removiveis = grupo.Where(g => !g.Confirmado).ToList();
        if (removiveis.Count == 0)
            throw new LancamentoConfirmadoException(grupo);

        // Pares de reembolso (despesa <-> receita espelho compartilham ReferenciaId).
        var refs = removiveis.Where(g => g.ReferenciaId.HasValue)
            .Select(g => g.ReferenciaId!.Value).Distinct().ToList();
        if (refs.Count > 0)
        {
            var idsAtuais = removiveis.Select(g => g.Id).ToList();
            var pares = await _db.Lancamentos
                .Where(l => l.ReferenciaId != null && refs.Contains(l.ReferenciaId.Value)
                            && !idsAtuais.Contains(l.Id))
                .ToListAsync();
            var paresConfirmados = pares.Where(p => p.Confirmado).ToList();
            if (paresConfirmados.Count > 0)
                throw new LancamentoConfirmadoException(paresConfirmados);
            removiveis.AddRange(pares);
        }

        foreach (var item in removiveis) await GarantirFaturaAbertaAsync(item);
        foreach (var item in removiveis) await GarantirMesAbertoAsync(item.Data, item.ContaId);

        var removiveisIds = removiveis.Select(g => g.Id).ToList();
        var reembolsos = await _db.Reembolsos
            .Where(r => removiveisIds.Contains(r.LancamentoId))
            .ToListAsync();
        if (reembolsos.Any(r => r.Fechado))
            throw new InvalidOperationException("Reembolso já fechado na fatura; reabra a fatura para alterar.");

        _db.Reembolsos.RemoveRange(reembolsos);
        _db.Lancamentos.RemoveRange(removiveis);
        await _db.SaveChangesAsync();
    }

    private async Task<Guid?> SubcategoriaPagamentoIdAsync()
        => await _db.Subcategorias.AsNoTracking()
            .Where(s => s.IsProtected && s.Nome == "Cartão de crédito")
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync();

    private async Task GarantirNaoPagamentoFaturaAsync(IReadOnlyCollection<Lancamento> pernas)
    {
        var pagamentoId = await SubcategoriaPagamentoIdAsync();
        if (pagamentoId is not null &&
            pernas.Any(p => p.SubcategoriaId == pagamentoId && p.Tipo == LancamentoTipo.Transferencia))
            throw new InvalidOperationException(
                "Lançamento de pagamento de fatura só pode ser cancelado na fatura do cartão.");
    }

    private async Task GarantirFaturaAbertaAsync(Lancamento lancamento)
    {
        if (lancamento.CartaoCreditoId is null) return;

        DateOnly vencimento;
        if (lancamento.DataVencimentoCartao.HasValue)
        {
            vencimento = lancamento.DataVencimentoCartao.Value;
        }
        else
        {
            var dataRef = lancamento.Data;
            var cartao = await _db.CartoesCredito.FindAsync(lancamento.CartaoCreditoId);
            if (cartao is null) return;
            vencimento = CartaoCreditoService.CalcularVencimento(cartao, dataRef);
        }

        var fechada = await _db.Faturas.AnyAsync(f =>
            f.CartaoCreditoId == lancamento.CartaoCreditoId &&
            f.AnoReferencia == vencimento.Year &&
            f.MesReferencia == vencimento.Month &&
            f.Fechada);

        if (fechada)
            throw new InvalidOperationException("A fatura deste lançamento já está fechada.");
    }

    private async Task GarantirMesAbertoAsync(DateOnly data, Guid? contaId)
    {
        if (contaId is null) return;
        var fechado = await _db.MesesFechados.AnyAsync(m => m.ContaId == contaId.Value && m.Ano == data.Year && m.Mes == data.Month);
        if (fechado)
            throw new InvalidOperationException("Este mês está fechado para esta conta e não pode mais ser alterado.");
    }

    private async Task SincronizarReembolsoAsync(Lancamento despesa)
    {
        var reembolso = await _db.Reembolsos.SingleOrDefaultAsync(r => r.LancamentoId == despesa.Id);
        if (reembolso is null) return;
        if (reembolso.Fechado)
            throw new InvalidOperationException("Reembolso já fechado na fatura; reabra a fatura para alterar.");

        var magnitude = Math.Abs(despesa.Valor);
        reembolso.Valor = despesa.Valor > 0 ? -magnitude : magnitude;
        if (despesa.DataVencimentoCartao.HasValue)
            reembolso.Vencimento = despesa.DataVencimentoCartao.Value.AddDays(-1);
    }

    private static decimal[] DividirValor(decimal valorTotal, int parcelas)
    {
        var valorBase = Math.Round(valorTotal / parcelas, 2, MidpointRounding.AwayFromZero);
        var resultado = new decimal[parcelas];
        for (var i = 0; i < parcelas - 1; i++) resultado[i] = valorBase;
        resultado[parcelas - 1] = valorTotal - valorBase * (parcelas - 1);
        return resultado;
    }

    private static void Validar(decimal valor, DateOnly data)
    {
        if (data == default) throw new ArgumentException("Informe a data do lançamento.");
        if (valor <= 0) throw new ArgumentException("Informe um valor maior que zero.");
    }

    private Task GarantirNaoConfirmadoAsync(IEnumerable<Lancamento> pernas)
    {
        var confirmados = pernas.Where(p => p.Confirmado).ToList();
        if (confirmados.Count > 0)
            throw new LancamentoConfirmadoException(confirmados);
        return Task.CompletedTask;
    }
}
