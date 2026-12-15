using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela "Mais / Perfil" escalável e sensível às permissões:
/// - Foto de perfil (tocar abre câmera/galeria, mostra foto redonda, botão "Remover foto")
/// - Itens agrupados em Loja / Empresa / Aplicativo — sem permissão aparecem travados ("Sem permissão")
///   em vez de sumir sem explicar (regra 15.1).
/// </summary>
public sealed class MaisView : ContentView
{
    private readonly Action<string> _aoAbrirDestino;
    private readonly Func<Task> _aoTrocarFoto;
    private readonly Action<string> _toast;
    private readonly VerticalStackLayout _corpo;

    public MaisView(Action<string> aoAbrirDestino, Func<Task> aoTrocarFoto, Action<string> toast)
    {
        _aoAbrirDestino = aoAbrirDestino;
        _aoTrocarFoto = aoTrocarFoto;
        _toast = toast;

        _corpo = new VerticalStackLayout
        {
            Padding = new Thickness(16, 14, 16, 26),
            Spacing = 14
        };

        Content = new ScrollView { Content = _corpo };
        SessaoUsuario.SessaoAlterada += () => MainThread.BeginInvokeOnMainThread(Atualizar);
        SessaoUsuario.FotoAlterada += () => MainThread.BeginInvokeOnMainThread(Atualizar);
        Atualizar();
    }

    public void Atualizar()
    {
        _corpo.Children.Clear();

        // Cabeçalho de Perfil com Foto (todos os perfis!)
        View avatarConteudo;
        if (!string.IsNullOrWhiteSpace(SessaoUsuario.FotoCaminho) && File.Exists(SessaoUsuario.FotoCaminho))
        {
            avatarConteudo = new Image
            {
                Source = ImageSource.FromFile(SessaoUsuario.FotoCaminho),
                Aspect = Aspect.AspectFill,
                WidthRequest = 56,
                HeightRequest = 56
            };
        }
        else
        {
            var iniciais = string.Concat(SessaoUsuario.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpper(p[0])));
            avatarConteudo = new Label
            {
                Text = string.IsNullOrEmpty(iniciais) ? "N" : iniciais,
                FontSize = 20,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
        }

        var avatarBorder = new Border
        {
            WidthRequest = 56,
            HeightRequest = 56,
            BackgroundColor = TemaNexus.Navy,
            Stroke = TemaNexus.Prim,
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = 28 },
            Content = avatarConteudo
        };
        var tapFoto = new TapGestureRecognizer();
        tapFoto.Tapped += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(avatarBorder);
            await _aoTrocarFoto();
        };
        avatarBorder.GestureRecognizers.Add(tapFoto);

        var perfilGrid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12
        };
        perfilGrid.Add(avatarBorder, 0, 0);
        perfilGrid.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 2,
            Children =
            {
                new Label { Text = SessaoUsuario.Nome, FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = $"{PermissoesAppHelper.NomePerfil(SessaoUsuario.Perfil)} · Toque na foto para alterar", FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 1, 0);
        perfilGrid.Add(TemaNexus.CriarSelo(PermissoesAppHelper.NomePerfil(SessaoUsuario.Perfil), "ok"), 2, 0);

        _corpo.Children.Add(new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(14, 14),
            Content = perfilGrid
        });

        if (!SessaoUsuario.EhCliente)
        {
            _corpo.Children.Add(CriarGrupo("LOJA E OPERAÇÃO",
                Item("clientes", "Clientes e limites", "Ficha, crediário e WhatsApp", IconesNexus.Etiqueta, SessaoUsuario.Tem(PermissaoApp.Clientes)),
                Item("docs", "PDFs e Relatórios", "Todos os 11 PDFs oficiais + Central", IconesNexus.Documento, SessaoUsuario.Tem(PermissaoApp.Relatorios) || SessaoUsuario.Tem(PermissaoApp.Vender)),
                Item("fabrica", "Fábrica e Produção", "Ordens, etapas, material e perdas", IconesNexus.Caixa, SessaoUsuario.Tem(PermissaoApp.Producao) || SessaoUsuario.Tem(PermissaoApp.Estoque)),
                Item("caixa", "Meu caixa", "Abrir, sangria, suprimento e fechar", IconesNexus.Dinheiro, SessaoUsuario.Tem(PermissaoApp.Caixa)),
                Item("reservas", $"Reservas de clientes ({ServicoPerfisFirebase.Reservas.Count})", "Peças reservadas pelo app", IconesNexus.Sino, SessaoUsuario.Tem(PermissaoApp.Clientes) || SessaoUsuario.Tem(PermissaoApp.Vender))));

            _corpo.Children.Add(CriarGrupo("EMPRESA E GESTÃO",
                Item("funcionarios", "Funcionários e permissões", "Cadastrar equipe e ajustar 10 permissões", IconesNexus.Digital, SessaoUsuario.Tem(PermissaoApp.Funcionarios)),
                Item("dinheiro", "Dinheiro e Financeiro", "Resumo financeiro e contas", IconesNexus.Cartao, SessaoUsuario.Tem(PermissaoApp.Financeiro))));
        }

        _corpo.Children.Add(CriarGrupo("APLICATIVO",
            Item("ajustes", "Ajustes e Conta", "Firebase, Pix, digital, tema escuro e atualização", IconesNexus.Engrenagem, true)));
    }

    private View Item(string destino, string titulo, string sub, string iconeSvg, bool liberado)
    {
        var g = new Grid
        {
            Padding = new Thickness(14, 12),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            Opacity = liberado ? 1.0 : 0.55
        };
        g.Add(IconesNexus.CriarEmblema(iconeSvg, liberado ? TemaNexus.Prim : TemaNexus.Leve, liberado ? TemaNexus.SelSuave : TemaNexus.Cab), 0, 0);
        g.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = titulo, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = liberado ? sub : "Sem permissão (peça ao administrador)", FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 1, 0);
        g.Add(new Label
        {
            Text = liberado ? "›" : "🔒",
            FontSize = liberado ? 20 : 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Leve,
            VerticalOptions = LayoutOptions.Center
        }, 2, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (!liberado) { _toast("Você não tem permissão para abrir esta tela."); return; }
            await TemaNexus.AnimarToqueAsync(g);
            _aoAbrirDestino(destino);
        };
        g.GestureRecognizers.Add(tap);
        return g;
    }

    private static VerticalStackLayout CriarGrupo(string titulo, params View[] linhas)
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        for (int i = 0; i < linhas.Length; i++)
        {
            if (i > 0) stack.Children.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda, Margin = new Thickness(58, 0, 0, 0) });
            stack.Children.Add(linhas[i]);
        }
        return new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new Label { Text = titulo, FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, Margin = new Thickness(4, 0, 0, 0) },
                new Border
                {
                    BackgroundColor = TemaNexus.Painel,
                    Stroke = TemaNexus.Borda,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    Content = stack
                }
            }
        };
    }
}
