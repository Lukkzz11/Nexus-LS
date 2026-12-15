using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Ajustes refeita do zero (aprovada no Antes vs Depois):
/// - Cartão de perfil no topo com foto redonda, nome, cargo e versão do app
/// - Grupos limpos em português simples (Conexão e Alertas, Segurança e Visual, Teste de Perfis)
/// - Opção exclusiva do Administrador para visualizar como outro perfil no celular.
/// </summary>
public sealed class AjustesView : ContentView
{
    private readonly Func<Task> _aoConectarErp;
    private readonly Func<Task> _aoSincronizarAgora;
    private readonly Action _aoTestarDigital;
    private readonly Func<Task> _aoProcurarAtualizacao;
    private readonly Func<string, string, string, Task<string?>> _aoEditarTexto;
    private readonly Func<Task>? _aoTrocarFoto;
    private readonly Func<Task>? _aoEscolherPreviaPerfil;

    private readonly Border _avatarBox;
    private readonly Label _lblNomePerfil;
    private readonly Label _lblCargoPerfil;
    private readonly Label _lblFirebaseSub;
    private readonly Label _lblPixResumo;
    private readonly Label _lblMetaResumo;
    private readonly Border _seloUpdate;
    private readonly Label _lblSeloUpdate;
    private readonly Switch _swDigital;
    private readonly VerticalStackLayout _secaoPrevia;
    private readonly Label _lblPreviaAtual;

    public AjustesView(
        Func<Task> aoConectarErp,
        Func<Task> aoSincronizarAgora,
        Action aoTestarDigital,
        Func<Task> aoProcurarAtualizacao,
        Func<string, string, string, Task<string?>> aoEditarTexto,
        Func<Task>? aoTrocarFoto = null,
        Func<Task>? aoEscolherPreviaPerfil = null)
    {
        _aoConectarErp = aoConectarErp;
        _aoSincronizarAgora = aoSincronizarAgora;
        _aoTestarDigital = aoTestarDigital;
        _aoProcurarAtualizacao = aoProcurarAtualizacao;
        _aoEditarTexto = aoEditarTexto;
        _aoTrocarFoto = aoTrocarFoto;
        _aoEscolherPreviaPerfil = aoEscolherPreviaPerfil;

        // Cartão de perfil no topo com versão do app
        _avatarBox = new Border
        {
            WidthRequest = 52,
            HeightRequest = 52,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 26 }
        };
        var tapFoto = new TapGestureRecognizer();
        tapFoto.Tapped += async (_, _) => { if (_aoTrocarFoto is not null) await _aoTrocarFoto(); };
        _avatarBox.GestureRecognizers.Add(tapFoto);

        _lblNomePerfil = new Label { FontSize = 15.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblCargoPerfil = new Label { FontSize = 12, TextColor = TemaNexus.Leve };
        var lblTrocarFoto = new Label { Text = "Trocar foto", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim };
        lblTrocarFoto.GestureRecognizers.Add(tapFoto);

        var versaoPill = TemaNexus.CriarSelo($"v{AppInfo.Current.VersionString}", "info");
        versaoPill.VerticalOptions = LayoutOptions.Start;

        var topoPerfilGrid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12
        };
        topoPerfilGrid.Add(_avatarBox, 0, 0);
        topoPerfilGrid.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 2,
            Children = { _lblNomePerfil, _lblCargoPerfil, lblTrocarFoto }
        }, 1, 0);
        topoPerfilGrid.Add(versaoPill, 2, 0);

        var cardPerfil = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = 16,
            Content = topoPerfilGrid
        };

        // Grupo 1: Conexão e Alertas
        _lblFirebaseSub = new Label { FontSize = 12, TextColor = TemaNexus.Ok };
        var swNotif = new Switch { IsToggled = AjustesApp.NotificarVendas, OnColor = TemaNexus.Prim };
        swNotif.Toggled += (_, e) =>
        {
            AjustesApp.NotificarVendas = e.Value;
            if (e.Value) NotificadorVendasAndroid.GarantirPermissaoECanal();
        };

        var grupoConexao = CriarGrupo(
            CriarLinhaAcao("Banco da loja (Firebase)", _lblFirebaseSub, async () => await _aoConectarErp()),
            CriarLinhaAcao("Sincronizar agora", new Label { Text = "Atualizar vendas, estoque e equipe", FontSize = 12, TextColor = TemaNexus.Leve }, async () => await _aoSincronizarAgora()),
            CriarLinhaSwitch("Notificações de vendas e reservas", "Avisa na hora quando entra venda ou reserva", swNotif));

        // Grupo 2: Segurança e Visual
        _swDigital = new Switch { IsToggled = AjustesApp.ExigirDigital, OnColor = TemaNexus.Prim };
        _swDigital.Toggled += (_, e) => AjustesApp.ExigirDigital = e.Value;

        var swTema = new Switch { IsToggled = AjustesApp.TemaEscuro, OnColor = TemaNexus.Prim };
        swTema.Toggled += (_, e) =>
        {
            if (AjustesApp.TemaEscuro == e.Value) return;
            AjustesApp.TemaEscuro = e.Value;
            App.AplicarTemaERecarregar();
        };

        _lblPixResumo = new Label { FontSize = 12, TextColor = TemaNexus.Leve };
        _lblMetaResumo = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        _lblSeloUpdate = new Label { Text = "Em dia", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Ok };
        _seloUpdate = new Border
        {
            BackgroundColor = TemaNexus.OkSuave,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Padding = new Thickness(9, 3),
            VerticalOptions = LayoutOptions.Center,
            Content = _lblSeloUpdate
        };

        var grupoSeguranca = CriarGrupo(
            CriarLinhaSwitch("Bloqueio ao abrir o app", "Digital, rosto, padrão (desenho) ou senha do celular", _swDigital),
            CriarLinhaSwitch("Tema escuro", "Aparência sóbria para ambientes com pouca luz", swTema),
            CriarLinhaAcao("Dados do Pix da loja", _lblPixResumo, EditarPixAsync),
            CriarLinhaAcao("Meta mensal da loja", _lblMetaResumo, EditarMetaAsync),
            CriarLinhaAcao("Atualização do aplicativo", new Label { Text = "Verificar se há nova versão disponível", FontSize = 12, TextColor = TemaNexus.Leve }, async () => await _aoProcurarAtualizacao(), _seloUpdate));

        // Grupo 3: Teste de Perfis (só Administrador real)
        _lblPreviaAtual = new Label { FontSize = 12, TextColor = TemaNexus.Prim };
        var grupoPrevia = CriarGrupo(
            CriarLinhaAcao("Visualizar como outro perfil", _lblPreviaAtual, async () =>
            {
                if (_aoEscolherPreviaPerfil is not null) await _aoEscolherPreviaPerfil();
            }));

        _secaoPrevia = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                RotuloSecao("TESTE DE PERFIS (EXCLUSIVO DO ADMINISTRADOR)"),
                grupoPrevia
            }
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 36),
                Spacing = 12,
                Children =
                {
                    new Label { Text = "Ajustes", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    cardPerfil,
                    RotuloSecao("CONEXÃO E ALERTAS"),
                    grupoConexao,
                    RotuloSecao("SEGURANÇA E VISUAL"),
                    grupoSeguranca,
                    _secaoPrevia
                }
            }
        };

        Atualizar();
    }

    public void Atualizar()
    {
        _lblNomePerfil.Text = SessaoUsuario.Nome;
        _lblCargoPerfil.Text = $"{PermissoesAppHelper.NomePerfil(SessaoUsuario.Perfil)} · {DadosLocais.NomeLoja}";

        var foto = SessaoUsuario.FotoCaminho;
        if (!string.IsNullOrWhiteSpace(foto) && File.Exists(foto))
        {
            _avatarBox.Content = new Image { Source = ImageSource.FromFile(foto), Aspect = Aspect.AspectFill, WidthRequest = 52, HeightRequest = 52 };
        }
        else
        {
            var ini = string.Join("", SessaoUsuario.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
            _avatarBox.Content = new Label
            {
                Text = string.IsNullOrWhiteSpace(ini) ? "N" : ini,
                FontSize = 19,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
        }

        if (NuvemDaLoja.Entrou)
        {
            _lblFirebaseSub.TextColor = MonitorFirebaseContinuo.EstaOnline ? TemaNexus.Ok : TemaNexus.Aviso;
            _lblFirebaseSub.Text = MonitorFirebaseContinuo.EstaOnline
                ? "● Conectado em tempo real"
                : "● Sem internet · reconecta sozinho";
        }
        else
        {
            _lblFirebaseSub.TextColor = TemaNexus.Aviso;
            _lblFirebaseSub.Text = "Desconectado · toque para entrar";
        }

        var pix = string.IsNullOrWhiteSpace(AjustesApp.ChavePix) ? "Não configurada" : AjustesApp.ChavePix;
        _lblPixResumo.Text = $"Chave: {pix} · Cidade: {AjustesApp.CidadeLoja}";
        _lblMetaResumo.Text = $"{DadosLocais.FormatarMoeda(AjustesApp.MetaMensal)} por mês";

        _secaoPrevia.IsVisible = SessaoUsuario.EhAdminReal;
        _swDigital.IsToggled = AjustesApp.ExigirDigital;
        _lblPreviaAtual.Text = SessaoUsuario.EmModoPrevia
            ? $"Visualizando como {PermissoesAppHelper.NomePerfil(SessaoUsuario.Perfil)} (toque para trocar)"
            : "Testar Gerente, Caixa, Fábrica ou Cliente";
    }

    public void MarcarAtualizacaoDisponivel(string versao)
    {
        _lblSeloUpdate.Text = $"v{versao}";
        _lblSeloUpdate.TextColor = Colors.White;
        _seloUpdate.BackgroundColor = TemaNexus.Prim;
    }

    private async Task EditarPixAsync()
    {
        var novaChave = await _aoEditarTexto("Chave Pix da loja", "Informe a chave Pix (CPF, CNPJ, e-mail, celular ou aleatória):", AjustesApp.ChavePix);
        if (novaChave is not null) AjustesApp.ChavePix = novaChave;

        var novaCidade = await _aoEditarTexto("Cidade no comprovante Pix", "Cidade exibida no banco do cliente ao pagar o QR Code:", AjustesApp.CidadeLoja);
        if (novaCidade is not null) AjustesApp.CidadeLoja = novaCidade;

        Atualizar();
    }

    private async Task EditarMetaAsync()
    {
        var txt = await _aoEditarTexto("Meta mensal da loja", "Valor da meta de vendas do mês (em reais):", AjustesApp.MetaMensal.ToString("0"));
        if (string.IsNullOrWhiteSpace(txt)) return;
        var limpo = txt.Replace("R$", "").Replace(".", "").Replace(",", ".").Trim();
        if (decimal.TryParse(limpo, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var valor) && valor > 0)
        {
            AjustesApp.MetaMensal = valor;
            Atualizar();
        }
    }

    private static Label RotuloSecao(string texto) => new()
    {
        Text = texto,
        FontSize = 11,
        FontAttributes = FontAttributes.Bold,
        TextColor = TemaNexus.Leve,
        Margin = new Thickness(4, 4, 0, -4)
    };

    private static Border CriarGrupo(params View[] linhas)
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        for (int i = 0; i < linhas.Length; i++)
        {
            stack.Add(linhas[i]);
            if (i < linhas.Length - 1)
                stack.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda, Margin = new Thickness(14, 0) });
        }

        return new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = 0,
            Content = stack
        };
    }

    private static View CriarLinhaAcao(string titulo, Label subtitulo, Func<Task> aoTocar, View? direitaExtra = null)
    {
        var grid = new Grid
        {
            Padding = new Thickness(14, 13),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10
        };
        grid.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = titulo, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                subtitulo
            }
        }, 0, 0);

        grid.Add(direitaExtra ?? new Label { Text = "›", FontSize = 20, TextColor = TemaNexus.Leve, VerticalOptions = LayoutOptions.Center }, 1, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await aoTocar();
        grid.GestureRecognizers.Add(tap);
        return grid;
    }

    private static View CriarLinhaSwitch(string titulo, string subtitulo, Switch sw)
    {
        var grid = new Grid
        {
            Padding = new Thickness(14, 11),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10
        };
        grid.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = titulo, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = subtitulo, FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        sw.VerticalOptions = LayoutOptions.Center;
        grid.Add(sw, 1, 0);
        return grid;
    }
}
