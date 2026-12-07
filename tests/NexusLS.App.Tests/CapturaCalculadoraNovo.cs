using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaCalculadoraNovo
{
    private static string? Saida()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Gera_calculadora()
    {
        var saida = Saida();
        if (saida is null) return;

        CalculadoraPrecosViewModel? vm = null;
        Capturador.Rodar(() =>
        {
            vm = new CalculadoraPrecosViewModel
            {
                CustoCompra = "26,00",
                FreteReais = "1,50",
                ImpostosPct = "6",
                TaxaPagamentoPct = "3",
                MargemPct = "50",
                MargemAtacadoPct = "25"
            };
        });

        CalculadoraPrecosView Tela() => new() { DataContext = vm };
        Capturador.Desenhar(Tela, Path.Combine(saida, "calculadora-claro.png"), 1500, 860);

        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "calculadora-escuro.png"), 1500, 860);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
