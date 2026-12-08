using CommunityToolkit.Mvvm.ComponentModel;
using NexusLS.Core.Metas;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Meta do dia no PDV (8.4): barra que enche a cada venda; ao bater, avisa a tela para soltar o confete.</summary>
public partial class PdvViewModel
{
    [ObservableProperty] private bool _metaVisivel;
    [ObservableProperty] private double _metaFracao;
    [ObservableProperty] private string _metaTexto = "";
    [ObservableProperty] private bool _metaBatida;

    /// <summary>Lê a configuração da meta (trocável nos testes).</summary>
    public Func<ConfiguracaoMeta> LerConfiguracaoMeta { get; set; } =
        () => new ConfiguracaoMetaStore(ConfiguracaoMetaStore.CaminhoPadrao()).Ler();

    /// <summary>A meta foi batida por esta venda: a tela solta o confete (1 s) e mostra a mensagem, sem travar o caixa.</summary>
    public event Action? MetaBateu;

    private SituacaoMeta? _situacaoMeta;

    /// <summary>Recalcula a barra. <paramref name="aposVenda"/>: se a venda fez a meta virar batida, avisa.</summary>
    public async Task AtualizarMetaAsync(bool aposVenda = false)
    {
        try
        {
            var config = LerConfiguracaoMeta();
            if (!config.Ligada || !config.MostrarNoPdv) { MetaVisivel = false; _situacaoMeta = null; return; }
            var hoje = DateTime.Today;
            // Quem tem meta própria (Configurações > Meta do dia) vê o próprio resultado; os demais, o da loja.
            var vendedor = NexusLS.Core.Services.OperadorAtual.Nome;
            var propria = config.DoVendedor(vendedor);
            var totais = await _vendas.TotaisPorDiaAsync(hoje.AddDays(-7 * MetaDoDia.Semanas), hoje, propria > 0 ? vendedor : null);
            var meta = propria > 0 ? propria : MetaDoDia.Valendo(config, totais, hoje);
            if (meta <= 0) { MetaVisivel = false; _situacaoMeta = null; return; }
            var depois = new SituacaoMeta(totais.TryGetValue(hoje, out var feito) ? feito : 0, meta);
            var antes = _situacaoMeta;
            _situacaoMeta = depois;
            MetaFracao = depois.Fracao;
            MetaBatida = depois.Batida;
            MetaTexto = depois.Batida
                ? $"Meta batida! {Dinheiro.Formatar(depois.FeitoCentavos)} de {Dinheiro.Formatar(meta)}"
                : $"Meta do dia: {Dinheiro.Formatar(depois.FeitoCentavos)} de {Dinheiro.Formatar(meta)} · falta {Dinheiro.Formatar(depois.FaltaCentavos)}";
            MetaVisivel = true;
            if (aposVenda && antes is not null && MetaDoDia.BateuAgora(antes, depois)) MetaBateu?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("calcular a meta do dia", ex);
        }
    }
}
