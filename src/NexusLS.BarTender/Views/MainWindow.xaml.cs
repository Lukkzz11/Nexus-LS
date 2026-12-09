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
        (DataContext as ViewModels.MainViewModel)?.PreparacaoVM.UsarPreferencias(Services.PreferenciasBarTender.CaminhoPadrao());
        Activated += (s, e) => (DataContext as ViewModels.MainViewModel)?.AtualizarImpressoras();
        Closing += (s, e) => App.Log($"MainWindow CLOSING event fired! Cancel={e.Cancel}");
        Closed += (s, e) => App.Log("MainWindow CLOSED event fired!");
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
