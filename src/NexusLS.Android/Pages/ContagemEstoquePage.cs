using System.Text;
using System.Text.Json;
using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Pages;

/// <summary>
/// Bônus N3: Contagem de estoque pelo celular bipando pela câmera.
/// Nunca altera o estoque do Firebase direto — gera um CSV compatível com Planilhas > Contagem do Nexus do PC.
/// </summary>
public sealed class ContagemEstoquePage : ContentPage
{
    private sealed record LinhaContagem(string ProdutoId, string Referencia, string Nome, string Tamanho, int Sistema, int Contado);

    private static string CaminhoSalvo => System.IO.Path.Combine(FileSystem.AppDataDirectory, "contagem_movel.json");

    private readonly List<LinhaContagem> _linhas = [];
    private readonly Entry _entryBusca;
    private readonly VerticalStackLayout _listaStack;
    private readonly Label _lblResumo;

    public ContagemEstoquePage()
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;

        CarregarSalvo();

        _lblResumo = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        var btnFechar = new Button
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
        btnFechar.Clicked += async (_, _) => await Navigation.PopModalAsync();

        var topo = new Grid
        {
            Padding = new Thickness(16, 14, 16, 8),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        topo.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Contagem de estoque", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                _lblResumo
            }
        }, 0, 0);
        topo.Add(btnFechar, 1, 0);

        var btnBipar = new Button
        {
            Text = "Bipar código pela câmera",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46
        };
        btnBipar.Clicked += async (_, _) => await BiparCameraAsync();

        _entryBusca = new Entry
        {
            Placeholder = "Ou digite referência / nome e toque em +",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve,
            FontSize = 13.5,
            HeightRequest = 42
        };

        var btnAddManual = new Button
        {
            Text = "+ Contar",
            BackgroundColor = TemaNexus.SelSuave,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 42,
            Padding = new Thickness(12, 0)
        };
        btnAddManual.Clicked += async (_, _) => await AdicionarPorBuscaAsync(_entryBusca.Text);

        var buscaGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        buscaGrid.Add(new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(10, 0),
            Content = _entryBusca
        }, 0, 0);
        buscaGrid.Add(btnAddManual, 1, 0);

        _listaStack = new VerticalStackLayout { Spacing = 8 };

        var btnExportar = new Button
        {
            Text = "Exportar CSV para o Nexus PC",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46
        };
        btnExportar.Clicked += async (_, _) => await ExportarCsvAsync();

        var btnZerar = new Button
        {
            Text = "Zerar contagem",
            BackgroundColor = TemaNexus.PerigoSuave,
            TextColor = TemaNexus.Perigo,
            CornerRadius = 10,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 40
        };
        btnZerar.Clicked += async (_, _) =>
        {
            if (_linhas.Count == 0) return;
            if (!await DisplayAlertAsync("Zerar contagem", "Apagar todos os itens contados nesta sessão?", "Zerar", "Cancelar")) return;
            _linhas.Clear();
            Salvar();
            Renderizar();
        };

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
                        Padding = new Thickness(16, 4, 16, 24),
                        Spacing = 12,
                        Children = { btnBipar, buscaGrid, _listaStack, btnExportar, btnZerar }
                    }
                }
            }
        };
        Grid.SetRow(((Grid)Content).Children[1] as BindableObject, 1);

        Renderizar();
    }

    private async Task BiparCameraAsync()
    {
        var leitor = new LeitorPage();
        await Navigation.PushModalAsync(leitor);
        var codigo = await leitor.Resultado;
        await Navigation.PopModalAsync();
        if (string.IsNullOrWhiteSpace(codigo)) return;

        await AdicionarPorBuscaAsync(codigo.Trim());
    }

    private async Task AdicionarPorBuscaAsync(string? termo)
    {
        var q = (termo ?? "").Trim();
        if (q.Length == 0) return;

        var candidatos = DadosLocais.Produtos
            .Where(p => p.CodigoBarras.Equals(q, StringComparison.OrdinalIgnoreCase)
                     || p.Referencia.Equals(q, StringComparison.OrdinalIgnoreCase)
                     || p.Nome.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(12)
            .ToList();

        if (candidatos.Count == 0)
        {
            await DisplayAlertAsync("Produto não encontrado", $"Nenhum produto encontrado para \"{q}\".", "OK");
            return;
        }

        var prod = candidatos[0];
        if (candidatos.Count > 1)
        {
            var nomes = candidatos.Select(p => $"{p.Nome} (Ref. {p.Referencia})").ToArray();
            var esc = await DisplayActionSheetAsync("Qual produto?", "Cancelar", null, nomes);
            if (string.IsNullOrEmpty(esc) || esc == "Cancelar") return;
            var idx = Array.IndexOf(nomes, esc);
            if (idx >= 0) prod = candidatos[idx];
        }

        string tam = "U";
        int estSistema = prod.EstoqueTotal;
        if (prod.Grade.Count > 0)
        {
            var tams = prod.Grade.Keys.ToArray();
            var escTam = tams.Length == 1
                ? tams[0]
                : await DisplayActionSheetAsync($"Tamanho · {prod.Nome}", "Cancelar", null, tams);
            if (string.IsNullOrEmpty(escTam) || escTam == "Cancelar") return;
            tam = escTam;
            estSistema = prod.Grade.TryGetValue(tam, out var s) ? s : 0;
        }

        var existenteIdx = _linhas.FindIndex(l => l.ProdutoId == prod.Id && l.Tamanho == tam);
        if (existenteIdx >= 0)
        {
            var l = _linhas[existenteIdx];
            _linhas[existenteIdx] = l with { Contado = l.Contado + 1 };
        }
        else
        {
            _linhas.Insert(0, new LinhaContagem(prod.Id, prod.Referencia, prod.Nome, tam, estSistema, 1));
        }

        _entryBusca.Text = "";
        Salvar();
        Renderizar();
    }

    private void Renderizar()
    {
        var totalPecas = _linhas.Sum(l => l.Contado);
        var divergencias = _linhas.Count(l => l.Contado != l.Sistema);
        _lblResumo.Text = $"{_linhas.Count} item(ns) · {totalPecas} peças contadas · {divergencias} diferença(s)";

        _listaStack.Children.Clear();
        if (_linhas.Count == 0)
        {
            _listaStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(16, 22),
                Content = new Label
                {
                    Text = "Toque em \"Bipar código pela câmera\" ou digite uma referência para começar a contagem.",
                    FontSize = 13,
                    TextColor = TemaNexus.Leve,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        for (int idx = 0; idx < _linhas.Count; idx++)
        {
            var i = idx;
            var l = _linhas[i];
            var diff = l.Contado - l.Sistema;
            var corDiff = diff == 0 ? TemaNexus.Ok : diff > 0 ? TemaNexus.Prim : TemaNexus.Perigo;
            var txtDiff = diff == 0 ? "Bateu ✓" : diff > 0 ? $"+{diff}" : $"{diff}";

            var btnMenos = new Button { Text = "−", WidthRequest = 32, HeightRequest = 32, Padding = 0, CornerRadius = 6, BackgroundColor = TemaNexus.Cab, TextColor = TemaNexus.Texto };
            btnMenos.Clicked += (_, _) =>
            {
                if (_linhas[i].Contado <= 1) _linhas.RemoveAt(i);
                else _linhas[i] = _linhas[i] with { Contado = _linhas[i].Contado - 1 };
                Salvar();
                Renderizar();
            };

            var btnMais = new Button { Text = "+", WidthRequest = 32, HeightRequest = 32, Padding = 0, CornerRadius = 6, BackgroundColor = TemaNexus.SelSuave, TextColor = TemaNexus.Prim };
            btnMais.Clicked += (_, _) =>
            {
                _linhas[i] = _linhas[i] with { Contado = _linhas[i].Contado + 1 };
                Salvar();
                Renderizar();
            };

            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 8
            };
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = $"{l.Nome} · {l.Tamanho}", FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = $"Ref. {l.Referencia} · Sistema: {l.Sistema} | Contado: {l.Contado} ({txtDiff})", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = corDiff }
                }
            }, 0, 0);
            row.Add(new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { btnMenos, btnMais } }, 1, 0);

            _listaStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(12, 10),
                Content = row
            });
        }
    }

    private async Task ExportarCsvAsync()
    {
        if (_linhas.Count == 0)
        {
            await DisplayAlertAsync("Contagem vazia", "Bipe ou adicione pelo menos um produto antes de exportar.", "OK");
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine("Referencia;Produto;Tamanho;Sistema;Contado;Diferenca");
        foreach (var l in _linhas)
            sb.AppendLine($"{l.Referencia};{l.Nome.Replace(';', ',')};{l.Tamanho};{l.Sistema};{l.Contado};{l.Contado - l.Sistema}");

        var pasta = System.IO.Path.Combine(FileSystem.CacheDirectory, "comprovantes");
        Directory.CreateDirectory(pasta);
        var caminho = System.IO.Path.Combine(pasta, $"contagem-{DateTime.Now:yyyy-MM-dd-HHmm}.csv");
        File.WriteAllText(caminho, sb.ToString(), new UTF8Encoding(true));

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "Exportar contagem de estoque (CSV)",
            File = new ShareFile(caminho)
        });
    }

    private void Salvar()
    {
        try { File.WriteAllText(CaminhoSalvo, JsonSerializer.Serialize(_linhas)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Antes o erro sumia calado e a contagem se perdia ao fechar o app.
            RegistroDeFalhas.Gravar("guardar a contagem de estoque", ex);
            _ = DisplayAlertAsync("Contagem", "Não consegui guardar a contagem no celular (pouco espaço?). Exporte o CSV antes de fechar.", "OK");
        }
    }

    private void CarregarSalvo()
    {
        try
        {
            if (!File.Exists(CaminhoSalvo)) return;
            var dados = JsonSerializer.Deserialize<List<LinhaContagem>>(File.ReadAllText(CaminhoSalvo));
            if (dados is not null) _linhas.AddRange(dados);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            RegistroDeFalhas.Gravar("ler a contagem de estoque guardada", ex);
        }
    }
}
