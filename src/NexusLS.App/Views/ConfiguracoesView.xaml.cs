using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;
using SymbolIcon = Wpf.Ui.Controls.SymbolIcon;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace NexusLS.App.Views;

public partial class ConfiguracoesView : UserControl
{
    public ConfiguracoesView()
    {
        InitializeComponent();
        MontarMenu();
        Ir("loja");
        if (ConfiguracoesViewModel.EmSimulacao)
        {
            TextoSimulacao.Text = "Você está na simulação: nada do que você faz aqui é salvo. Para voltar ao Nexus de verdade, use \"Sair da simulação\" na faixa de cima.";
            BotaoSimulacao.Visibility = Visibility.Collapsed;
        }

        // O PasswordBox não aceita binding (de propósito): passa o segredo ao ViewModel por aqui e limpa a caixa quando ele zera.
        CaixaSegredoGoogle.PasswordChanged += (_, _) =>
        {
            if (DataContext is ConfiguracoesViewModel vm && vm.GoogleSegredoNovo != CaixaSegredoGoogle.Password)
                vm.GoogleSegredoNovo = CaixaSegredoGoogle.Password;
        };
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged antigo) antigo.PropertyChanged -= AoMudarPropriedade;
            if (e.NewValue is INotifyPropertyChanged novo) novo.PropertyChanged += AoMudarPropriedade;
            if (e.NewValue is ConfiguracoesViewModel conf) conf.AbrirPaginaLoja = () => Ir("loja");
        };
        // Esc fecha o painel lateral da página Fiscal antes de qualquer outra coisa.
        PreviewKeyDown += (_, ev) =>
        {
            if (ev.Key != System.Windows.Input.Key.Escape || DataContext is not ConfiguracoesViewModel { GavetaFiscalAberta: true } conf) return;
            conf.FecharGavetaFiscalCommand.Execute(null);
            ev.Handled = true;
        };
    }

    private void FecharGavetaFiscal_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is ConfiguracoesViewModel conf) conf.FecharGavetaFiscalCommand.Execute(null);
    }

    // ---- Menu lateral ----

    /// <summary>Uma entrada do menu. <paramref name="Pagina"/> é o nome do painel que já existe; sem ele, vira uma página "em breve".</summary>
    private sealed record Entrada(string Chave, string Nome, SymbolRegular Icone, string? Pagina, string Descricao = "", string[]? Itens = null);

    private static readonly (string Grupo, Entrada[] Entradas)[] Grupos =
    {
        ("Loja", new[]
        {
            new Entrada("loja", "Dados da loja", SymbolRegular.Building24, "PgLoja"),
            new Entrada("impressora", "Impressora", SymbolRegular.Print24, "PgImpressora"),
            new Entrada("documentos", "Cupons impressos", SymbolRegular.DocumentText24, "PgDocumentos"),
            new Entrada("aparencia", "Aparência", SymbolRegular.Color24, "PgAparencia"),
        }),
        ("Vendas e caixa", new[]
        {
            new Entrada("vendas", "Vendas", SymbolRegular.Cart24, "PgVendas"),
            new Entrada("parametros", "Parâmetros", SymbolRegular.Options24, "PgParametros"),
            new Entrada("caixa", "Caixa", SymbolRegular.Money24, "PgCaixa"),
            new Entrada("crediario", "Crediário e clientes", SymbolRegular.People24, "PgCrediario"),
            new Entrada("comissoes", "Comissões", SymbolRegular.Calculator24, "PgComissoes"),
            new Entrada("estoque", "Estoque e produtos", SymbolRegular.Box24, "PgEstoque"),
        }),
        ("Pagamentos e fiscal", new[]
        {
            new Entrada("pagamentos", "Pagamentos (Pix)", SymbolRegular.Payment24, null),
            new Entrada("fiscal", "Fiscal", SymbolRegular.DocumentText24, "PgFiscal"),
        }),
        ("Equipe e segurança", new[]
        {
            new Entrada("seguranca", "Segurança", SymbolRegular.LockClosed24, "PgSeguranca"),
        }),
        ("Dados e nuvem", new[]
        {
            new Entrada("backup", "Backup e nuvem", SymbolRegular.CloudArrowUp24, "PgBackup"),
            new Entrada("integracoes", "Integrações", SymbolRegular.PlugConnected24, "PgIntegracoes"),
            new Entrada("comunicacao", "Comunicação", SymbolRegular.Chat24, "PgComunicacao"),
            new Entrada("dados", "Apagar dados", SymbolRegular.ShieldCheckmark24, "PgDados"),
        }),
        ("Sistema", new[]
        {
            new Entrada("sistema", "Sistema e licença", SymbolRegular.Settings24, "PgSistema"),
            new Entrada("atalhos", "Atalhos do teclado", SymbolRegular.Keyboard24, "PgAtalhos"),
            new Entrada("avisos", "Notificações", SymbolRegular.Alert24, "PgNotificacoes"),
            new Entrada("lojas", "Várias lojas", SymbolRegular.BuildingMultiple24, null, "Quando houver mais de uma unidade.",
                new[] { "Escolher a loja ativa", "Relatórios consolidados" }),
        }),
    };

    // Título, explicação e se mostra o Salvar no topo de cada página (igual ao config.js da web).
    private static readonly Dictionary<string, (string Titulo, string Texto, bool Salvar)> Cabecalhos = new()
    {
        ["loja"] = ("Dados da loja", "Aparecem no cupom, nos PDFs e no catálogo.", true),
        ["impressora"] = ("Impressora", "A impressora do cupom e das etiquetas.", true),
        ["documentos"] = ("Cupons impressos", "O que sai escrito no cupom da venda, de troca e de presente.", true),
        ["aparencia"] = ("Aparência", "Tema, tamanho das telas e quanto o Nexus usa do computador.", false),
        ["vendas"] = ("Vendas", "Como o PDV se comporta.", true),
        ["parametros"] = ("Parâmetros", "Limites de desconto e regras que pedem PIN.", true),
        ["caixa"] = ("Caixa", "Abertura, fechamento e conferência.", true),
        ["crediario"] = ("Crediário e clientes", "Venda a prazo e cadastro de clientes.", true),
        ["comissoes"] = ("Comissões", "Quanto cada vendedor ganha sobre o que vende.", true),
        ["estoque"] = ("Estoque e produtos", "Regras do cadastro e do estoque.", true),
        ["fiscal"] = ("Fiscal", "Dados para nota fiscal (NFC-e).", true),
        ["seguranca"] = ("Segurança", "PIN de gerente e o que cada perfil pode fazer.", true),
        ["backup"] = ("Backup e nuvem", "Cópia de segurança dos dados.", true),
        ["integracoes"] = ("Integrações", "Programas e serviços ligados ao Nexus.", false),
        ["comunicacao"] = ("Comunicação", "Mensagens automáticas para clientes.", true),
        ["dados"] = ("Apagar dados", "Cuidado: o que apagar aqui não volta. Faça um backup antes.", false),
        ["sistema"] = ("Sistema e licença", "Versão, licença e dados deste computador.", false),
        ["atalhos"] = ("Atalhos do teclado", "Os mesmos do Nexus de hoje.", false),
        ["avisos"] = ("Notificações", "Avisos que aparecem no Nexus.", true),
        ["lojas"] = ("Várias lojas", "Para quem tem mais de uma loja ou fábrica.", true),
    };

    // Estas páginas já trazem o próprio cabeçalho (com o Salvar que grava o que é delas).
    private static readonly HashSet<string> ComCabecalhoProprio = new() { "fiscal", "seguranca", "backup", "integracoes", "comunicacao", "dados", "sistema", "atalhos", "avisos" };

    private readonly Dictionary<string, System.Windows.Controls.Button> _botoesMenu = new();

    private IEnumerable<FrameworkElement> Paginas() =>
        new FrameworkElement[] { PgLoja, PgAparencia, PgVendas, PgParametros, PgBackup, PgSistema, PgAtalhos, PgDados, PgSeguranca, PgCaixa, PgCrediario, PgComissoes, PgEstoque, PgNotificacoes, PgIntegracoes, PgComunicacao, PgFiscal, PgImpressora, PgDocumentos, PgBreve };

    private void MontarMenu()
    {
        foreach (var (grupo, entradas) in Grupos)
        {
            MenuConfig.Children.Add(new System.Windows.Controls.TextBlock { Text = grupo, Style = (Style)FindResource("SecaoMenu"), Margin = new Thickness(18, 12, 12, 4) });
            foreach (var e in entradas)
            {
                var conteudo = new StackPanel { Orientation = Orientation.Horizontal };
                conteudo.Children.Add(new SymbolIcon(e.Icone) { FontSize = 18, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
                conteudo.Children.Add(new System.Windows.Controls.TextBlock { Text = e.Nome, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
                var botao = new System.Windows.Controls.Button { Content = conteudo, Tag = e.Chave, Style = (Style)FindResource("BotaoMenu"), Padding = new Thickness(14, 7, 8, 7) };
                System.Windows.Automation.AutomationProperties.SetName(botao, e.Nome);
                botao.Click += (_, _) => Ir(e.Chave);
                _botoesMenu[e.Chave] = botao;
                MenuConfig.Children.Add(botao);
            }
        }
    }

    /// <summary>Abre uma página das configurações pelo nome (por exemplo "backup").</summary>
    public void Ir(string chave)
    {
        var entrada = Grupos.SelectMany(g => g.Entradas).FirstOrDefault(x => x.Chave == chave);
        if (entrada is null) return;

        if (chave == "pagamentos")
        {
            AbrirConfigPagamento(this, new RoutedEventArgs());   // abre a janela própria e mantém a página atual
            return;
        }

        if (Cabecalhos.TryGetValue(chave, out var cab))
        {
            TituloPagina.Text = cab.Titulo;
            DescricaoPagina.Text = cab.Texto;
            BotaoSalvarTopo.Visibility = cab.Salvar ? Visibility.Visible : Visibility.Collapsed;
        }
        CabecalhoPagina.Visibility = ComCabecalhoProprio.Contains(chave) ? Visibility.Collapsed : Visibility.Visible;

        foreach (var p in Paginas()) p.Visibility = Visibility.Collapsed;
        if (entrada.Pagina is not null)
        {
            ((FrameworkElement)FindName(entrada.Pagina)).Visibility = Visibility.Visible;
        }
        else
        {
            BreveTitulo.Text = entrada.Nome;
            BreveDescricao.Text = entrada.Descricao;
            BreveItens.ItemsSource = entrada.Itens ?? Array.Empty<string>();
            PgBreve.Visibility = Visibility.Visible;
        }

        foreach (var (k, b) in _botoesMenu)
        {
            var ativo = k == chave;
            // Referência dinâmica: o botão acompanha a troca de tema mesmo com a página aberta.
            if (ativo) b.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "CorMenuAtivo");
            else b.Background = System.Windows.Media.Brushes.Transparent;
            b.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, ativo ? "CorMenuAtivoTexto" : "CorTexto");
            b.FontWeight = ativo ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    // Máscaras enquanto digita (CNPJ/CPF, telefone e CEP), como no ERP.
    private static void Mascarar(object sender, Func<string?, string> formatar)
    {
        if (sender is not TextBox caixa) return;
        var formatado = formatar(caixa.Text);
        if (formatado == caixa.Text) return;
        caixa.Text = formatado;
        caixa.CaretIndex = formatado.Length;
    }

    private void Documento_TextChanged(object sender, TextChangedEventArgs e) => Mascarar(sender, NexusLS.Core.Services.ValidadorDocumento.FormatarDigitando);
    private void Telefone_TextChanged(object sender, TextChangedEventArgs e) => Mascarar(sender, NexusLS.Core.Services.ValidadorDocumento.FormatarTelefoneDigitando);
    private void Cep_TextChanged(object sender, TextChangedEventArgs e) => Mascarar(sender, NexusLS.Core.Services.ValidadorDocumento.FormatarCepDigitando);

    /// <summary>Abre o editor do comprovante numa janela própria (usa os mesmos dados da tela, então a prévia acompanha).</summary>
    private void IrParaCupons_Click(object sender, System.Windows.RoutedEventArgs e) => Ir("documentos");

    private void EditarComprovante_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not ConfiguracoesViewModel vm) return;
        new ComprovanteWindow { DataContext = vm, Owner = System.Windows.Window.GetWindow(this) }.ShowDialog();
    }

    private void AoMudarPropriedade(object? remetente, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConfiguracoesViewModel.GoogleSegredoNovo) && remetente is ConfiguracoesViewModel vm
            && CaixaSegredoGoogle.Password != vm.GoogleSegredoNovo)
            CaixaSegredoGoogle.Password = vm.GoogleSegredoNovo;
    }

    private void AbrirConfigPagamento(object sender, System.Windows.RoutedEventArgs e) =>
        new ConfiguracaoPagamentosWindow(App.Servicos.PagamentosConfig, App.Servicos.PixRepo, App.Servicos.Pix)
        { Owner = System.Windows.Window.GetWindow(this) }.ShowDialog();

    /// <summary>8.11: só quem tem acesso à Gestão (gerente ou administrador) liga a simulação.</summary>
    private void AbrirSimulacao_Click(object sender, RoutedEventArgs e)
    {
        var dono = Window.GetWindow(this);
        if (Seguranca.Sessao.LoginAtivo && !(Seguranca.Sessao.Atual?.PodeAlguma(NexusLS.Core.Models.Permissoes.Gestao) ?? false))
        {
            CaixaDeMensagem.Mostrar(dono, "Só um gerente ou administrador pode abrir o modo Simulação.", "Modo Simulação", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var certeza = CaixaDeMensagem.Mostrar(dono,
            "O Nexus vai abrir numa cópia dos seus dados, numa janela à parte, com uma faixa laranja avisando que é simulação.\n\n" +
            "Nada do que você fizer lá será salvo, enviado para a internet ou cobrado. O Nexus de verdade continua aberto, sem mudar.\n\nAbrir a simulação?",
            "Modo Simulação", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (certeza == MessageBoxResult.Yes) App.IniciarSimulacao();
    }

    /// <summary>8.12: escolhe a imagem da logo do menu.</summary>
    private void EscolherLogoMarca_Click(object sender, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp", Title = "Escolha a logo da loja" };
        if (d.ShowDialog(Window.GetWindow(this)) == true && DataContext is ConfiguracoesViewModel vm) vm.DefinirLogoMarca(d.FileName);
    }

    private void OQueMudou_Click(object sender, RoutedEventArgs e) =>
        NovidadesWindow.Abrir(Window.GetWindow(this), NexusLS.Core.Atualizacao.VersaoPrograma.Atual().ToString());
}
