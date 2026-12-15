using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela do Administrador para ajustar as 10 permissões de um funcionário (seção 17.1).
/// Mexer em qualquer interruptor muda o cargo para Personalizado.
/// O administrador não pode tirar a própria permissão de Funcionários.
/// </summary>
public sealed class PermissoesFuncionarioPage : ContentPage
{
    private FuncionarioMobile _func;
    private PermissaoApp _permAtual;
    private PerfilApp _perfilAtual;
    private bool _suspensoAtual;

    private readonly Label _lblCargo;
    private readonly Button _btnSalvar;

    public PermissoesFuncionarioPage(FuncionarioMobile func)
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;
        _func = func;
        _permAtual = func.Permissoes;
        _perfilAtual = func.Perfil;
        _suspensoAtual = func.Suspenso;

        var ehProprioAdmin = func.Id == SessaoUsuario.FuncionarioId;

        _lblCargo = new Label
        {
            Text = $"Cargo: {PermissoesAppHelper.NomePerfil(_perfilAtual)}",
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Prim
        };

        var btnVoltar = new Button
        {
            Text = "Fechar",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Suave,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 36,
            Padding = new Thickness(12, 0)
        };
        btnVoltar.Clicked += async (_, _) => await Navigation.PopModalAsync();

        var topo = new Grid
        {
            Padding = new Thickness(16, 14, 16, 10),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        topo.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = func.Nome, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                _lblCargo
            }
        }, 0, 0);
        topo.Add(btnVoltar, 1, 0);

        var listaStack = new VerticalStackLayout { Spacing = 0 };
        for (int i = 0; i < PermissoesAppHelper.ListaPermissoes.Length; i++)
        {
            var (flag, nome, desc) = PermissoesAppHelper.ListaPermissoes[i];
            if (i > 0)
                listaStack.Children.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda });

            var travada = ehProprioAdmin && flag == PermissaoApp.Funcionarios;
            var sw = new Switch
            {
                IsToggled = (_permAtual & flag) == flag,
                IsEnabled = !travada,
                OnColor = TemaNexus.Prim,
                VerticalOptions = LayoutOptions.Center
            };
            sw.Toggled += (_, e) =>
            {
                if (e.Value) _permAtual |= flag;
                else _permAtual &= ~flag;
                _perfilAtual = PerfilApp.Personalizado;
                _lblCargo.Text = "Cargo: Personalizado (alterado à mão)";
            };

            var row = new Grid
            {
                Padding = new Thickness(14, 12),
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 12
            };
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = nome, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = travada ? "Você não pode remover sua própria permissão." : desc, FontSize = 12, TextColor = TemaNexus.Leve }
                }
            }, 0, 0);
            row.Add(sw, 1, 0);
            listaStack.Children.Add(row);
        }

        var cardPerms = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Content = listaStack
        };

        var swSuspenso = new Switch
        {
            IsToggled = _suspensoAtual,
            IsEnabled = !ehProprioAdmin,
            OnColor = TemaNexus.Perigo,
            VerticalOptions = LayoutOptions.Center
        };
        swSuspenso.Toggled += (_, e) => _suspensoAtual = e.Value;

        var suspRow = new Grid
        {
            Padding = new Thickness(14, 12),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12
        };
        suspRow.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Suspender acesso ao app", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Perigo },
                new Label { Text = "Impede este funcionário de entrar no Nexus Mobile", FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        suspRow.Add(swSuspenso, 1, 0);

        var cardSusp = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Content = suspRow
        };

        _btnSalvar = new Button
        {
            Text = "Salvar permissões",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 12,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48
        };
        _btnSalvar.Clicked += async (_, _) => await SalvarAsync();

        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children =
            {
                topo,
                new ScrollView
                {
                    Content = new VerticalStackLayout
                    {
                        Padding = new Thickness(16, 4, 16, 26),
                        Spacing = 14,
                        Children =
                        {
                            new Label { Text = "As abas do celular mudam automaticamente conforme os interruptores ligados abaixo. Vale na próxima abertura do app.", FontSize = 12.5, TextColor = TemaNexus.Suave },
                            cardPerms,
                            cardSusp,
                            _btnSalvar
                        }
                    }
                }
            }
        };
        Grid.SetRow(((Grid)Content).Children[1] as BindableObject, 1);
    }

    private async Task SalvarAsync()
    {
        _btnSalvar.IsEnabled = false;
        _btnSalvar.Text = "Salvando...";
        var atualizado = _func with
        {
            Perfil = _perfilAtual,
            Permissoes = _permAtual,
            Suspenso = _suspensoAtual
        };

        var (ok, msg) = await ServicoPerfisFirebase.SalvarFuncionarioAsync(atualizado, novo: false);
        if (!ok)
        {
            _btnSalvar.IsEnabled = true;
            _btnSalvar.Text = "Salvar permissões";
            await DisplayAlertAsync("Permissões", msg, "OK");
            return;
        }

        _func = atualizado;
        _btnSalvar.BackgroundColor = TemaNexus.Ok;
        _btnSalvar.Text = "✓ Permissões salvas!";
        await TemaNexus.AnimarToqueAsync(_btnSalvar);
        await Task.Delay(500);
        await Navigation.PopModalAsync();
    }
}
