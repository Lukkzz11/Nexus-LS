using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.BarTender.Models.Designer;
using NexusLS.BarTender.Services;
using NexusLS.Core.Etiquetas;

namespace NexusLS.BarTender.ViewModels;

/// <summary>
/// Padrão de impressão guardado neste computador: impressora, papel, ajuste de posição, desenho
/// e quantidades, para o operador não configurar tudo de novo a cada impressão.
/// </summary>
public partial class PreparacaoImpressaoViewModel
{
    private const int DescerMaximoMm = 30;

    private string? _caminhoPreferencias;
    private PredefinicaoImpressao? _predefinicao;
    private bool _impressoraDaPredefinicaoAplicada;

    /// <summary>Quantos milímetros empurrar o desenho para baixo, quando a impressora imprime alto demais.</summary>
    [ObservableProperty]
    private int _descerMm;

    /// <summary>Liga a memória da tela. Sem isto (testes), nada é lido nem gravado em disco.</summary>
    public void UsarPreferencias(string caminho)
    {
        _caminhoPreferencias = caminho;
        _predefinicao = PreferenciasBarTender.Carregar(caminho).Impressao;
        if (_predefinicao is not null) DescerMm = Math.Clamp(_predefinicao.DescerMm, 0, DescerMaximoMm);
    }

    partial void OnDescerMmChanged(int value) => EnvioConcluido = false;

    [RelayCommand]
    private void DescerMais() => DescerMm = Math.Min(DescerMaximoMm, DescerMm + 1);

    [RelayCommand]
    private void DescerMenos() => DescerMm = Math.Max(0, DescerMm - 1);

    [RelayCommand]
    private void SalvarPredefinicao()
    {
        if (_caminhoPreferencias is null) return;

        var preferencias = PreferenciasBarTender.Carregar(_caminhoPreferencias);
        var predefinicao = PredefinicaoDaTela() with { Fixada = true };
        var salvouNoProduto = false;

        if (Selecao is { } selecao && ModeloOriginal is { } modelo)
        {
            var tipo = selecao.TipoEtiquetaSelecionado;
            var nomeTipo = tipo.EhVinculada ? null : tipo.Nome;
            predefinicao = predefinicao with { TipoEtiqueta = nomeTipo };

            if (tipo.EhVinculada)
            {
                var desenho = JsonSerializer.Serialize(modelo, ModeloEtiquetaDesign.JsonOpts);
                var id = selecao.Produto.Id;

                if (!GerenciadorEtiquetasProdutoService.TemEtiquetaPersonalizada(id))
                    predefinicao = predefinicao with { ModeloJson = desenho };
                else if (GerenciadorEtiquetasProdutoService.CarregarEtiquetaProduto(id) is { } propria &&
                         JsonSerializer.Serialize(propria, ModeloEtiquetaDesign.JsonOpts) != desenho)
                {
                    // O produto tem etiqueta própria e a da tela é outra: a da tela passa a ser a dele.
                    if (!GerenciadorEtiquetasProdutoService.SalvarEtiquetaProduto(id, modelo))
                    {
                        _dialogo.Erro("Não consegui salvar o desenho da etiqueta neste produto. Nada foi alterado.", "Salvar como padrão");
                        return;
                    }
                    salvouNoProduto = true;
                }
            }

            preferencias.ImpressaoPorProduto[selecao.Produto.Id] = new PredefinicaoProduto(
                nomeTipo,
                selecao.Linhas.Where(l => l.TemQuantidade).ToDictionary(l => l.Tamanho, l => l.Quantidade));
        }

        preferencias.Impressao = predefinicao;
        if (!preferencias.Salvar(_caminhoPreferencias))
        {
            _dialogo.Erro("Não consegui gravar o padrão neste computador. Tente de novo.", "Salvar como padrão");
            return;
        }

        _predefinicao = predefinicao;
        MensagemStatus = "Padrão salvo: impressora, papel, ajuste, desenho e quantidades voltam assim na próxima vez." +
                         (salvouNoProduto ? " O desenho também ficou salvo neste produto." : "");
    }

    /// <summary>Impressora, papel e ajuste que estão na tela, mantendo o desenho já salvo.</summary>
    private PredefinicaoImpressao PredefinicaoDaTela() =>
        new(ImpressoraSelecionada, MidiaAtual with { Nome = NomeMidia }, DescerMm,
            _predefinicao?.Fixada ?? false, _predefinicao?.TipoEtiqueta, _predefinicao?.ModeloJson);

    /// <summary>
    /// Depois de imprimir: enquanto ninguém clicou em "Salvar como padrão", a tela lembra o último
    /// papel usado. Com um padrão salvo, imprimir não mexe nele.
    /// </summary>
    private void LembrarUltimaImpressao()
    {
        if (_caminhoPreferencias is null || _predefinicao?.Fixada == true) return;

        _predefinicao = PredefinicaoDaTela();
        var preferencias = PreferenciasBarTender.Carregar(_caminhoPreferencias);
        preferencias.Impressao = _predefinicao;
        preferencias.Salvar(_caminhoPreferencias);
    }

    /// <summary>Desenho salvo no padrão, para produtos sem etiqueta própria. Nulo se não há.</summary>
    public ModeloEtiquetaDesign? ModeloPadrao()
    {
        if (_predefinicao?.ModeloJson is not { } json) return null;
        try
        {
            return JsonSerializer.Deserialize<ModeloEtiquetaDesign>(json, ModeloEtiquetaDesign.JsonOpts);
        }
        catch (JsonException ex)
        {
            App.Log($"Desenho padrão ilegível: {ex.Message}");
            return null;
        }
    }

    /// <summary>Põe numa seleção nova o tipo e (se pedido) as quantidades salvos.</summary>
    public void AplicarPadraoNaSelecao(SelecaoImpressaoViewModel selecao, bool comQuantidades)
    {
        if (_caminhoPreferencias is null) return;

        var preferencias = PreferenciasBarTender.Carregar(_caminhoPreferencias);
        var id = selecao.Produto.Id;
        var doProduto = preferencias.ImpressaoPorProduto.GetValueOrDefault(id);

        // Produto já salvo manda; senão, o tipo do padrão vale só para quem não tem etiqueta própria.
        var nome = doProduto is not null ? doProduto.TipoEtiqueta
            : GerenciadorEtiquetasProdutoService.TemEtiquetaPersonalizada(id) ? null
            : _predefinicao?.TipoEtiqueta;
        selecao.TipoEtiquetaSelecionado =
            OpcaoTipoEtiqueta.ListaPadrao.FirstOrDefault(t => t.Nome == nome) ?? OpcaoTipoEtiqueta.Vinculada;

        if (comQuantidades && doProduto is { Quantidades.Count: > 0 })
            selecao.UsarQuantidades(doProduto.Quantidades);
    }

    /// <summary>Volta a impressora e o papel salvos. Falso quando não há papel salvo.</summary>
    private bool AplicarPredefinicao()
    {
        if (_predefinicao is null) return false;

        // A impressora só é trocada na primeira vez: depois vale o que o operador escolher na tela.
        if (!_impressoraDaPredefinicaoAplicada && _predefinicao.Impressora is { } nome && ImpressorasInstaladas.Contains(nome))
        {
            ImpressoraSelecionada = nome;
            _impressoraDaPredefinicaoAplicada = true;
        }

        if (_predefinicao.Midia is not { } salva) return false;

        var midia = MidiasDisponiveis.FirstOrDefault(m => MedidasIguais(m, salva));
        if (midia is null)
        {
            MidiasDisponiveis.Insert(0, salva);
            midia = salva;
        }

        MidiaSelecionada = midia;
        CarregarMidia(midia);
        return true;
    }

    /// <summary>
    /// O que vai de fato para a impressora. Com ajuste, o desenho encolhe o mesmo tanto que desce,
    /// para o rodapé não ser cortado no fim da etiqueta.
    /// </summary>
    private (PerfilMidia Midia, ModeloEtiquetaDesign Modelo) ParaEnvio()
    {
        var midia = MidiaAtual;
        var modelo = ModeloParaMidia!;
        var descer = Math.Min(DescerMm, Math.Max(0, midia.AlturaEtiquetaMm - 10));
        if (descer <= 0 || !midia.EhRolo || ModeloOriginal is null) return (midia, modelo);

        var altura = midia.AlturaEtiquetaMm - descer;
        return (
            midia with { AlturaEtiquetaMm = altura, MargemSuperiorMm = midia.MargemSuperiorMm + descer },
            ModeloMidiaService.Ajustar(ModeloOriginal, midia.LarguraEtiquetaMm, altura).Modelo);
    }
}
