using System.IO;
using System.Windows;
using Wpf.Ui.Controls;

namespace NexusLS.BarTender.Views;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        App.Log("MainWindow ctor BEGIN");
        try
        {
            InitializeComponent();
            App.Log("MainWindow InitializeComponent SUCCESS");
        }
        catch (Exception ex)
        {
            App.Log($"MainWindow InitializeComponent EXCEPTION: {ex}");
            throw;
        }

        Loaded += (s, e) => App.Log("MainWindow LOADED event fired!");
        PrepararPulsoDaFila();
        if (DataContext is ViewModels.MainViewModel puxador)
            puxador.EstoquePuxado += () => Dispatcher.BeginInvoke(() => { EfeitosEtiquetas.Girar(IconePuxarEstoque); EfeitosEtiquetas.CascataNasLinhas(GradeFila); }, System.Windows.Threading.DispatcherPriority.Loaded);
        if (DataContext is ViewModels.MainViewModel principal)
            principal.EtiquetasPadronizadas += () => Dispatcher.BeginInvoke(() => EfeitosEtiquetas.OndaNasLinhas(GradeFila), System.Windows.Threading.DispatcherPriority.Loaded);
        PrepararAbertura();
        (DataContext as ViewModels.MainViewModel)?.PreparacaoVM.UsarPreferencias(Services.PreferenciasBarTender.CaminhoPadrao());
        Activated += (s, e) => (DataContext as ViewModels.MainViewModel)?.AtualizarImpressoras();
        Closing += (s, e) => App.Log($"MainWindow CLOSING event fired! Cancel={e.Cancel}");
        Closed += (s, e) => App.Log("MainWindow CLOSED event fired!");
    }

    /// <summary>
    /// 8.5, "Fila vazia": a ilustração entra subindo e flutua de leve; o botão para o Catálogo pulsa uma vez.
    /// No modo leve (ou com as animações do Windows desligadas) fica parado.
    /// </summary>
    private void FilaVazia_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var ilustracao = FilaVaziaIlustracao;
        if (ilustracao is null) return;
        var flutua = ilustracao.RenderTransform as System.Windows.Media.TranslateTransform;
        if (e.NewValue is not true || Aparencia.DesempenhoEtiquetas.Leve || !SystemParameters.ClientAreaAnimation)
        {
            flutua?.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);   // fora da tela não anima
            return;
        }
        var saida = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

        // Entra subindo (o conjunto todo) e depois a ilustração flutua.
        var conjunto = new System.Windows.Media.TranslateTransform(0, 18);
        FilaVazia.RenderTransform = conjunto;
        conjunto.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = saida });
        FilaVazia.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)));

        flutua = new System.Windows.Media.TranslateTransform();
        ilustracao.RenderTransform = flutua;
        flutua.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, -4, TimeSpan.FromMilliseconds(1300))
            {
                BeginTime = TimeSpan.FromMilliseconds(450), AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
            });

        // O botão pulsa uma vez.
        var botao = FilaVaziaBotao;
        var escala = new System.Windows.Media.ScaleTransform(1, 1);
        botao.RenderTransformOrigin = new Point(0.5, 0.5);
        botao.RenderTransform = escala;
        var pulso = new System.Windows.Media.Animation.DoubleAnimation(1, 1.07, TimeSpan.FromMilliseconds(220))
        {
            BeginTime = TimeSpan.FromMilliseconds(650), AutoReverse = true,
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
        };
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, pulso);
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, pulso);
    }

    /// <summary>8.5, "Mandar para a fila": uma etiqueta pequena voa do produto até o item Fila do menu (o contador pula em seguida).</summary>
    private void AdicionarFila_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement origem && Content is System.Windows.Controls.Grid raiz && BadgeMenuFila is not null)
            EfeitosEtiquetas.VoarEtiqueta(raiz, origem, BadgeMenuFila);
    }

    /// <summary>8.5, "Gerar EAN-13": as barras se desenham da esquerda para a direita e um ✓ fecha o gesto.</summary>
    private void GerarCodigo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement origem && Content is System.Windows.Controls.Grid raiz)
            EfeitosEtiquetas.DesenharBarras(raiz, origem);
    }

    /// <summary>8.5, "Configurações · ZPL II": ao abrir, o código aparece linha por linha.</summary>
    private void ExpanderZpl_Expanded(object sender, RoutedEventArgs e) => EfeitosEtiquetas.RevelarLinhas(CaixaZpl);

    private AberturaEtiquetas? _abertura;

    /// <summary>
    /// Abertura animada (impressora, tira de etiquetas, zoom e logo): fica por cima da janela enquanto o programa carrega
    /// por baixo e sai sozinha no fim (ou ao clicar / apertar uma tecla). Só quando o programa abre de verdade (não nas capturas de teste).
    /// </summary>
    private void PrepararAbertura()
    {
        if (Application.Current is not App || Content is not System.Windows.Controls.Grid raiz) return;
        _abertura = new AberturaEtiquetas();
        System.Windows.Controls.Panel.SetZIndex(_abertura, 1000);
        if (raiz.ColumnDefinitions.Count > 1) System.Windows.Controls.Grid.SetColumnSpan(_abertura, raiz.ColumnDefinitions.Count);
        if (raiz.RowDefinitions.Count > 1) System.Windows.Controls.Grid.SetRowSpan(_abertura, raiz.RowDefinitions.Count);
        raiz.Children.Add(_abertura);
        _abertura.Concluida += () => { raiz.Children.Remove(_abertura); _abertura = null; };
        Loaded += (_, _) => _abertura?.Iniciar();
    }

    /// <summary>
    /// 8.5, "Mandar para a fila": quando o total da fila muda, o contador do menu dá um pulinho.
    /// No modo leve não anima.
    /// </summary>
    private void PrepararPulsoDaFila()
    {
        if (BadgeMenuFila is null) return;
        var escala = new System.Windows.Media.ScaleTransform(1, 1);
        BadgeMenuFila.RenderTransformOrigin = new Point(0.5, 0.5);
        BadgeMenuFila.RenderTransform = escala;

        void Pulsar()
        {
            if (Aparencia.DesempenhoEtiquetas.Leve) return;
            var anim = new System.Windows.Media.Animation.DoubleAnimation(1, 1.4, TimeSpan.FromMilliseconds(140))
            {
                AutoReverse = true,
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            };
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, anim);
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, anim);
        }

        DataContextChanged += (_, _) => Ligar();
        Ligar();

        void Ligar()
        {
            if (DataContext is not ViewModels.MainViewModel vm) return;
            vm.PropertyChanged -= AoMudarFila;
            vm.PropertyChanged += AoMudarFila;
        }

        void AoMudarFila(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModels.MainViewModel.TotalEtiquetasFila)) Pulsar();
        }
    }

    private System.Windows.Threading.DispatcherTimer? _timerToast;

    public void ExibirToast(string mensagem, string titulo = "Sucesso")
    {
        if (ToastSucesso == null) return;

        ToastTitulo.Text = titulo;
        ToastMensagem.Text = mensagem;
        ToastSucesso.Visibility = Visibility.Visible;
        ToastSucesso.Opacity = 1.0;

        _timerToast?.Stop();
        _timerToast = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _timerToast.Tick += (s, e) =>
        {
            _timerToast?.Stop();
            ToastSucesso.Visibility = Visibility.Collapsed;
        };
        _timerToast.Start();
    }

    private bool _menuRecolhido;

    /// <summary>Troca entre o tema claro e o escuro e guarda a escolha (a mesma preferência do Nexus LS neste computador).</summary>
    private void AlternarTema_Click(object sender, RoutedEventArgs e)
    {
        var escuro = !Aparencia.GerenciadorDeTema.EscuroAtivo;
        var modo = escuro ? NexusLS.Core.Services.ModoTema.Escuro : NexusLS.Core.Services.ModoTema.Claro;
        Aparencia.GerenciadorDeTema.Definir(modo);
        try
        {
            var store = new NexusLS.Core.Services.PreferenciasStore(NexusLS.Core.Services.PreferenciasStore.CaminhoPadrao());
            var prefs = store.Carregar();
            prefs.Tema = modo.ToString();
            store.Salvar(prefs);
        }
        catch (Exception erro) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("guardar o tema", erro); }
    }

    private void AlternarMenuLateral_Click(object sender, RoutedEventArgs e)
    {
        _menuRecolhido = !_menuRecolhido;
        ColunaMenuLateral.Width = new GridLength(_menuRecolhido ? 74 : 228);

        var visibilidade = _menuRecolhido ? Visibility.Collapsed : Visibility.Visible;
        PainelTituloMenu.Visibility = visibilidade;
        SecaoMenuProducao.Visibility = visibilidade;
        SecaoMenuPreferencias.Visibility = visibilidade;
        TxtMenuEstudio.Visibility = visibilidade;
        TxtMenuCatalogo.Visibility = visibilidade;
        BadgeMenuCatalogo.Visibility = visibilidade;
        TxtMenuFila.Visibility = visibilidade;
        BadgeMenuFila.Visibility = visibilidade;
        TxtMenuPreparacao.Visibility = visibilidade;
        TxtMenuConfiguracoes.Visibility = visibilidade;
        TxtMenuLicenca.Visibility = visibilidade;
        RodapeMenuLateral.Visibility = visibilidade;

        IconeRecolherMenu.Symbol = _menuRecolhido ? SymbolRegular.ChevronRight24 : SymbolRegular.ChevronLeft24;
    }

    private void DataGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is ViewModels.MainViewModel vm && vm.ProdutoSelecionado != null)
        {
            vm.AbrirProdutoDoCatalogoCommand.Execute(vm.ProdutoSelecionado);
        }
    }
}
