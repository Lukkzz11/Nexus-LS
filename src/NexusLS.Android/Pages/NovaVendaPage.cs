using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Pages;

public sealed class NovaVendaPage : ContentPage
{
    private readonly TaskCompletionSource<VendaMobile?> _tcs = new();
    public Task<VendaMobile?> Resultado => _tcs.Task;

    private string _forma = "Pix";

    public NovaVendaPage()
    {
        Title = "Nova venda rápida";
        BackgroundColor = TemaNexus.Fundo;

        var entryCliente = new Entry
        {
            Text = "Cliente balcão",
            Placeholder = "Nome do cliente",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            HeightRequest = 44
        };

        var pickerProduto = new Picker
        {
            Title = DadosLocais.Produtos.Count > 0 ? "Escolha o produto" : "Conecte ao Firebase para carregar os produtos",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            ItemsSource = DadosLocais.Produtos.Select(p => $"{p.Nome} — {DadosLocais.FormatarMoeda(p.PrecoVenda)}").ToList(),
            SelectedIndex = DadosLocais.Produtos.Count > 0 ? 0 : -1
        };

        var formas = new[] { "Pix", "Cartão crédito", "Dinheiro" };
        var formaBtns = new List<Button>();
        var formasGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            }
        };

        for (int i = 0; i < formas.Length; i++)
        {
            var f = formas[i];
            var ativo = f == _forma;
            var b = new Button
            {
                Text = f == "Cartão crédito" ? "Crédito" : f,
                BackgroundColor = ativo ? TemaNexus.Sel : TemaNexus.Painel,
                TextColor = ativo ? TemaNexus.Prim : TemaNexus.Suave,
                BorderColor = ativo ? TemaNexus.Prim : TemaNexus.BordaCampo,
                BorderWidth = 1,
                CornerRadius = 8,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 42
            };
            b.Clicked += (_, _) =>
            {
                _forma = f;
                for (int j = 0; j < formaBtns.Count; j++)
                {
                    var sel = formas[j] == _forma;
                    formaBtns[j].BackgroundColor = sel ? TemaNexus.Sel : TemaNexus.Painel;
                    formaBtns[j].TextColor = sel ? TemaNexus.Prim : TemaNexus.Suave;
                    formaBtns[j].BorderColor = sel ? TemaNexus.Prim : TemaNexus.BordaCampo;
                }
            };
            formaBtns.Add(b);
            formasGrid.Add(b, i, 0);
        }

        var btnFinalizar = new Button
        {
            Text = "Finalizar venda e enviar PDF",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 8,
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48
        };
        btnFinalizar.Clicked += async (_, _) =>
        {
            if (DadosLocais.Produtos.Count == 0)
            {
                await DisplayAlertAsync("Sem produtos carregados", "Conecte ao Firebase no topo da tela para carregar os produtos da loja primeiro.", "OK");
                return;
            }
            var idx = Math.Max(0, pickerProduto.SelectedIndex);
            var prod = DadosLocais.Produtos[idx];
            var venda = DadosLocais.RegistrarVenda(entryCliente.Text ?? "Cliente balcão", prod, _forma);
            btnFinalizar.BackgroundColor = TemaNexus.Ok;
            btnFinalizar.Text = "✓ Venda registrada!";
            await TemaNexus.AnimarToqueAsync(btnFinalizar);
            await Task.Delay(220);
            _tcs.TrySetResult(venda);
        };

        var btnCancelar = new Button
        {
            Text = "Cancelar",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Suave,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 44
        };
        btnCancelar.Clicked += (_, _) => _tcs.TrySetResult(null);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(18, 22),
                Spacing = 14,
                Children =
                {
                    new Label { Text = "Nova venda rápida", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = "Registra a venda e já monta o PDF com a mensagem padrão do Nexus.", FontSize = 13, TextColor = TemaNexus.Leve },
                    new Label { Text = "Cliente", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave },
                    new Border { BackgroundColor = TemaNexus.Painel, Stroke = TemaNexus.BordaCampo, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(10, 0), Content = entryCliente },
                    new Label { Text = "Produto", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave },
                    new Border { BackgroundColor = TemaNexus.Painel, Stroke = TemaNexus.BordaCampo, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(10, 0), Content = pickerProduto },
                    new Label { Text = "Forma de pagamento", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave },
                    formasGrid,
                    new BoxView { HeightRequest = 8, Color = Colors.Transparent },
                    btnFinalizar,
                    btnCancelar
                }
            }
        };
    }

    protected override bool OnBackButtonPressed()
    {
        _tcs.TrySetResult(null);
        return base.OnBackButtonPressed();
    }
}
