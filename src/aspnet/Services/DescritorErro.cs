namespace Finort.Services;

/// <summary>Monta uma descrição legível de uma exceção incluindo contexto e toda a
/// cadeia de <see cref="Exception.InnerException"/>, útil para exibir o erro real
/// (ex.: detalhe do MySQL) em vez da mensagem genérica do EF.</summary>
public static class DescritorErro
{
    public static string Descrever(Exception ex, string? contexto = null)
    {
        var partes = new List<string>();

        Adicionar(partes, contexto);

        for (var atual = ex; atual is not null; atual = atual.InnerException)
            Adicionar(partes, atual.Message);

        return partes.Count == 0 ? "Erro desconhecido" : string.Join(" | ", partes);
    }

    private static void Adicionar(List<string> partes, string? mensagem)
    {
        var texto = mensagem?.Trim();
        if (string.IsNullOrEmpty(texto)) return;

        // Evita duplicação exata e também quando a mensagem já está contida em
        // outra já coletada (ex.: wrapper que embute a mensagem da inner exception).
        foreach (var existente in partes)
            if (existente.Contains(texto, StringComparison.Ordinal)) return;

        partes.Add(texto);
    }
}
