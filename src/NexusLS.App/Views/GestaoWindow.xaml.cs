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
        Closed += (_, _) => (dataContext as GestaoViewModel)?.Encerrar();
        if (dataContext is GestaoViewModel gestao) gestao.FecharJanela = Close;
    }

    /// <summary>
    /// Na web aprovada a Gestão tem o menu CLARO (cor do painel, item ativo azul suave com pilar), diferente do menu escuro do balcão.
    /// Os estilos do menu escuro leem as chaves CorMenu*; aqui elas apontam, só nesta janela, para os pincéis claros do tema
    /// (os mesmos objetos, então a troca de tema continua valendo na hora).
    /// </summary>
    private void UsarMenuClaro()
    {
        var app = Application.Current;
        if (app is null) return;
        foreach (var (chave, origem) in new[]
        {
            ("CorMenu", "CorPainel"), ("CorMenuBorda", "CorBorda"), ("CorMenuTexto", "CorTextoSuave"),
            ("CorMenuTextoForte", "CorMenuAtivoTexto"), ("CorMenuSuave", "CorTextoSuave"), ("CorMenuHover", "CorHover"),
            ("CorMenuItemAtivo", "CorSelecaoSuave"), ("CorMenuPilar", "CorPrimaria")
        })
            if (app.TryFindResource(origem) is System.Windows.Media.Brush pincel) Resources[chave] = pincel;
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
                if (dono is null) MessageBox.Show(aviso, "Gestão", MessageBoxButton.OK, MessageBoxImage.Information);
                else MessageBox.Show(dono, aviso, "Gestão", MessageBoxButton.OK, MessageBoxImage.Information);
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
