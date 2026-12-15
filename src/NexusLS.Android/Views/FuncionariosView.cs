using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Views;

/// <summary>
/// Aba Funcionários / Equipe:
/// - Administrador: lista, "+ Novo" (Nome e Celular obrigatórios; E-mail e CPF opcionais) e ajustar 10 permissões.
/// - Gerente: visualiza a equipe (somente leitura).
/// </summary>
public sealed class FuncionariosView : ContentView
{
    private readonly Func<Task> _aoNovoFuncionario;
    private readonly Func<FuncionarioMobile, Task> _aoTocarFuncionario;
    private readonly Label _lblSub;
    private readonly Button _btnNovo;
    private readonly VerticalStackLayout _listaStack;

    public FuncionariosView(Func<Task> aoNovoFuncionario, Func<FuncionarioMobile, Task> aoTocarFuncionario)
    {
        _aoNovoFuncionario = aoNovoFuncionario;
        _aoTocarFuncionario = aoTocarFuncionario;

        _lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };
        _btnNovo = new Button
        {
            Text = "+ Novo",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 9,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 36,
            Padding = new Thickness(14, 0),
            VerticalOptions = LayoutOptions.Center
        };
        _btnNovo.Clicked += async (_, _) => await _aoNovoFuncionario();

        var cab = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        cab.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Funcionários", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                _lblSub
            }
        }, 0, 0);
        cab.Add(_btnNovo, 1, 0);

        _listaStack = new VerticalStackLayout { Spacing = 8 };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 26),
                Spacing = 14,
                Children = { cab, _listaStack }
            }
        };

        ServicoPerfisFirebase.EquipeAlterada += () => MainThread.BeginInvokeOnMainThread(Atualizar);
        Atualizar();
    }

    public void Atualizar()
    {
        _btnNovo.IsVisible = SessaoUsuario.EhAdmin;
        var funcs = ServicoPerfisFirebase.Funcionarios;
        _lblSub.Text = funcs.Count > 0
            ? $"{funcs.Count} funcionário(s) · toque para ver permissões"
            : "Cadastre sua equipe para liberar acesso por perfil";

        _listaStack.Children.Clear();
        if (funcs.Count == 0)
        {
            _listaStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(18, 24),
                Content = new Label
                {
                    Text = "Nenhum funcionário cadastrado ainda no Firebase.\nToque em \"+ Novo\" para cadastrar (nome e celular obrigatórios; e-mail e CPF são opcionais).",
                    FontSize = 13,
                    TextColor = TemaNexus.Leve,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var f in funcs)
        {
            var iniciais = string.Concat(f.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpper(p[0])));
            var avatar = new Border
            {
                WidthRequest = 40,
                HeightRequest = 40,
                BackgroundColor = f.Suspenso ? TemaNexus.PerigoSuave : TemaNexus.SelSuave,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                VerticalOptions = LayoutOptions.Center,
                Content = new Label
                {
                    Text = string.IsNullOrEmpty(iniciais) ? "F" : iniciais,
                    FontSize = 14,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = f.Suspenso ? TemaNexus.Perigo : TemaNexus.Prim,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            };

            var row = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 12
            };
            row.Add(avatar, 0, 0);
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = f.Nome, FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = $"{PermissoesAppHelper.NomePerfil(f.Perfil)} · {f.Celular}", FontSize = 12, TextColor = TemaNexus.Leve }
                }
            }, 1, 0);
            row.Add(TemaNexus.CriarSelo(f.Suspenso ? "Suspenso" : "Ativo", f.Suspenso ? "perigo" : "ok"), 2, 0);

            var card = new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(12, 11),
                Content = row
            };
            var funcLocal = f;
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                await TemaNexus.AnimarToqueAsync(card);
                await _aoTocarFuncionario(funcLocal);
            };
            card.GestureRecognizers.Add(tap);
            _listaStack.Children.Add(card);
        }
    }
}
