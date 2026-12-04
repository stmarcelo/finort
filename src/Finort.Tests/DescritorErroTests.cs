using Finort.Services;

namespace Finort.Tests;

public class DescritorErroTests
{
    [Fact]
    public void Descrever_IncluiContextoECadeiaSemDuplicatas()
    {
        var inner = new InvalidOperationException("Duplicate entry 'x' for key 'Pessoas.Id'");
        var outer = new Exception("An error occurred while saving the entity changes.", inner);

        var texto = DescritorErro.Descrever(outer, "Falha ao copiar Pessoas (MySql)");

        Assert.Equal(
            "Falha ao copiar Pessoas (MySql) | An error occurred while saving the entity changes. | Duplicate entry 'x' for key 'Pessoas.Id'",
            texto);
    }

    [Fact]
    public void Descrever_SemContextoENaoDuplicaMensagemRepetida()
    {
        var inner = new Exception("mesma mensagem");
        var outer = new Exception("mesma mensagem", inner);

        Assert.Equal("mesma mensagem", DescritorErro.Descrever(outer));
    }

    [Fact]
    public void Descrever_MensagemExternaQueContemInterna_NaoRepeteInterna()
    {
        var inner = new Exception("Duplicate entry 'x' for key 'Pessoas.Id'");
        var outer = new Exception($"Falha ao salvar Pessoa. {inner.Message}", inner);

        var texto = DescritorErro.Descrever(outer);

        Assert.Equal(1, ContarOcorrencias(texto, outer.Message));
        Assert.Equal(1, ContarOcorrencias(texto, inner.Message));
        Assert.Equal(outer.Message, texto);
    }

    [Fact]
    public void Descrever_TodasAsMensagensVazias_RetornaFallback()
    {
        var inner = new Exception("   ");
        var outer = new Exception("", inner);

        Assert.Equal("Erro desconhecido", DescritorErro.Descrever(outer));
    }

    private static int ContarOcorrencias(string texto, string alvo)
    {
        var total = 0;
        var indice = 0;
        while ((indice = texto.IndexOf(alvo, indice, StringComparison.Ordinal)) >= 0)
        {
            total++;
            indice += alvo.Length;
        }
        return total;
    }
}
