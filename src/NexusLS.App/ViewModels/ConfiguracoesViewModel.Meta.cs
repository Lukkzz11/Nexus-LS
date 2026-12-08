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
        var porVendedor = ConfiguracaoMeta.LerPorVendedor(MetaPorVendedor, out var erro);
        if (erro is not null) { MensagemMeta = erro; MensagemMetaEhErro = true; return; }
        try
        {
            _meta.Salvar(new ConfiguracaoMeta(MetaLigada, fixo, porVendedor.Count > 0 ? porVendedor : null));
            MensagemMeta = MetaLigada ? "Salvo. A barra da meta aparece no PDV e no Início." : "Salvo. A meta do dia está desligada.";
            MensagemMetaEhErro = false;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            MensagemMeta = "Não deu para salvar: " + ex.Message;
            MensagemMetaEhErro = true;
        }
    }
}
