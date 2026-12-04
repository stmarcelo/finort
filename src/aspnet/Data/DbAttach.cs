using Microsoft.EntityFrameworkCore;

namespace Finort.Data;

public static class DbAttach
{
    /// <summary>Garante que a entidade vinda da UI seja persistida mesmo tendo sido
    /// carregada por outro contexto (cada componente/serviço tem o seu). Marcar só a
    /// entidade como Modified evita arrastar navegações para o SaveChanges.</summary>
    public static void ParaAtualizacao<T>(AppDbContext db, T entidade) where T : class
    {
        var entry = db.Entry(entidade);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Modified;
    }
}
