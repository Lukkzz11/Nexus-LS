using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Documentos e PDFs simplificada (aprovada no Antes vs Depois):
/// - "Vendas do período" e "Resumo de hoje" mostram primeiro SÓ o valor principal;
/// - Ao tocar no cartão, ele expande mostrando os detalhes e o botão de enviar PDF no WhatsApp;
/// - Estoque/Reposição e Clientes/Equipe também vêm recolhidos em grupos limpos.
/// </summary>
public sealed class DocsView : ContentView
{
    private const string UrlCentralDocumentos = "https://central-documentos-gamma.vercel.app";

    private readonly Func<RelatorioMobile, Task> _aoCompartilharRelatorio;
    private readonly Action<string> _mostrarToast;

    private readonly Label _lblPeriodoValor;
    private readonly Label _lblPeriodoDetalhes;
    private readonly Label _lblHojeValor;
    private readonly Label _lblHojeDetalhes;
    private readonly VerticalStackLayout _grupoEstoqueCorpo;
    private readonly VerticalStackLayout _grupoPessoasCorpo;

    public DocsView(Func<RelatorioMobile, Task> aoCompartilharRelatorio, Action<string> mostrarToast, Action? aoEscanear = null)
    {
        _aoCompartilharRelatorio = aoCompartilharRelatorio;
        _mostrarToast = mostrarToast;

        // 1. Vendas do Período (mostra só o valor; expande ao tocar)
        _lblPeriodoValor = new Label { Text = "R$ 0,00", FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblPeriodoDetalhes = new Label { FontSize = 12.5, TextColor = TemaNexus.Suave, LineHeight = 1.35 };
        var btnPdfPeriodo = new Button
        {
            Text = "Enviar PDF no WhatsApp",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnPdfPeriodo.Clicked += async (_, _) => await CompartilharPorChaveAsync("vendas-do-periodo");

        var cardPeriodo = CriarCartaoExpansivel(
            "VENDAS DO PERÍODO",
            _lblPeriodoValor,
            new VerticalStackLayout { Spacing = 10, Padding = new Thickness(0, 10, 0, 0), Children = { _lblPeriodoDetalhes, btnPdfPeriodo } },
            abertoInicial: false);

        // 2. Resumo de Hoje (mostra só o valor; expande ao tocar)
        _lblHojeValor = new Label { Text = "R$ 0,00", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblHojeDetalhes = new Label { FontSize = 12.5, TextColor = TemaNexus.Suave, LineHeight = 1.35 };
        var btnPdfHoje = new Button
        {
            Text = "Gerar PDF do resumo de hoje",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnPdfHoje.Clicked += async (_, _) => await CompartilharPorChaveAsync("resumo-do-dia");

        var cardHoje = CriarCartaoExpansivel(
            "RESUMO DE HOJE",
            _lblHojeValor,
            new VerticalStackLayout { Spacing = 10, Padding = new Thickness(0, 10, 0, 0), Children = { _lblHojeDetalhes, btnPdfHoje } },
            abertoInicial: false);

        // 3. Grupo Estoque e Reposição (recolhido)
        _grupoEstoqueCorpo = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(0, 10, 0, 0) };
        var cardEstoque = CriarGrupoExpansivel("Estoque e Reposição", "Posição · Lista de reposição · Folha de inventário", _grupoEstoqueCorpo);

        // 4. Grupo Clientes e Equipe (recolhido)
        _grupoPessoasCorpo = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(0, 10, 0, 0) };
        var cardPessoas = CriarGrupoExpansivel("Clientes e Equipe", "Fichas · Extratos · Lembretes · Recibos · Desempenho", _grupoPessoasCorpo);

        // 5. Atalho discreto para Central de Documentos (Scanner IA + Drive)
        var btnCentralWeb = new Button
        {
            Text = "Abrir Central de Documentos (Scanner IA + Drive)",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Borda,
            BorderWidth = 1,
            CornerRadius = 12,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46,
            Margin = new Thickness(0, 6, 0, 0)
        };
        btnCentralWeb.Clicked += async (_, _) =>
        {
            try { await Browser.Default.OpenAsync(UrlCentralDocumentos, BrowserLaunchMode.SystemPreferred); }
            catch { _mostrarToast("Não foi possível abrir a Central de Documentos."); }
        };

        // 0. Escanear documento com a câmera: vira PDF com o texto lido e vai para o computador da loja.
        var btnEscanear = new Button
        {
            Text = "Escanear documento",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 12,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 52,
            IsVisible = aoEscanear is not null
        };
        btnEscanear.Clicked += (_, _) => aoEscanear?.Invoke();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 32),
                Spacing = 12,
                Children =
                {
                    new Label { Text = "Documentos e PDFs", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = "Toque em qualquer cartão para ver os detalhes e compartilhar o PDF oficial.", FontSize = 12.5, TextColor = TemaNexus.Leve, Margin = new Thickness(0, -6, 0, 4) },
                    btnEscanear,
                    cardPeriodo,
                    cardHoje,
                    cardEstoque,
                    cardPessoas,
                    btnCentralWeb
                }
            }
        };

        Atualizar();
    }

    public void Atualizar()
    {
        var ocultar = AjustesApp.OcultarValores;
        var hoje = DateTime.Today;
        var vendasHoje = DadosLocais.Vendas.Where(v => v.DataHora.Date == hoje).ToList();
        var totalHoje = vendasHoje.Sum(v => v.Total);

        var inicioMes = new DateTime(hoje.Year, hoje.Month, 1);
        var vendasMes = DadosLocais.Vendas.Where(v => v.DataHora.Date >= inicioMes).ToList();
        var totalMes = vendasMes.Sum(v => v.Total);
        var ticketMes = vendasMes.Count > 0 ? totalMes / vendasMes.Count : 0m;

        var pix = vendasMes.Where(v => v.FormaPagamento.Contains("Pix", StringComparison.OrdinalIgnoreCase)).Sum(v => v.Total);
        var cartao = vendasMes.Where(v => v.FormaPagamento.Contains("Cart", StringComparison.OrdinalIgnoreCase) || v.FormaPagamento.Contains("Créd", StringComparison.OrdinalIgnoreCase) || v.FormaPagamento.Contains("Déb", StringComparison.OrdinalIgnoreCase)).Sum(v => v.Total);
        var dinheiro = vendasMes.Where(v => v.FormaPagamento.Contains("Dinheiro", StringComparison.OrdinalIgnoreCase)).Sum(v => v.Total);
        var prazo = vendasMes.Where(v => v.FormaPagamento.Contains("prazo", StringComparison.OrdinalIgnoreCase)).Sum(v => v.Total);

        _lblPeriodoValor.Text = ocultar ? "R$ •••••" : DadosLocais.FormatarMoeda(totalMes);
        _lblPeriodoDetalhes.Text = ocultar
            ? $"{vendasMes.Count} vendas no mês · valores ocultos"
            : $"{vendasMes.Count} vendas no mês · Ticket médio {DadosLocais.FormatarMoeda(ticketMes)}\n" +
              $"Pix: {DadosLocais.FormatarMoeda(pix)} · Cartão: {DadosLocais.FormatarMoeda(cartao)}\n" +
              $"Dinheiro: {DadosLocais.FormatarMoeda(dinheiro)} · A prazo: {DadosLocais.FormatarMoeda(prazo)}";

        _lblHojeValor.Text = ocultar ? "R$ •••••" : DadosLocais.FormatarMoeda(totalHoje);
        var ticketHoje = vendasHoje.Count > 0 ? totalHoje / vendasHoje.Count : 0m;
        _lblHojeDetalhes.Text = ocultar
            ? $"{vendasHoje.Count} vendas hoje · valores ocultos"
            : $"{vendasHoje.Count} vendas hoje · Ticket médio {DadosLocais.FormatarMoeda(ticketHoje)}";

        _grupoEstoqueCorpo.Children.Clear();
        _grupoPessoasCorpo.Children.Clear();

        foreach (var rel in DadosLocais.Relatorios)
        {
            if (rel.Id is "vendas-do-periodo" or "resumo-do-dia") continue;
            var btn = new Button
            {
                Text = $"{rel.Titulo} (PDF)",
                BackgroundColor = TemaNexus.Painel,
                TextColor = TemaNexus.Texto,
                BorderColor = TemaNexus.BordaCampo,
                BorderWidth = 1,
                CornerRadius = 10,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 42
            };
            var capturado = rel;
            btn.Clicked += async (_, _) => await _aoCompartilharRelatorio(capturado);

            if (rel.Id.Contains("estoque") || rel.Id.Contains("reposicao") || rel.Id.Contains("inventario"))
                _grupoEstoqueCorpo.Add(btn);
            else
                _grupoPessoasCorpo.Add(btn);
        }
    }

    private async Task CompartilharPorChaveAsync(string chave)
    {
        var rel = DadosLocais.Relatorios.FirstOrDefault(r => r.Id == chave);
        if (rel is not null)
            await _aoCompartilharRelatorio(rel);
    }

    private static Border CriarCartaoExpansivel(string rotulo, Label valorPrincipal, View corpoExpansivel, bool abertoInicial)
    {
        corpoExpansivel.IsVisible = abertoInicial;
        var selo = TemaNexus.CriarSelo(abertoInicial ? "Fechar ▴" : "Ver mais ▾", "info");
        // O selo é bolinha + texto dentro de um HorizontalStackLayout; o texto é o Label (antes dava InvalidCastException e o app fechava na abertura).
        var lblSelo = ((Layout)selo.Content!).Children.OfType<Label>().First();

        var cab = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10
        };
        cab.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = rotulo, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                valorPrincipal
            }
        }, 0, 0);
        selo.VerticalOptions = LayoutOptions.Center;
        cab.Add(selo, 1, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            corpoExpansivel.IsVisible = !corpoExpansivel.IsVisible;
            lblSelo.Text = corpoExpansivel.IsVisible ? "Fechar ▴" : "Ver mais ▾";
        };
        cab.GestureRecognizers.Add(tap);

        return new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = 16,
            Content = new VerticalStackLayout { Spacing = 0, Children = { cab, corpoExpansivel } }
        };
    }

    private static Border CriarGrupoExpansivel(string titulo, string subtitulo, View corpoExpansivel)
    {
        corpoExpansivel.IsVisible = false;
        var seta = new Label { Text = "▾", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, VerticalOptions = LayoutOptions.Center };

        var cab = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10
        };
        cab.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = titulo, FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = subtitulo, FontSize = 11.5, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        cab.Add(seta, 1, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            corpoExpansivel.IsVisible = !corpoExpansivel.IsVisible;
            seta.Text = corpoExpansivel.IsVisible ? "▴" : "▾";
        };
        cab.GestureRecognizers.Add(tap);

        return new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = 16,
            Content = new VerticalStackLayout { Spacing = 0, Children = { cab, corpoExpansivel } }
        };
    }
}
