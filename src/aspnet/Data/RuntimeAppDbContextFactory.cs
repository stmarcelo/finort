using Finort.Services;
using Microsoft.EntityFrameworkCore;

namespace Finort.Data;

/// <summary>Cria contextos independentes com o provider configurado no momento
/// (<see cref="DatabaseConfigStore"/>), para leituras que não devem compartilhar o
/// DbContext escoped do circuito Blazor Server.</summary>
public sealed class RuntimeAppDbContextFactory : IDbContextFactory<AppDbContext>
{
    private static readonly Version MySqlVersion = new(8, 0, 36);
    private readonly DatabaseConfigStore _store;

    public RuntimeAppDbContextFactory(DatabaseConfigStore store) => _store = store;

    public AppDbContext CreateDbContext()
    {
        var config = _store.Get();
        return string.Equals(config.Provider, "MySql", StringComparison.OrdinalIgnoreCase)
            ? new MySqlAppDbContext(DbContextOptionsBuilderFactory.Build<MySqlAppDbContext>(
                config, new MySqlServerVersion(MySqlVersion)))
            : new AppDbContext(DbContextOptionsBuilderFactory.Build<AppDbContext>(config));
    }
}
