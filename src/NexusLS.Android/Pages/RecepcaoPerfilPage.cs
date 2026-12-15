using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Pages;

/// <summary>
/// Recepção animada (2 a 3s) própria de cada perfil ao entrar no app (Seção 15.8 / PEDIDO_ANTIGRAVITY_MOBILE.md).
/// Mostra avatar com anel, "Olá, Nome", selo do perfil e 3 passos reais ganhando ✓ verde.
/// Respeita "Reduzir movimento" do aparelho.
/// </summary>
public sealed class RecepcaoPerfilPage : ContentPage
{
    private readonly List<(Label Icone, Label Texto)> _passos = [];
    private readonly Border _anelAvatar;

    public RecepcaoPerfilPage(PerfilApp perfil, string nomeUsuario)
    {
        Shell.SetNavBarIsVisible(this, false);

        var (fundo, corSelo, textoSelo, passosTexto) = perfil switch
        {
            PerfilApp.Gerente => (
                Color.FromArgb("#0D1526"),
                Color.FromArgb("#0067B8"),
                "Gerente · " + DadosLocais.NomeLoja,
                new[] { "Conferindo sua conta", "Buscando o que espera sua aprovação", "Carregando a equipe de hoje" }),

            PerfilApp.OperadorDeCaixa => (
                Color.FromArgb("#0B2545"),
                Color.FromArgb("#0284C7"),
                "Operador de caixa · " + DadosLocais.NomeLoja,
                new[] { "Conferindo sua conta", "Carregando suas permissões de Caixa", "Conferindo o caixa de hoje" }),

            PerfilApp.FuncionarioFabrica => (
                Color.FromArgb("#431407"),
                Color.FromArgb("#D97706"),
                "Fábrica · " + DadosLocais.NomeLoja,
                new[] { "Conferindo sua conta", "Carregando ordens de produção", "Verificando estoque de material" }),

            PerfilApp.Cliente => (
                Color.FromArgb("#0F172A"),
                Color.FromArgb("#15803D"),
                "Cliente · " + DadosLocais.NomeLoja,
                new[] { "Conferindo seu cadastro", "Buscando o seu limite", "Buscando as suas parcelas e compras" }),

            _ => (
                Color.FromArgb("#0D1526"),
                Color.FromArgb("#0067B8"),
                "Administrador · " + DadosLocais.NomeLoja,
                new[] { "Conferindo sua conta", "Carregando vendas e financeiro", "Sincronizando com o Nexus do PC" })
        };

        BackgroundColor = fundo;

        var iniciais = string.Join("", nomeUsuario.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
        if (string.IsNullOrWhiteSpace(iniciais)) iniciais = "N";

        View conteudoAvatar;
        var foto = SessaoUsuario.FotoCaminho;
        if (!string.IsNullOrWhiteSpace(foto) && File.Exists(foto))
        {
            conteudoAvatar = new Image { Source = ImageSource.FromFile(foto), Aspect = Aspect.AspectFill, WidthRequest = 74, HeightRequest = 74 };
        }
        else
        {
            conteudoAvatar = new Label
            {
                Text = iniciais,
                FontSize = 28,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
        }

        _anelAvatar = new Border
        {
            WidthRequest = 84,
            HeightRequest = 84,
            BackgroundColor = Color.FromArgb("#1E293B"),
            Stroke = corSelo,
            StrokeThickness = 3,
            StrokeShape = new RoundRectangle { CornerRadius = 42 },
            HorizontalOptions = LayoutOptions.Center,
            Content = conteudoAvatar
        };

        var selo = new Border
        {
            BackgroundColor = corSelo,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Padding = new Thickness(14, 5),
            HorizontalOptions = LayoutOptions.Center,
            Content = new Label { Text = textoSelo, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
        };

        var listaPassos = new VerticalStackLayout { Spacing = 10, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var texto in passosTexto)
        {
            var ico = new Label { Text = "○", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#64748B"), VerticalOptions = LayoutOptions.Center };
            var lbl = new Label { Text = texto, FontSize = 14, TextColor = Color.FromArgb("#CBD5E1"), VerticalOptions = LayoutOptions.Center };
            _passos.Add((ico, lbl));
            listaPassos.Add(new HorizontalStackLayout { Spacing = 10, HorizontalOptions = LayoutOptions.Center, Children = { ico, lbl } });
        }

        Content = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center,
            Padding = 28,
            Spacing = 12,
            Children =
            {
                _anelAvatar,
                new Label { Text = $"Olá, {nomeUsuario}", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center },
                selo,
                listaPassos
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (AnimacoesNexus.ReduzirMovimento)
        {
            foreach (var (ico, lbl) in _passos)
            {
                ico.Text = "✓";
                ico.TextColor = Color.FromArgb("#4ADE80");
                lbl.TextColor = Colors.White;
            }
            await Task.Delay(450);
            if (Navigation.ModalStack.Contains(this))
                await Navigation.PopModalAsync(animated: false);
            return;
        }

        _anelAvatar.Scale = 0.85;
        await _anelAvatar.ScaleToAsync(1.0, 260, Easing.CubicOut);

        foreach (var (ico, lbl) in _passos)
        {
            await Task.Delay(520);
            ico.Text = "✓";
            ico.TextColor = Color.FromArgb("#4ADE80");
            lbl.TextColor = Colors.White;
            lbl.FontAttributes = FontAttributes.Bold;
        }

        await Task.Delay(420);
        if (Navigation.ModalStack.Contains(this))
            await Navigation.PopModalAsync(animated: true);
    }
}
