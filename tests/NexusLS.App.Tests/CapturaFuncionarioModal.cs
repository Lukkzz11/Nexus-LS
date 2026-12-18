using System.IO;
using System.Windows.Controls;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Prints da janela do funcionário (só roda com NEXUSLS_PRINTS) e checagem de que as abas ligam no ViewModel.</summary>
public sealed class CapturaFuncionarioModal : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Abas_pagamento_e_arquivos_funcionam_no_viewmodel_e_geram_prints()
    {
        var serv = new FuncionarioService(_banco.Fabrica);
        var extras = new FuncionarioExtrasService(_banco.Fabrica);
        await serv.CriarPrimeiroAdministradorAsync("Lucas Silva", "1234");
        var carla = await serv.CadastrarAsync(new DadosFuncionario("Carla Mendes", PerfilFuncionario.Vendedor, default, "Vendedora", "(13) 99999-1111"), "2222");

        FuncionariosViewModel? vm = null;
        Capturador.Rodar(() =>
        {
            vm = new FuncionariosViewModel(serv, () => Task.FromResult(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["Carla Mendes"] = 482_590 }));
            vm.UsarExtras(extras);
        });
        await vm!.Carregamento;
        var f = vm.Funcionarios.First(x => x.Nome == "Carla Mendes");
        Capturador.Rodar(() => vm.EditarCommand.Execute(f));
        await Task.Delay(400);

        Assert.True(vm.AbasLiberadas);
        Capturador.Rodar(() => { vm.SalarioTexto = "2.000,00"; vm.ValeTransporteTexto = "200,00"; vm.ChavePix = "carla@email.com"; });
        Capturador.Rodar(() => { vm.TipoLancamentoNovo = "Vale / adiantamento"; vm.ValorLancamentoTexto = "150,00"; vm.MotivoLancamentoNovo = "Adiantamento"; vm.LancarCommand.Execute(null); });
        await Task.Delay(500);
        Assert.Single(vm.LancamentosDoPeriodo);

        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        for (var aba = 0; aba < 4; aba++)
        {
            var i = aba;
            Capturador.DesenharJanela(() =>
            {
                var j = new FuncionarioFormWindow(vm);
                ((TabControl)j.FindName("Abas")).SelectedIndex = i;
                return j;
            }, Path.Combine(saida, $"funcionario-modal-{i + 1}.png"), 960, 780);
        }
    }
}
