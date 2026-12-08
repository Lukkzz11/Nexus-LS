using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Metas;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Configurações › Vendas › Meta do dia (8.4): ligar/desligar, valor fixo da loja (vazio = sugerida pela média das últimas
/// semanas) e a meta de cada vendedor, uma por linha ("Ana = 800,00"). Fica neste computador.
/// </summary>
public partial class ConfiguracoesViewModel
{
    private ConfiguracaoMetaStore? _meta;

    [ObservableProperty] private bool _metaLigada = true;
    [ObservableProperty] private string _metaValorFixo = "";
    [ObservableProperty] private string _metaPorVendedor = "";
    [ObservableProperty] private bool _metaMostrarNoPdv = true;
    [ObservableProperty] private bool _metaMostrarNoInicio = true;
    [ObservableProperty] private bool _metaMostrarPulso = true;
    [ObservableProperty] private bool _metaMostrarNoResumo = true;
    [ObservableProperty] private string _metaSemana = "";
    [ObservableProperty] private string _metaMes = "";
    [ObservableProperty] private string _mensagemMeta = "";
    [ObservableProperty] private bool _mensagemMetaEhErro;

    public bool TemMeta => _meta is not null;

    public void UsarMeta(ConfiguracaoMetaStore store)
    {
        _meta = store;
        var c = store.Ler();
        MetaLigada = c.Ligada;
        MetaValorFixo = c.ValorFixoCentavos > 0 ? Dinheiro.Formatar(c.ValorFixoCentavos).Replace("R$ ", "") : "";
        MetaPorVendedor = ConfiguracaoMeta.TextoPorVendedor(c.PorVendedor);
        MetaMostrarNoPdv = c.MostrarNoPdv;
        MetaMostrarNoInicio = c.MostrarNoInicio;
        MetaMostrarPulso = c.MostrarPulso;
        MetaMostrarNoResumo = c.MostrarNoResumo;
        MetaSemana = c.MetaSemanaCentavos > 0 ? Dinheiro.Formatar(c.MetaSemanaCentavos).Replace("R$ ", "") : "";
        MetaMes = c.MetaMesCentavos > 0 ? Dinheiro.Formatar(c.MetaMesCentavos).Replace("R$ ", "") : "";
        OnPropertyChanged(nameof(TemMeta));
    }

    [RelayCommand]
    private void SalvarMeta()
    {
        if (_meta is null) return;
        long fixo = 0;
        if (!string.IsNullOrWhiteSpace(MetaValorFixo) && (!Dinheiro.TentarConverter(MetaValorFixo.Trim(), out fixo) || fixo < 0))
        {
            MensagemMeta = "Escreva o valor da meta assim: 1500,00 (ou deixe vazio para a meta sugerida).";
            MensagemMetaEhErro = true;
            return;
        }
        long semana = 0, mes = 0;
        if (!string.IsNullOrWhiteSpace(MetaSemana) && (!Dinheiro.TentarConverter(MetaSemana.Trim(), out semana) || semana < 0))
        {
            MensagemMeta = "Escreva a meta da semana assim: 8000,00 (ou deixe vazio para não ter meta da semana).";
            MensagemMetaEhErro = true;
            return;
        }
        if (!string.IsNullOrWhiteSpace(MetaMes) && (!Dinheiro.TentarConverter(MetaMes.Trim(), out mes) || mes < 0))
        {
            MensagemMeta = "Escreva a meta do mês assim: 30000,00 (ou deixe vazio para não ter meta do mês).";
            MensagemMetaEhErro = true;
            return;
        }
        var porVendedor = ConfiguracaoMeta.LerPorVendedor(MetaPorVendedor, out var erro);
        if (erro is not null) { MensagemMeta = erro; MensagemMetaEhErro = true; return; }
        try
        {
            _meta.Salvar(new ConfiguracaoMeta(MetaLigada, fixo, porVendedor.Count > 0 ? porVendedor : null,
                MetaMostrarNoPdv, MetaMostrarNoInicio, MetaMostrarPulso, MetaMostrarNoResumo, semana, mes));
            MensagemMeta = MetaLigada ? "Salvo. As mudanças aparecem na próxima vez que abrir o PDV ou o Início." : "Salvo. As metas estão desligadas.";
            MensagemMetaEhErro = false;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            MensagemMeta = "Não deu para salvar: " + ex.Message;
            MensagemMetaEhErro = true;
        }
    }
}
