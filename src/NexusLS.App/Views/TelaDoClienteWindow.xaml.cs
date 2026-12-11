using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Core.Vitrine;
using NexusLS.Core.Diagnostico;

namespace NexusLS.App.Views;

/// <summary>
/// A tela virada para o cliente: espelha o carrinho do PDV (itens e total), sem nada que dê para clicar. Abre no segundo
/// monitor, se houver. Só mostra o que é da compra: nada de custo, cliente, dívida ou caixa.
/// <para>
/// Animações (quadro a quadro, só enquanto alguma está acontecendo): cada item novo entra deslizando com um brilho,
/// o TOTAL sobe contando até o valor novo, no pagamento o total dá um destaque quando o desconto o muda, e no fim da
/// venda a lista desce e some, o ✓ se desenha e o agradecimento sobe com o valor pago. Ao começar a venda seguinte o
/// "Seja bem-vindo!" volta suave. Com as animações do Windows desligadas, tudo aparece pronto.
/// </para>
/// </summary>
public partial class TelaDoClienteWindow : Window
{
    private static TelaDoClienteWindow? _aberta;

    private readonly PdvViewModel _pdv;
    private readonly Stopwatch _relogio = Stopwatch.StartNew();
    private bool _rodando;

    // Total: o valor mostrado corre de _totalDe até _totalPara.
    private long _totalDe, _totalPara;
    private double _inicioTotal = double.NegativeInfinity, _inicioDestaque = double.NegativeInfinity;
    private readonly ScaleTransform _escalaTotal = new(1, 1);

    // Itens que acabaram de entrar: a linha ainda vai carregar; quando carregar, começa a animação dela.
    private readonly HashSet<object> _novos = new();
    private readonly List<(ListBoxItem Linha, TranslateTransform Desloc, SolidColorBrush Brilho, double Inicio)> _itens = new();
    private static readonly Color CorBrilho = Color.FromRgb(0x25, 0x63, 0xEB);

    // Fim da venda e volta do "Seja bem-vindo!".
    private double _inicioSucesso = double.NegativeInfinity, _inicioBemVindo = double.NegativeInfinity;
    private readonly TranslateTransform _descidaFoto = new(), _subidaTitulo = new(), _subidaValor = new(), _subidaBemVindo = new();
    private EtapaPdv _etapaAnterior;

    private static readonly NexusLS.App.Aparencia.CurvaCss CurvaItem = new(0.2, 0.8, 0.2, 1);
    private const double DuracaoTotal = 0.45, DuracaoDestaque = 0.5, DuracaoItem = 0.9, DuracaoSucesso = 1.35, DuracaoBemVindo = 0.5;

    // Tela de descanso: depois de X minutos sem venda vira vitrine; volta no primeiro item bipado ou ao abrir uma venda.
    private readonly Func<ConfiguracaoTelaDeDescanso>? _configDescanso;
    private readonly Func<Task<DadosDoDescanso>>? _carregarDescanso;
    private readonly DispatcherTimer _vigiaDescanso = new() { Interval = TimeSpan.FromSeconds(5) };
    private DateTime _ultimaAtividade;
    private bool _montandoDescanso, _fechada;

    /// <summary>O relógio da tela de descanso (os testes trocam para não esperar minutos).</summary>
    public Func<DateTime> Relogio
    {
        get => _relogioDescanso;
        set { _relogioDescanso = value; _ultimaAtividade = value(); }
    }
    private Func<DateTime> _relogioDescanso = () => DateTime.Now;

    public TelaDoClienteWindow(PdvViewModel pdv, string nomeDaLoja,
        Func<ConfiguracaoTelaDeDescanso>? configDescanso = null, Func<Task<DadosDoDescanso>>? carregarDescanso = null,
        Func<int, Task<string?>>? fotoDoProduto = null)
    {
        InitializeComponent();
        _fotoDoProduto = fotoDoProduto;
        _pdv = pdv;
        _configDescanso = configDescanso;
        _carregarDescanso = carregarDescanso;
        _ultimaAtividade = Relogio();
        DataContext = pdv;
        Loja.Text = nomeDaLoja;

        Total.RenderTransform = _escalaTotal;
        FotoLista.RenderTransform = _descidaFoto;
        ObrigadoTitulo.RenderTransform = _subidaTitulo;
        ObrigadoValor.RenderTransform = _subidaValor;
        BemVindo.RenderTransform = _subidaBemVindo;

        _etapaAnterior = pdv.Etapa;
        _totalDe = _totalPara = TotalDoPdv();
        PreencherObrigado();
        Quadro(Agora());

        void AoMudarItens(object? s, NotifyCollectionChangedEventArgs e)
        {
            Atividade();
            if (e.Action == NotifyCollectionChangedAction.Reset) _novos.Clear();
            if (e.NewItems is not { Count: > 0 }) return;
            foreach (var item in e.NewItems) _novos.Add(item!);
            Lista.ScrollIntoView(e.NewItems[^1]);
            if (e.NewItems[^1] is ItemCarrinhoViewModel novo) _ = DestacarAsync(novo);
        }
        pdv.Itens.CollectionChanged += AoMudarItens;
        pdv.PropertyChanged += AoMudarPdv;
        _vigiaDescanso.Tick += async (_, _) => await VerificarDescansoAsync();
        if (configDescanso is not null && carregarDescanso is not null) _vigiaDescanso.Start();
        Closed += (_, _) =>
        {
            _fechada = true;
            _vigiaDescanso.Stop();
            Descanso.Parar();
            pdv.Itens.CollectionChanged -= AoMudarItens;
            pdv.PropertyChanged -= AoMudarPdv;
            Parar();
            if (ReferenceEquals(_aberta, this)) _aberta = null;
        };
    }

    private readonly Func<int, Task<string?>>? _fotoDoProduto;

    /// <summary>8.4: o item que acabou de entrar aparece grande com a foto por um instante.</summary>
    public async Task<bool> DestacarAsync(ItemCarrinhoViewModel item)
    {
        string? foto = null;
        if (_fotoDoProduto is not null)
        {
            try { foto = await _fotoDoProduto(item.Linha.ProdutoId); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("achar a foto do item (tela do cliente)", ex); }
        }
        if (_fechada) return false;
        var nome = item.Nome + (item.Linha.Tamanho == NexusLS.Core.Models.Tamanhos.SemTamanho ? "" : $"  ·  tam. {item.Linha.Tamanho}");
        return Destaque.Mostrar(nome, "R$ " + item.TotalTexto, foto);
    }

    /// <summary>Abre, ou fecha se já estiver aberta.</summary>
    public static void Alternar(PdvViewModel pdv, string nomeDaLoja, Window? dono,
        Func<ConfiguracaoTelaDeDescanso>? configDescanso = null, Func<Task<DadosDoDescanso>>? carregarDescanso = null,
        Func<int, Task<string?>>? fotoDoProduto = null)
    {
        if (_aberta is not null) { _aberta.Close(); return; }

        _aberta = new TelaDoClienteWindow(pdv, nomeDaLoja, configDescanso, carregarDescanso, fotoDoProduto) { Owner = dono };
        _aberta.ContentRendered += (s, _) =>
        {
            var janela = (Window)s!;
            var antes = (janela.Left, janela.Top);
            TelasPix.MoverParaOutroMonitor(janela);
            // Só ocupa a tela toda quando foi mesmo para o outro monitor; com um monitor só, fica numa janela comum.
            if ((janela.Left, janela.Top) != antes) janela.WindowState = WindowState.Maximized;
        };
        _aberta.Show();
        dono?.Activate();
    }

    // ==================== O QUE O PDV AVISA ====================

    private void AoMudarPdv(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PdvViewModel.Etapa):
            case nameof(PdvViewModel.CarrinhoVazio):
                Atividade();
                break;
        }
        switch (e.PropertyName)
        {
            case nameof(PdvViewModel.SubtotalTexto):
            case nameof(PdvViewModel.TotalFinalTexto):
                MudarTotal(TotalDoPdv(), destacar: _pdv.EmPagamento && e.PropertyName == nameof(PdvViewModel.TotalFinalTexto));
                break;
            case nameof(PdvViewModel.Etapa):
                MudouEtapa();
                break;
        }
    }

    private void MudouEtapa()
    {
        var antes = _etapaAnterior;
        _etapaAnterior = _pdv.Etapa;

        if (_pdv.EmPagamento)
        {
            // Os itens não mudam mais até o fim: guarda a foto da lista para ela poder "descer" depois.
            FotografarLista();
            MudarTotal(TotalDoPdv(), destacar: false);
        }
        else if (_pdv.EmSucesso)
        {
            PreencherObrigado();
            _inicioSucesso = Inicio();
            if (FotoLista.Source is not null) FotoLista.Visibility = Visibility.Visible;
            _totalDe = _totalPara = 0;
            _inicioTotal = double.NegativeInfinity;
            Rodar();
        }
        else
        {
            if (antes == EtapaPdv.Sucesso)
            {
                _inicioBemVindo = Inicio();
                Rodar();
            }
            if (antes == EtapaPdv.Pagamento) MudarTotal(TotalDoPdv(), destacar: false); // desistiu do pagamento: volta ao subtotal
        }
    }

    private long TotalDoPdv()
    {
        var texto = _pdv.EmPagamento && _pdv.TotalFinalTexto.Length > 0 ? _pdv.TotalFinalTexto : _pdv.SubtotalTexto;
        return Dinheiro.TentarConverter(texto, out var centavos) ? centavos : 0;
    }

    private void MudarTotal(long novo, bool destacar)
    {
        if (novo == _totalPara) return;
        _totalDe = TotalMostrado(Agora());
        _totalPara = novo;
        _inicioTotal = Inicio();
        if (destacar) _inicioDestaque = Inicio();
        Rodar();
    }

    private void PreencherObrigado()
    {
        var valor = _pdv.SucessoTotalCliente.Length > 0 ? "Total " + _pdv.SucessoTotalCliente : "";
        if (_pdv.SucessoTrocoCliente.Length > 0) valor += "  ·  Troco " + _pdv.SucessoTrocoCliente;
        ObrigadoValor.Text = valor;
        ObrigadoValor.Visibility = valor.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FotografarLista()
    {
        FotoLista.Source = null;
        if (Lista.ActualWidth < 1 || Lista.ActualHeight < 1 || _pdv.Itens.Count == 0) return;
        var dpi = VisualTreeHelper.GetDpi(Lista);
        var foto = new RenderTargetBitmap(
            (int)Math.Ceiling(Lista.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(Lista.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        foto.Render(Lista);
        foto.Freeze();
        FotoLista.Source = foto;
    }

    private void Item_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ListBoxItem linha || !_novos.Remove(linha.DataContext)) return;
        var desloc = new TranslateTransform();
        var brilho = new SolidColorBrush(Colors.Transparent);
        linha.RenderTransform = desloc;
        linha.Background = brilho;
        _itens.Add((linha, desloc, brilho, Inicio()));
        Quadro(Agora()); // já no primeiro quadro a linha começa fora do lugar
        Rodar();
    }

    // ==================== TELA DE DESCANSO ====================

    /// <summary>O que a vitrine precisa: o logo da loja (do cupom) e as promoções.</summary>
    public sealed record DadosDoDescanso(byte[]? Logo, IReadOnlyList<PromocaoDaVitrine> Promocoes);

    public bool Descansando => Descanso.Ativa;
    public VitrineDeDescanso Vitrine => Descanso;

    /// <summary>Mexeu no caixa (item, etapa, venda): conta o tempo de novo e, se estava descansando, volta ao normal.</summary>
    private void Atividade()
    {
        _ultimaAtividade = Relogio();
        if (Descanso.Ativa) Descanso.Parar();
    }

    /// <summary>
    /// Ligada, carrinho vazio, fora do pagamento e sem mexer há X minutos: monta a vitrine (promoções atualizadas) e
    /// mostra. Chamada pelo vigia a cada 5 s.
    /// </summary>
    public async Task VerificarDescansoAsync()
    {
        if (_configDescanso is null || _carregarDescanso is null || Descanso.Ativa || _montandoDescanso) return;
        if (!NexusLS.App.Aparencia.GerenciadorDeDesempenho.DescansoPermitido) return;   // muito leve: sem tela de descanso
        if (!_pdv.CarrinhoVazio || _pdv.EmPagamento) return;
        var config = _configDescanso();
        if (!config.Ligada || Relogio() - _ultimaAtividade < TimeSpan.FromMinutes(config.MinutosValidos)) return;

        var marca = _ultimaAtividade;
        _montandoDescanso = true;
        try
        {
            var dados = await _carregarDescanso();
            if (marca != _ultimaAtividade || !_pdv.CarrinhoVazio || _pdv.EmPagamento || _fechada) return; // mexeram (ou fecharam) enquanto carregava
            Descanso.Preencher(Loja.Text, Imagem(dados.Logo), dados.Promocoes, config.TextoDaFaixa());
            Descanso.Comecar();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RegistroDeLog.Falha("montar a tela de descanso", ex);
            _ultimaAtividade = Relogio(); // tenta de novo só depois de mais X minutos
        }
        finally { _montandoDescanso = false; }
    }

    private static ImageSource? Imagem(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 }) return null;
        try
        {
            var b = new BitmapImage();
            using var fluxo = new System.IO.MemoryStream(bytes);
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 160;
            b.StreamSource = fluxo;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or InvalidOperationException or ArgumentException) { return null; }
    }

    // ==================== RELÓGIO ====================

    /// <summary>Para conferir quadros sem esperar o relógio: com um valor, as animações usam este instante (segundos).</summary>
    public double? TempoDeTeste { get; set; }

    private double Agora() => TempoDeTeste ?? _relogio.Elapsed.TotalSeconds;

    /// <summary>Quando uma animação começa; com as animações do Windows desligadas, "já terminou".</summary>
    private double Inicio() => NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas || TempoDeTeste is not null ? Agora() : Agora() - 60;

    /// <summary>Desenha o instante atual (o relógio de verdade ou o <see cref="TempoDeTeste"/>).</summary>
    public void Redesenhar() => Quadro(Agora());

    private void Rodar()
    {
        Quadro(Agora());
        if (_rodando || TempoDeTeste is not null) return;
        _rodando = true;
        CompositionTarget.Rendering += AoRenderizar;
    }

    private void Parar()
    {
        if (!_rodando) return;
        _rodando = false;
        CompositionTarget.Rendering -= AoRenderizar;
    }

    private void AoRenderizar(object? sender, EventArgs e)
    {
        if (!Quadro(Agora())) Parar();
    }

    // ==================== QUADRO ====================

    private long TotalMostrado(double t)
    {
        var p = Animar.EaseOut(Animar.Fase(t, _inicioTotal, DuracaoTotal));
        return _totalDe + (long)Math.Round((_totalPara - _totalDe) * p);
    }

    /// <summary>Desenha o instante <paramref name="t"/>. Devolve se ainda tem alguma animação andando.</summary>
    private bool Quadro(double t)
    {
        var andando = false;

        // TOTAL: conta até o valor novo; no pagamento, um "respiro" quando o valor muda.
        Total.Text = Dinheiro.Formatar(TotalMostrado(t));
        var d = Animar.Fase(t, _inicioDestaque, DuracaoDestaque);
        var s = 1 + 0.08 * Math.Sin(Math.PI * d);
        _escalaTotal.ScaleX = _escalaTotal.ScaleY = s;
        Total.Foreground = d is > 0 and < 1 ? new SolidColorBrush(Misturar(Color.FromRgb(0xF5, 0xF7, 0xFA), Color.FromRgb(0x4A, 0xDE, 0x80), Math.Sin(Math.PI * d))) : Branco;
        andando |= t < _inicioTotal + DuracaoTotal || t < _inicioDestaque + DuracaoDestaque;

        // Itens novos: entram deslizando da direita e com um brilho azul que se apaga.
        for (var i = _itens.Count - 1; i >= 0; i--)
        {
            var (linha, desloc, brilho, inicio) = _itens[i];
            // protótipo (animacoes2.html, Tela do cliente): 30 px da direita em 0,45 s
            var p = CurvaItem.Ease(Animar.Fase(t, inicio, 0.45));
            desloc.X = 30 * (1 - p);
            linha.Opacity = p;
            brilho.Color = Color.FromArgb((byte)(90 * (1 - Animar.Fase(t, inicio + 0.15, DuracaoItem - 0.15))), CorBrilho.R, CorBrilho.G, CorBrilho.B);
            if (t >= inicio + DuracaoItem)
            {
                linha.ClearValue(BackgroundProperty);
                linha.ClearValue(RenderTransformProperty);
                linha.ClearValue(OpacityProperty);
                _itens.RemoveAt(i);
            }
            else andando = true;
        }

        // Fim da venda: a lista desce e some, o ✓ se desenha, o agradecimento e o valor sobem.
        var ts = t - _inicioSucesso;
        var queda = Animar.Fase(ts, 0, 0.4);
        _descidaFoto.Y = 70 * queda * queda;
        FotoLista.Opacity = 1 - queda;
        if (queda >= 1 && FotoLista.Visibility == Visibility.Visible) FotoLista.Visibility = Visibility.Collapsed;
        Check.Quadro(ts - 0.2);
        var pt = Animar.EaseOut(Animar.Fase(ts, 0.6, 0.4));
        ObrigadoTitulo.Opacity = pt;
        _subidaTitulo.Y = 22 * (1 - pt);
        var pv = Animar.EaseOut(Animar.Fase(ts, 0.75, 0.4));
        ObrigadoValor.Opacity = pv;
        _subidaValor.Y = 18 * (1 - pv);
        andando |= ts < DuracaoSucesso;

        // Venda seguinte: o "Seja bem-vindo!" volta suave.
        var pb = Animar.EaseOut(Animar.Fase(t, _inicioBemVindo, DuracaoBemVindo));
        BemVindo.Opacity = pb;
        _subidaBemVindo.Y = 16 * (1 - pb);
        andando |= t < _inicioBemVindo + DuracaoBemVindo;

        return andando;
    }

    private static readonly SolidColorBrush Branco = CriarBranco();
    private static SolidColorBrush CriarBranco()
    {
        var b = new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA));
        b.Freeze();
        return b;
    }

    private static Color Misturar(Color a, Color b, double p) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * p), (byte)(a.G + (b.G - a.G) * p), (byte)(a.B + (b.B - a.B) * p));
}
