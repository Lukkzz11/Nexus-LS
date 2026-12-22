using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Pages;

/// <summary>Uma opção da folha: chave devolvida, texto, explicação curta, ícone (caminho SVG) e se é ação de apagar.</summary>
public sealed record OpcaoDaFolha(string Chave, string Titulo, string Descricao, string Icone, bool Perigo = false);

/// <summary>
/// Folha que sobe de baixo no padrão do Nexus Mobile (mesmo visual da tela de atualização):
/// alça, título com explicação, botão X, opções com ícone em quadradinho e "Cancelar" no fim.
/// Use no lugar do <c>DisplayActionSheet</c> do Android, que destoa do app.
/// </summary>
public sealed class FolhaDeOpcoesPage : ContentPage
{
    // Ícones das opções de foto (traço 1.9, mesmo estilo de IconesNexus).
    public const string IconeGaleria = "M5 3H19A2 2 0 0 1 21 5V19A2 2 0 0 1 19 21H5A2 2 0 0 1 3 19V5A2 2 0 0 1 5 3ZM8.5 10A1.5 1.5 0 1 0 8.5 7A1.5 1.5 0 0 0 8.5 10ZM21 15L16 10L5 21";
    public const string IconeCamera = "M23 19A2 2 0 0 1 21 21H3A2 2 0 0 1 1 19V8A2 2 0 0 1 3 6H7L9 3H15L17 6H21A2 2 0 0 1 23 8ZM12 17A4 4 0 1 0 12 9A4 4 0 0 0 12 17Z";
    public const string IconeLixeira = "M3 6H21M8 6V4A2 2 0 0 1 10 2H14A2 2 0 0 1 16 4V6M19 6L18 20A2 2 0 0 1 16 22H8A2 2 0 0 1 6 20L5 6M10 11V17M14 11V17";

    private readonly TaskCompletionSource<string?> _resposta = new();
    private readonly Border _folha;
    private bool _fechando;

    /// <summary>Mostra a folha e devolve a chave escolhida (null = cancelou ou tocou fora).</summary>
    public static async Task<string?> MostrarAsync(INavigation navegacao, string titulo, string subtitulo,
        IReadOnlyList<OpcaoDaFolha> opcoes, View? destaque = null)
    {
        var pagina = new FolhaDeOpcoesPage(titulo, subtitulo, opcoes, destaque);
        await navegacao.PushModalAsync(pagina, animated: false);
        return await pagina._resposta.Task;
    }

    private FolhaDeOpcoesPage(string titulo, string subtitulo, IReadOnlyList<OpcaoDaFolha> opcoes, View? destaque)
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = Color.FromRgba(15, 23, 42, 0.52);

        var alca = new BoxView
        {
            WidthRequest = 40,
            HeightRequest = 4,
            CornerRadius = 2,
            Color = TemaNexus.BordaCampo,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 10, 0, 6)
        };

        var btnX = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 17 },
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "×",
                FontSize = 20,
                TextColor = TemaNexus.Suave,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0)
            }
        };
        Tocar(btnX, () => _ = FecharAsync(null));

        var cab = new Grid
        {
            Padding = new Thickness(20, 4, 18, 14),
            ColumnSpacing = 14,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            }
        };
        if (destaque is not null)
        {
            destaque.VerticalOptions = LayoutOptions.Center;
            cab.Add(destaque, 0, 0);
        }
        cab.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = titulo, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = subtitulo, FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 1, 0);
        cab.Add(btnX, 2, 0);

        var lista = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(16, 14, 16, 0) };
        for (var i = 0; i < opcoes.Count; i++)
            lista.Add(CriarLinha(opcoes[i]));

        var btnCancelar = new Border
        {
            HeightRequest = 48,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Margin = new Thickness(16, 14, 16, 22),
            Content = new Label
            {
                Text = "Cancelar",
                FontSize = 15,
                FontAttributes = FontAttributes.Bold,
                TextColor = TemaNexus.Suave,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        };
        Tocar(btnCancelar, () => _ = FecharAsync(null));

        _folha = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22, 22, 0, 0) },
            VerticalOptions = LayoutOptions.End,
            Content = new VerticalStackLayout
            {
                Children =
                {
                    alca,
                    cab,
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    lista,
                    btnCancelar
                }
            }
        };

        var fundo = new BoxView { Color = Colors.Transparent };
        Tocar(fundo, () => _ = FecharAsync(null));

        Content = new Grid { Children = { fundo, _folha } };
    }

    private View CriarLinha(OpcaoDaFolha op)
    {
        var corIcone = op.Perigo ? TemaNexus.Perigo : TemaNexus.Prim;
        var corFundoIcone = op.Perigo ? TemaNexus.PerigoSuave : TemaNexus.SelSuave;

        var grade = new Grid
        {
            ColumnSpacing = 14,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            }
        };
        grade.Add(IconesNexus.CriarEmblema(op.Icone, corIcone, corFundoIcone, caixa: 42, icone: 20, raio: 12), 0, 0);
        grade.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = op.Titulo, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = op.Perigo ? TemaNexus.Perigo : TemaNexus.Texto },
                new Label { Text = op.Descricao, FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 1, 0);
        grade.Add(new Label
        {
            Text = "›",
            FontSize = 22,
            TextColor = TemaNexus.Leve,
            VerticalOptions = LayoutOptions.Center
        }, 2, 0);

        var linha = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = op.Perigo ? TemaNexus.PerigoSuave : TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(12, 11, 14, 11),
            Content = grade
        };
        Tocar(linha, async () =>
        {
            linha.BackgroundColor = op.Perigo ? TemaNexus.PerigoSuave : TemaNexus.Hover;
            await TemaNexus.AnimarToqueAsync(linha);
            await FecharAsync(op.Chave);
        });
        return linha;
    }

    private static void Tocar(View alvo, Action acao)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => acao();
        alvo.GestureRecognizers.Add(tap);
    }

    private static void Tocar(View alvo, Func<Task> acao)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await acao();
        alvo.GestureRecognizers.Add(tap);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _folha.TranslationY = 160;
        _folha.Opacity = 0.6;
        _ = Task.WhenAll(
            _folha.TranslateToAsync(0, 0, 260, Easing.SpringOut),
            _folha.FadeToAsync(1, 180, Easing.CubicOut));
    }

    protected override bool OnBackButtonPressed()
    {
        _ = FecharAsync(null);
        return true;
    }

    private async Task FecharAsync(string? escolha)
    {
        if (_fechando) return;
        _fechando = true;
        await _folha.TranslateToAsync(0, 140, 160, Easing.CubicIn);
        await Navigation.PopModalAsync(animated: false);
        _resposta.TrySetResult(escolha);
    }
}
