using System.IO;
using System.Windows;
using NexusLS.App.Seguranca;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;

namespace NexusLS.App.Views;

/// <summary>
/// A área de Gestão numa janela própria. Abre com o PIN de um gerente ou administrador e é fechada para o balcão
/// voltar a ter só PDV, caixa e estoque. Enquanto está aberta, a sessão é a de quem digitou o PIN
/// (as ações ficam registradas no nome dele); ao fechar, volta a ser a de quem estava no balcão.
/// </summary>
public partial class GestaoWindow : Window
{
    public GestaoWindow(object dataContext)
    {
        InitializeComponent();
        UsarMenuClaro();
        // O ícone vem do programa; num host sem esse recurso (testes) a janela abre sem ele.
        try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/gestao.ico")); }
        catch (Exception e) when (e is IOException or UriFormatException or NotSupportedException) { }
        DataContext = dataContext;
        FaixaSimulacao.Envolver(this); // 8.11: faixa "SIMULAÇÃO" no topo, só quando a simulação está ligada
        Closed += (_, _) => (dataContext as GestaoViewModel)?.Encerrar();
        if (dataContext is GestaoViewModel gestao) gestao.FecharJanela = Close;
        Loaded += (_, _) =>
        {
            try
            {
                if ((dataContext as GestaoViewModel)?.Servicos?.Preferencias.Carregar().GestaoMenuRecolhido == true) DefinirRecolhido(true, guardar: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        };
    }

    /// <summary>
    /// 8.13: o menu da Gestão tem outra cor, o azul-petróleo da logo da Gestão (#08769E), para a pessoa perceber de cara que está na Gestão
    /// (no balcão o menu é azul escuro). As chaves CorMenu* valem só nesta janela e acompanham o tema claro/escuro.
    /// </summary>
    private void UsarMenuClaro()
    {
        PintarMenu(Aparencia.GerenciadorDeTema.EscuroAtivo);
        Aparencia.GerenciadorDeTema.Mudou += AoMudarTema;
        Closed += (_, _) => Aparencia.GerenciadorDeTema.Mudou -= AoMudarTema;
    }

    private void AoMudarTema(bool escuro) => Dispatcher.Invoke(() => PintarMenu(escuro));

    private void PintarMenu(bool escuro)
    {
        // (fundo, borda, texto, texto forte, texto suave, hover, item ativo, pilar)
        var cores = escuro
            ? new[] { "#0A2A38", "#124154", "#B6D9E8", "#6CC6E8", "#7FA9BB", "#14FFFFFF", "#0F4D66", "#08769E" }
            : new[] { "#E3F1F7", "#BDDCEA", "#24566B", "#08769E", "#5B8799", "#14000000", "#C4E2EF", "#08769E" };
        var chaves = new[] { "CorMenu", "CorMenuBorda", "CorMenuTexto", "CorMenuTextoForte", "CorMenuSuave", "CorMenuHover", "CorMenuItemAtivo", "CorMenuPilar" };
        for (var i = 0; i < chaves.Length; i++)
        {
            var pincel = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(cores[i]));
            pincel.Freeze();
            Resources[chaves[i]] = pincel;
        }
    }

    // ----- Recolher menu (8.13): a Gestão ganha o mesmo recolher do balcão, só com os ícones -----
    private bool _recolhido;
    private readonly Dictionary<FrameworkElement, Thickness> _margensOriginais = new();

    private void RecolherMenu_Click(object sender, RoutedEventArgs e) => DefinirRecolhido(!_recolhido, guardar: true);

    private void DefinirRecolhido(bool recolhido, bool guardar)
    {
        if (_recolhido == recolhido && IsLoaded) return;
        _recolhido = recolhido;
        var alvo = recolhido ? 74.0 : 230.0;
        if (Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas && IsLoaded)
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation(PainelMenu.ActualWidth, alvo, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }
            };
            anim.Completed += (_, _) => { PainelMenu.BeginAnimation(WidthProperty, null); PainelMenu.Width = alvo; };
            PainelMenu.BeginAnimation(WidthProperty, anim);
        }
        else PainelMenu.Width = alvo;

        var vis = recolhido ? Visibility.Collapsed : Visibility.Visible;
        BuscaMenuCaixa.Visibility = vis;
        RodapeMenu.Visibility = vis;
        TextoRecolher.Visibility = vis;
        SetaRecolher.Symbol = recolhido ? Wpf.Ui.Controls.SymbolRegular.ChevronRight16 : Wpf.Ui.Controls.SymbolRegular.ChevronLeft16;
        BotaoRecolher.HorizontalContentAlignment = recolhido ? HorizontalAlignment.Center : HorizontalAlignment.Left;

        foreach (var item in PainelMenuLateral.Children.OfType<FrameworkElement>())
        {
            if (item is System.Windows.Controls.TextBlock titulo)
            {
                titulo.Opacity = recolhido ? 0 : 1; // só o espaço; o título some
                continue;
            }
            if (item is not System.Windows.Controls.Button botao || botao.Content is not System.Windows.Controls.Panel linha) continue;
            botao.HorizontalContentAlignment = recolhido ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            if (recolhido && botao.ToolTip is null)
                botao.ToolTip = botao.GetValue(System.Windows.Automation.AutomationProperties.NameProperty) as string;
            foreach (var filho in linha.Children.OfType<FrameworkElement>())
            {
                if (filho is System.Windows.Controls.TextBlock texto) { texto.Visibility = vis; continue; }
                if (recolhido) { _margensOriginais.TryAdd(filho, filho.Margin); filho.Margin = new Thickness(0); }
                else if (_margensOriginais.TryGetValue(filho, out var m)) filho.Margin = m;
            }
        }

        if (!guardar) return;
        try
        {
            var servicos = (DataContext as GestaoViewModel)?.Servicos;
            if (servicos is null) return;
            var p = servicos.Preferencias.Carregar();
            p.GestaoMenuRecolhido = recolhido;
            servicos.Preferencias.Salvar(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NexusLS.Core.Services.RegraDeNegocioException) { /* fica só nesta sessão */ }
    }

    private void Fechar_Click(object sender, RoutedEventArgs e) => Close();

    private void BuscaMenu_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var filtro = (CaixaBuscaMenu.Text ?? "").Trim();
        DicaBuscaMenu.Visibility = string.IsNullOrEmpty(CaixaBuscaMenu.Text) ? Visibility.Visible : Visibility.Collapsed;

        foreach (var item in PainelMenuLateral.Children.OfType<FrameworkElement>())
        {
            if (item is System.Windows.Controls.Button btn)
            {
                if (string.IsNullOrEmpty(filtro))
                {
                    btn.ClearValue(VisibilityProperty);
                }
                else
                {
                    var nome = (btn.GetValue(System.Windows.Automation.AutomationProperties.NameProperty) as string) ?? "";
                    var dica = btn.ToolTip as string ?? "";
                    var bate = nome.Contains(filtro, StringComparison.OrdinalIgnoreCase)
                        || dica.Contains(filtro, StringComparison.OrdinalIgnoreCase);
                    btn.Visibility = bate ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            else if (item is System.Windows.Controls.TextBlock titulo)
            {
                if (string.IsNullOrEmpty(filtro)) titulo.ClearValue(VisibilityProperty);
                else titulo.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void BuscaMenu_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && !string.IsNullOrEmpty(CaixaBuscaMenu.Text))
        {
            CaixaBuscaMenu.Text = "";
            e.Handled = true;
        }
    }

    /// <summary>
    /// Abre a Gestão. Sem login ativo, abre direto. Com login, usa quem já está no balcão se ele tem acesso à gestão;
    /// senão pede o PIN. Devolve só quando a janela for fechada.
    /// </summary>
    public static void Abrir(ContainerDeServicos servicos, Window? dono, ItemMenu inicial, double zoom, Action<double> aoMudarZoom, Func<string> licencaTexto)
    {
        var doBalcao = Sessao.Atual;
        Funcionario? entrou = null;
        if (Sessao.LoginAtivo && !(doBalcao?.PodeAlguma(Permissoes.Gestao) ?? false))
        {
            entrou = LoginWindow.Pedir(servicos.Funcionarios, dono, gestao: true);
            if (entrou is null) return; // desistiu
            if (!entrou.PodeAlguma(Permissoes.Gestao))
            {
                var aviso = $"{entrou.Nome} não tem acesso à gestão. Peça a um gerente ou administrador.";
                if (dono is null) CaixaDeMensagem.Mostrar(aviso, "Gestão", MessageBoxButton.OK, MessageBoxImage.Information);
                else CaixaDeMensagem.Mostrar(dono, aviso, "Gestão", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Sessao.Entrar(entrou);
        }

        var vm = new GestaoViewModel(servicos, zoom, aoMudarZoom, licencaTexto);
        try
        {
            if (inicial == ItemMenu.Configuracoes)
            {
                // Configurações têm janela própria: abre só ela (presa a esta chamada para a sessão do PIN valer até fechar).
                if (GestaoViewModel.Permitido(ItemMenu.Configuracoes))
                    ConfiguracoesWindow.Abrir(servicos, dono, zoom, aoMudarZoom, licencaTexto,
                        () => !Sessao.LoginAtivo || Sessao.Atual?.Perfil == PerfilFuncionario.Administrador, modal: true);
                return;
            }
            vm.Ir(inicial);
            var janela = new GestaoWindow(vm) { Owner = dono };
            // Sozinho (sem balcão), esta é a janela principal: senhas e autorizações se prendem a ela.
            if (dono is null && Application.Current is { } programa) programa.MainWindow = janela;
            janela.ShowDialog();
        }
        finally
        {
            if (entrou is not null)
            {
                // Volta a sessão do balcão: a Gestão não deixa ninguém "logado como gerente" no PDV.
                if (doBalcao is not null) Sessao.Entrar(doBalcao); else Sessao.Sair();
            }
        }
    }
}
