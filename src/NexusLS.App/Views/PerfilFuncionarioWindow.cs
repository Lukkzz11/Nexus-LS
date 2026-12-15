using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// "Meu perfil" (8.23): faixa de capa e duas colunas em proporção áurea (1 : 1,618), cartões que ocupam a altura toda.
/// Quem entra edita o que é dele (foto, telefone e PIN). Cargo, permissões e tela de entrada só o administrador muda,
/// em Gestão › Funcionários. O tema fica só em Configurações. Montada em código.
/// </summary>
public sealed class PerfilFuncionarioWindow : Window
{
    private readonly Funcionario _f;
    private readonly FuncionarioService? _servico;
    private readonly Action? _trocarUsuario;
    private readonly bool _meu;
    private byte[]? _foto;
    private bool _fotoMudou;
    private readonly Border _avatar = new() { Width = 89, Height = 89, CornerRadius = new CornerRadius(45), BorderThickness = new Thickness(4) };
    private readonly Button _removerFoto = new() { Content = "Remover", Padding = new Thickness(10, 4, 10, 4), FontSize = 12 };
    private readonly TextBox _telefone = new() { MinHeight = 34 };
    private readonly PasswordBox _novoPin = new() { MinHeight = 34, MaxLength = 8 };
    private readonly TextBlock _mensagem = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Border _raiz;

    public PerfilFuncionarioWindow(Funcionario f, FuncionarioService? servico, bool meu, long vendidoMes, long vendidoHoje, IReadOnlyList<Atividade> ultimas, Action? trocarUsuario)
    {
        _f = f; _servico = servico; _meu = meu; _trocarUsuario = trocarUsuario; _foto = f.Foto;
        Title = meu ? "Meu perfil" : "Perfil de " + f.Nome;
        Width = 920; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "CorPainel");
        _mensagem.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _telefone.Text = f.Telefone ?? "";
        _telefone.IsReadOnly = !meu;

        var capa = new Border
        {
            Height = 55, CornerRadius = new CornerRadius(13),
            Background = new LinearGradientBrush(new GradientStopCollection { new(Color.FromRgb(0x0B, 0x3A, 0x82), 0), new(Color.FromRgb(0x0B, 0x63, 0xC8), 0.55), new(Color.FromRgb(0x38, 0xBD, 0xF8), 1) }, 0),
        };

        var corpo = new Grid { Margin = new Thickness(0, -34, 0, 0) };
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(13) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.618, GridUnitType.Star) });
        var esq = MontarEsquerda();
        var dir = MontarDireita(vendidoMes, vendidoHoje, ultimas);
        dir.Margin = new Thickness(0, 34, 0, 0);
        Grid.SetColumn(dir, 2);
        corpo.Children.Add(esq); corpo.Children.Add(dir);

        var rodape = new DockPanel { Margin = new Thickness(0, 13, 0, 0), LastChildFill = false };
        if (meu)
        {
            var salvar = Botao("Salvar alterações", primario: true); salvar.Click += async (_, _) => await SalvarAsync();
            DockPanel.SetDock(salvar, Dock.Right); rodape.Children.Add(salvar);
            if (trocarUsuario is not null)
            {
                var trocar = Botao("Trocar usuário", primario: false); trocar.Margin = new Thickness(0, 0, 8, 0);
                trocar.Click += (_, _) => { DialogResult = false; Close(); trocarUsuario(); };
                DockPanel.SetDock(trocar, Dock.Right); rodape.Children.Add(trocar);
            }
        }
        else
        {
            var fechar = Botao("Fechar", primario: false); fechar.Click += (_, _) => Close();
            DockPanel.SetDock(fechar, Dock.Right); rodape.Children.Add(fechar);
        }

        _raiz = new Border { Padding = new Thickness(21), Child = new StackPanel { Children = { capa, corpo, rodape } } };
        Content = _raiz;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        AtualizarFoto();
    }

    // ---------- coluna da esquerda ----------
    private Grid MontarEsquerda()
    {
        var nome = new TextBlock { Text = _f.Nome, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        nome.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var perfil = new TextBlock { Text = $"{_f.PerfilTexto}  ·  {(_f.Ativo ? "Ativo" : "Inativo")}", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) };
        perfil.SetResourceReference(TextBlock.ForegroundProperty, "CorPrimaria");
        var camera = _meu ? Botao("Trocar foto", primario: false) : null;
        var identificacao = new DockPanel { Margin = new Thickness(8, 0, 8, 0), LastChildFill = true };
        DockPanel.SetDock(_avatar, Dock.Left);
        _avatar.Margin = new Thickness(0, 0, 13, 0);
        identificacao.Children.Add(_avatar);
        identificacao.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), Children = { nome, perfil } });

        // o cartão de dados ocupa o resto da altura, para a coluna da esquerda acabar junto com a da direita (sem buraco)
        var pilha = new Grid();
        pilha.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pilha.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pilha.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        pilha.Children.Add(identificacao);
        if (camera is not null)
        {
            _removerFoto.Style = TryStyle("BotaoFantasma");
            camera.Padding = new Thickness(10, 4, 10, 4); camera.FontSize = 12;
            camera.Click += (_, _) => EscolherFoto();
            _removerFoto.Click += (_, _) => { _foto = null; _fotoMudou = true; AtualizarFoto(); };
            var botoesFoto = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 8, 8, 0), Children = { camera, _removerFoto } };
            Grid.SetRow(botoesFoto, 1);
            pilha.Children.Add(botoesFoto);
        }

        var dados = new StackPanel();
        dados.Children.Add(Titulo("Meus dados"));
        dados.Children.Add(Linha("Cargo", _f.Cargo ?? "—"));
        dados.Children.Add(Linha("No Nexus desde", (_f.DataAdmissao ?? _f.DataCadastro).ToString("dd/MM/yyyy")));
        dados.Children.Add(Linha("Ao entrar abre", NomeDaEntrada(_f.EntradaPadrao)));
        dados.Children.Add(Linha("Último acesso", _f.UltimoAcesso is { } u ? u.ToString("dd/MM, HH:mm") : "—"));
        dados.Children.Add(Rotulo("Telefone"));
        dados.Children.Add(_telefone);
        if (_meu)
        {
            dados.Children.Add(Rotulo("Trocar meu PIN"));
            var trocarPin = Botao("Trocar", primario: false); trocarPin.Margin = new Thickness(8, 0, 0, 0);
            trocarPin.Click += async (_, _) => await TrocarPinAsync();
            DockPanel.SetDock(trocarPin, Dock.Right);
            dados.Children.Add(new DockPanel { LastChildFill = true, Children = { trocarPin, _novoPin } });
            _mensagem.Text = "PIN de 3 a 8 números. Esqueceu? O administrador cria outro em Gestão › Funcionários. O tema do Nexus fica só em Configurações.";
            dados.Children.Add(_mensagem);
        }
        var cartaoDados = Cartao(dados);
        cartaoDados.Margin = new Thickness(0, 13, 0, 0);
        Grid.SetRow(cartaoDados, 2);
        pilha.Children.Add(cartaoDados);
        return pilha;
    }

    // ---------- coluna da direita ----------
    private StackPanel MontarDireita(long mes, long hoje, IReadOnlyList<Atividade> ultimas)
    {
        var ps = _f.PermissoesEfetivas;
        var pilha = new StackPanel();

        var vende = _f.Pode(Permissao.Vender);
        var numeros = new StackPanel();
        numeros.Children.Add(Titulo(vende ? "Neste mês" : "Vendas"));
        if (vende)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.618, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var a = Numero("Vendeu no mês", Moeda(mes)); var b = Numero("Vendeu hoje", Moeda(hoje));
            Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b);
            numeros.Children.Add(g);
        }
        else numeros.Children.Add(Suave("Este perfil não vende, então os números de venda não aparecem."));
        pilha.Children.Add(Cartao(numeros));

        var chips = new WrapPanel();
        foreach (var p in Permissoes.Lista)
            chips.Children.Add(Chip(Permissoes.Nome(p), (ps & p) == p));
        var fazer = new StackPanel();
        fazer.Children.Add(Titulo("O que posso fazer", $"{Permissoes.Lista.Count(p => (ps & p) == p)} de {Permissoes.Lista.Count}"));
        fazer.Children.Add(chips);
        pilha.Children.Add(Margem(Cartao(fazer)));

        var acoes = new StackPanel();
        acoes.Children.Add(Titulo("Minhas últimas ações"));
        if (ultimas.Count == 0) acoes.Children.Add(Suave("Ainda não fez nada hoje. As ações dele aparecem aqui."));
        foreach (var x in ultimas.Take(3)) acoes.Children.Add(Linha(x.Descricao, x.DataHora.ToString("HH:mm")));
        pilha.Children.Add(Margem(Cartao(acoes)));

        var menu = new StackPanel();
        menu.Children.Add(Titulo("O que aparece no meu menu"));
        var fundo = new Border { Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x1B, 0x33)), CornerRadius = new CornerRadius(10), Padding = new Thickness(10) };
        var grupos = new StackPanel();
        foreach (var (grupo, itens) in MenuDe(_f))
        {
            if (grupo.Length > 0) grupos.Children.Add(new TextBlock { Text = grupo, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB3, 0xD1)), Margin = new Thickness(0, 8, 0, 4) });
            var w = new WrapPanel();
            foreach (var i in itens) w.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x2C, 0x4D)), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 6),
                Child = new TextBlock { Text = i, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
            });
            grupos.Children.Add(w);
        }
        fundo.Child = grupos; menu.Children.Add(fundo);
        pilha.Children.Add(Margem(Cartao(menu)));
        return pilha;
    }

    /// <summary>O que o menu lateral mostra para este funcionário (mesma regra do MainViewModel).</summary>
    public static List<(string Grupo, List<string> Itens)> MenuDe(Funcionario f)
    {
        var r = new List<(string, List<string>)> { ("", new() { "Início" }) };
        var vendas = new List<string>();
        if (f.Pode(Permissao.Vender)) vendas.AddRange(new[] { "PDV", "Venda Cliente", "Atacado rápido" });
        if (f.Pode(Permissao.Caixa)) vendas.AddRange(new[] { "Caixa", "Trocas" });
        if (f.Pode(Permissao.Vender)) vendas.AddRange(new[] { "Orçamentos", "Pedidos" });
        if (f.Pode(Permissao.Relatorios)) vendas.AddRange(new[] { "Mais vendidos", "Desempenho" });
        if (vendas.Count > 0) r.Add(("Vendas", vendas));
        if (f.Pode(Permissao.Estoque)) r.Add(("Estoque", new() { "Resumo", "Estoque da loja", "Estoque fábrica" }));
        var gestao = new List<string>();
        if (f.PodeAlguma(Permissoes.Gestao)) gestao.Add("Gestão");
        if (f.Pode(Permissao.Configuracoes)) gestao.Add("Configurações");
        if (gestao.Count > 0) r.Add(("Gestão", gestao));
        return r;
    }

    public static string NomeDaEntrada(string? chave) => chave switch
    {
        "pdv" => "PDV", "caixa" => "Caixa", "estoque" => "Estoque da loja", "fabrica" => "Estoque fábrica", "etiquetas" => "Nexus Etiquetas", _ => "Início",
    };

    // ---------- ações ----------
    private void EscolherFoto()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens|*.jpg;*.jpeg;*.png", Title = "Escolha a sua foto" };
        if (d.ShowDialog(this) != true) return;
        try { _foto = FotoFuncionario.Preparar(System.IO.File.ReadAllBytes(d.FileName)); _fotoMudou = true; AtualizarFoto(); }
        catch (RegraDeNegocioException ex) { Aviso(ex.Message, erro: true); }
    }

    private async Task TrocarPinAsync()
    {
        if (_servico is null) return;
        try
        {
            await _servico.DefinirPinAsync(_f.Id, _novoPin.Password);
            _novoPin.Clear();
            Aviso("PIN trocado. Use o novo na próxima entrada.", erro: false);
        }
        catch (RegraDeNegocioException ex) { Aviso(ex.Message, erro: true); }
    }

    private async Task SalvarAsync()
    {
        if (_servico is null) { Close(); return; }
        try
        {
            var ficha = new FichaFuncionario(_f.Cpf, _f.Rg, _f.DataNascimento, _f.Email, _f.Cep, _f.Endereco, _f.Numero, _f.Complemento, _f.Bairro, _f.Cidade, _f.Estado,
                _f.DataAdmissao, _f.SalarioCentavos, _f.ContatoEmergenciaNome, _f.ContatoEmergenciaTelefone, _f.Observacao, _foto);
            await _servico.EditarAsync(_f.Id, new DadosFuncionario(_f.Nome, _f.Perfil, _f.PermissoesPersonalizadas, _f.Cargo, _telefone.Text, ficha));
            _f.Telefone = string.IsNullOrWhiteSpace(_telefone.Text) ? null : _telefone.Text.Trim();
            _f.Foto = _foto;
            Sessao.Notificar();
            DialogResult = true;
        }
        catch (RegraDeNegocioException ex) { Aviso(ex.Message, erro: true); }
    }

    private void Aviso(string texto, bool erro)
    {
        _mensagem.Text = texto;
        _mensagem.SetResourceReference(TextBlock.ForegroundProperty, erro ? "CorNegativo" : "CorTextoSuave");
    }

    private void AtualizarFoto()
    {
        var img = FotoFuncionario.ParaImagem(_foto);
        if (img is not null) _avatar.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        else _avatar.Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x8A), Color.FromRgb(0x38, 0xBD, 0xF8), 45);
        var iniciais = string.Concat(_f.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpper(p[0])));
        _avatar.Child = img is null ? new TextBlock { Text = iniciais, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null;
        _avatar.SetResourceReference(Border.BorderBrushProperty, "CorPainel");
        _removerFoto.IsEnabled = _foto is not null;
    }

    // ---------- pedaços visuais ----------
    private static Style? TryStyle(string chave) => Application.Current?.TryFindResource(chave) as Style;

    private static Button Botao(string texto, bool primario)
    {
        var b = new Button { Content = texto, MinHeight = 34, Padding = new Thickness(14, 4, 14, 4) };
        if (TryStyle(primario ? "BotaoPrimario" : "BotaoSecundario") is { } s) b.Style = s;
        return b;
    }

    private static Border Cartao(UIElement filho)
    {
        var b = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13), Padding = new Thickness(16, 13, 16, 14), Child = filho };
        b.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        b.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        return b;
    }

    private static UIElement Margem(UIElement e) { if (e is FrameworkElement fe) fe.Margin = new Thickness(0, 13, 0, 0); return e; }

    private static UIElement Titulo(string texto, string? direita = null)
    {
        var t = new TextBlock { Text = texto, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        if (direita is null) return t;
        var d = new TextBlock { Text = direita, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        d.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        t.Margin = new Thickness(0);
        g.Children.Add(t); g.Children.Add(d);
        return g;
    }

    private static UIElement Linha(string rotulo, string valor)
    {
        var l = new TextBlock { Text = rotulo, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis };
        l.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        var v = new TextBlock { Text = valor, FontSize = 13.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        v.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        g.Children.Add(l); g.Children.Add(v);
        return g;
    }

    private static TextBlock Rotulo(string texto)
    {
        var t = new TextBlock { Text = texto, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 5) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        return t;
    }

    private static TextBlock Suave(string texto)
    {
        var t = new TextBlock { Text = texto, FontSize = 13.5, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        return t;
    }

    private static Border Numero(string rotulo, string valor)
    {
        var r = new TextBlock { Text = rotulo, FontSize = 12 };
        r.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        var v = new TextBlock { Text = valor, FontSize = 19, FontWeight = FontWeights.Bold };
        v.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var b = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(13, 10, 13, 10), Child = new StackPanel { Children = { r, v } } };
        b.SetResourceReference(Border.BackgroundProperty, "CorCabecalho");
        return b;
    }

    private static Border Chip(string nome, bool sim)
    {
        var t = new TextBlock { Text = (sim ? "✓ " : "") + nome, FontSize = 12.5, FontWeight = sim ? FontWeights.SemiBold : FontWeights.Normal };
        var b = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 6, 6), BorderThickness = new Thickness(1), Child = t };
        if (sim)
        {
            b.Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xF6, 0xEE)); b.BorderBrush = new SolidColorBrush(Color.FromRgb(0xB6, 0xE2, 0xC6));
            t.Foreground = new SolidColorBrush(Color.FromRgb(0x11, 0x6A, 0x34));
        }
        else { b.SetResourceReference(Border.BorderBrushProperty, "CorBorda"); t.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave"); }
        return b;
    }

    private static string Moeda(long centavos) => (centavos / 100m).ToString("C2", new System.Globalization.CultureInfo("pt-BR"));

    // ---------- abrir / capturar ----------
    /// <summary>Abre o "Meu perfil" de quem está logado. Devolve verdadeiro se salvou algo.</summary>
    public static async Task<bool> AbrirMeuAsync(Window? dono, ContainerDeServicos servicos, Action? trocarUsuario)
    {
        var f = Sessao.Atual;
        if (f is null) return false;
        var hoje = DateTime.Today;
        long mes = 0, dia = 0;
        List<Atividade> ultimas = new();
        try
        {
            var porMes = await servicos.Comissoes.VendidoPorVendedorAsync(new DateTime(hoje.Year, hoje.Month, 1), hoje.AddDays(1).AddTicks(-1));
            var porDia = await servicos.Comissoes.VendidoPorVendedorAsync(hoje, hoje.AddDays(1).AddTicks(-1));
            porMes.TryGetValue(f.Nome, out mes); porDia.TryGetValue(f.Nome, out dia);
            ultimas = (await servicos.Atividades.ListarAsync(new FiltroAtividades(De: hoje.AddDays(-30), Texto: f.Nome, Limite: 50))).Where(a => a.Operador == f.Nome).Take(3).ToList();
        }
        catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Meu perfil: não deu para ler os números.", ex); }
        var j = new PerfilFuncionarioWindow(f, servicos.Funcionarios, meu: true, mes, dia, ultimas, trocarUsuario) { Owner = dono };
        return j.ShowDialog() == true;
    }

    /// <summary>Desenha o perfil em PNG sem abrir (para conferir o visual).</summary>
    public static void SalvarPrint(Funcionario f, string arquivo, long mes, long dia, IReadOnlyList<Atividade> ultimas)
    {
        var j = new PerfilFuncionarioWindow(f, null, meu: true, mes, dia, ultimas, () => { });
        var raiz = j._raiz;
        j.Content = null;
        raiz.Measure(new Size(j.Width, double.PositiveInfinity));
        var tamanho = new Size(j.Width, raiz.DesiredSize.Height);
        raiz.Arrange(new Rect(tamanho));
        raiz.UpdateLayout();
        AberturaPdv.Salvar(raiz, tamanho, arquivo);
    }
}
