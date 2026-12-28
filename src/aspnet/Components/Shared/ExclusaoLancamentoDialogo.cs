using Finort.Models.Financeiro;
using Finort.Services;
using MudBlazor;

namespace Finort.Components.Shared;

public enum ResultadoExclusaoLancamento
{
    Cancelar,
    ApenasEste,
    TodosDoGrupo
}

public static class ExclusaoLancamentoDialogo
{
    public static async Task<ResultadoExclusaoLancamento> ConfirmarAsync(
        IDialogService dialogService, LancamentoService lancamentoService, Lancamento lancamento)
    {
        var grupoId = lancamento.ParcelamentoId ?? lancamento.RecorrenciaId;
        var temOutrosNaoConfirmados = grupoId.HasValue
            && await lancamentoService.TemOutrosNaoConfirmadosNoGrupoAsync(lancamento.Id, grupoId.Value);

        if (temOutrosNaoConfirmados)
        {
            var ehParcelamento = lancamento.ParcelamentoId.HasValue;
            var grupo = ehParcelamento ? "deste parcelamento" : "desta repetição";
            var confirm = await dialogService.ShowMessageBox(
                ehParcelamento ? "Excluir parcelamento" : "Excluir repetição",
                $"Deseja apagar todos os lançamentos não confirmados {grupo}?",
                "Sim, apagar todos", "Não, apenas este", "Cancelar",
                new DialogOptions { MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });

            return confirm switch
            {
                true => ResultadoExclusaoLancamento.TodosDoGrupo,
                false => ResultadoExclusaoLancamento.ApenasEste,
                null => ResultadoExclusaoLancamento.Cancelar
            };
        }

        var confirmar = await dialogService.ShowMessageBox(
            "Excluir lançamento",
            $"Excluir lançamento de {lancamento.Data:dd/MM/yyyy} ({lancamento.Valor.ToString("N2")})?",
            "Excluir", null, "Cancelar",
            new DialogOptions { MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });

        return confirmar == true
            ? ResultadoExclusaoLancamento.ApenasEste
            : ResultadoExclusaoLancamento.Cancelar;
    }
}
