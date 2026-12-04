using Finort.Data;
using Finort.Models.Financeiro;
using Microsoft.EntityFrameworkCore;

namespace Finort.Services;

/// <summary>Leituras usadas pelos componentes de seleção. Cada consulta cria o próprio
/// contexto, porque no Blazor Server vários selects inicializam em paralelo e um
/// DbContext escoped compartilhado lançaria "A second operation was started...".
/// Os dados servem só para montar opções; não são rastreados para edição.</summary>
public sealed class SelecaoLeituraService
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public SelecaoLeituraService(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public async Task<List<Pessoa>> PessoasAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await new PessoaService(db).ListarAsync();
    }

    public async Task<List<Conta>> ContasAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await new ContaService(db).ListarAsync();
    }

    public async Task<List<CartaoCredito>> CartoesAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await new CartaoCreditoService(db).ListarAsync();
    }

    public async Task<List<Categoria>> CategoriasAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await new CategoriaService(db).ListarAsync();
    }

    public async Task<List<Projeto>> ProjetosAtivosAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await new ProjetoService(db).ListarAtivosAsync();
    }

    public async Task<Projeto?> ProjetoAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await new ProjetoService(db).ObterAsync(id);
    }
}
