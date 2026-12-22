using System.Diagnostics;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Services;
using NexusLS.Movel.Celular;

namespace NexusLS.App.Celular;

/// <summary>O que o celular pede a este computador: imprimir o relatório, completar o fechamento e desligar.</summary>
public sealed class PcDaLoja : IPcDaLoja
{
    private readonly ContainerDeServicos _servicos;

    public PcDaLoja(ContainerDeServicos servicos) => _servicos = servicos;

    public bool VendaEmAndamento => Aparencia.GerenciadorDeDesempenho.VendaEmAndamento;

    public Task ImprimirRelatorioAsync(DateTime dia) => _servicos.Cupons.ImprimirRelatorioDoDiaAsync(dia);

    public async Task DepoisDeFecharCaixaAsync()
    {
        var hoje = DateTime.Today;
        var relatorio = await _servicos.RelatorioCaixa.GerarAsync(hoje, hoje);
        var loja = await _servicos.Configuracao.ObterAsync();
        var pdf = NexusLS.Core.Pdf.DocumentosPdf.RelatorioCaixa(relatorio, loja);
        NexusLS.Core.Pdf.DocumentosPdf.Registrar(RelatorioCaixaPdf.NomeDoArquivo(relatorio), pdf, "Caixa", hoje.ToString("yyyy-MM"));
        // Envios para a nuvem em segundo plano: o celular não precisa esperar a internet.
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                Views.SincronizarNuvem.EnviarAgora();
                await _servicos.NuvemLoja.EnviarNoFechamentoAsync();
            }
            catch (Exception ex) { RegistroDeLog.Falha("enviar para a nuvem depois do fechamento pelo celular", ex); }
        });
    }

    // /t dá tempo de quem está no computador ver o aviso do Windows; "shutdown /a" cancela.
    public void Desligar(int segundos) => Executar($"/s /t {segundos} /c \"Desligamento pedido pelo celular no Nexus\"");

    public void CancelarDesligamento() => Executar("/a");

    private static void Executar(string argumentos)
    {
        var caminho = System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe");
        Process.Start(new ProcessStartInfo(caminho, argumentos) { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
    }
}
