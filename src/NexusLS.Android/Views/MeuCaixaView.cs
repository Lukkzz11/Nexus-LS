using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela "Meu caixa" exclusiva do Operador de Caixa (nunca exibida para Cliente!).
/// Abrir caixa (troco inicial), acompanhar entradas em dinheiro, Sangria, Suprimento e Fechar caixa
/// com conferência de diferença colorida (verde bateu, âmbar sobra, vermelho falta).
/// </summary>
public sealed class MeuCaixaView : ContentView
{
    private readonly Action _aoNovaVenda;
    private readonly Func<string, string, string, Task<string?>> _prompt;
    private readonly Action<string> _toast;

    private bool _caixaAberto;
    private DateTime? _abertoEm;
    private decimal _trocoInicial;
    private decimal _suprimentos;
    private decimal _sangrias;

    private readonly Label _lblStatus;
    private readonly Label _lblValorGaveta;
    private readonly Label _lblResumo;
    private readonly Button _btnAbrirFechar;
    private readonly Grid _acoesCaixa;
    private readonly Label _lblConferencia;

    public MeuCaixaView(Action aoNovaVenda, Func<string, string, string, Task<string?>> prompt, Action<string> toast)
    {
        _aoNovaVenda = aoNovaVenda;
        _prompt = prompt;
        _toast = toast;

        _lblStatus = new Label { FontSize = 13, FontAttributes = FontAttributes.Bold };
        _lblValorGaveta = new Label { FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblResumo = new Label { FontSize = 12.5, TextColor = TemaNexus.Leve };
        _lblConferencia = new Label { IsVisible = false, FontSize = 13, FontAttributes = FontAttributes.Bold };

        _btnAbrirFechar = new Button
        {
            Text = "Abrir o caixa",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 11,
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48
        };
        _btnAbrirFechar.Clicked += async (_, _) => await AlternarCaixaAsync();

        var btnVender = new Button
        {
            Text = "+ Vender agora",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 11,
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46
        };
        btnVender.Clicked += (_, _) => _aoNovaVenda();

        var btnSangria = CriarBotaoSec("Sangria (−)");
        btnSangria.Clicked += async (_, _) => await RegistrarMovimentoAsync(sangria: true);

        var btnSuprimento = CriarBotaoSec("Suprimento (+)");
        btnSuprimento.Clicked += async (_, _) => await RegistrarMovimentoAsync(sangria: false);

        _acoesCaixa = new Grid
        {
            IsVisible = false,
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        _acoesCaixa.Add(btnSangria, 0, 0);
        _acoesCaixa.Add(btnSuprimento, 1, 0);

        var card = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(18, 18),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    _lblStatus,
                    new Label { Text = "Dinheiro estimado no caixa", FontSize = 12, TextColor = TemaNexus.Leve },
                    _lblValorGaveta,
                    _lblResumo,
                    _lblConferencia,
                    _acoesCaixa,
                    _btnAbrirFechar
                }
            }
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 26),
                Spacing = 14,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = "Meu caixa", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = $"Operador: {SessaoUsuario.Nome} · controle de gaveta", FontSize = 12.5, TextColor = TemaNexus.Leve }
                        }
                    },
                    card,
                    btnVender
                }
            }
        };

        Atualizar();
    }

    private decimal CalcularEsperado()
    {
        var entradasDinheiro = DadosLocais.Vendas
            .Where(v => v.DataHora.Date == DateTime.Today && v.FormaPagamento.Contains("Dinheiro", StringComparison.OrdinalIgnoreCase))
            .Sum(v => v.Total);
        return Math.Max(0m, _trocoInicial + entradasDinheiro + _suprimentos - _sangrias);
    }

    public void Atualizar()
    {
        var esperado = CalcularEsperado();
        _lblValorGaveta.Text = DadosLocais.FormatarMoeda(esperado);

        if (_caixaAberto)
        {
            _lblStatus.Text = $"● Caixa aberto desde {_abertoEm:HH:mm}";
            _lblStatus.TextColor = TemaNexus.Ok;
            _lblResumo.Text = $"Troco inicial: {DadosLocais.FormatarMoeda(_trocoInicial)} · Suprimentos: {DadosLocais.FormatarMoeda(_suprimentos)} · Sangrias: {DadosLocais.FormatarMoeda(_sangrias)}";
            _acoesCaixa.IsVisible = true;
            _btnAbrirFechar.Text = "Fechar e conferir caixa";
            _btnAbrirFechar.BackgroundColor = TemaNexus.Navy;
        }
        else
        {
            _lblStatus.Text = "● Caixa fechado";
            _lblStatus.TextColor = TemaNexus.Aviso;
            _lblResumo.Text = "Informe o troco inicial para abrir o turno do caixa.";
            _acoesCaixa.IsVisible = false;
            _btnAbrirFechar.Text = "Abrir o caixa";
            _btnAbrirFechar.BackgroundColor = TemaNexus.Prim;
        }
    }

    private async Task AlternarCaixaAsync()
    {
        if (!_caixaAberto)
        {
            var txt = await _prompt("Abrir o caixa", "Troco inicial na gaveta (R$):", "200,00");
            if (txt is null) return;
            decimal.TryParse(txt.Replace("R$", "").Trim(), System.Globalization.NumberStyles.Any, DadosLocais.CulturaBr, out _trocoInicial);
            _suprimentos = 0;
            _sangrias = 0;
            _abertoEm = DateTime.Now;
            _caixaAberto = true;
            _lblConferencia.IsVisible = false;
            Atualizar();
            _toast($"Caixa aberto com {DadosLocais.FormatarMoeda(_trocoInicial)}!");
        }
        else
        {
            var esperado = CalcularEsperado();
            var txt = await _prompt("Fechar e conferir caixa", $"Quanto você contou em dinheiro na gaveta? (Esperado: {DadosLocais.FormatarMoeda(esperado)})", esperado.ToString("0.00", DadosLocais.CulturaBr));
            if (txt is null) return;
            decimal.TryParse(txt.Replace("R$", "").Trim(), System.Globalization.NumberStyles.Any, DadosLocais.CulturaBr, out var contado);
            var diff = contado - esperado;

            _lblConferencia.IsVisible = true;
            if (Math.Abs(diff) <= 0.01m)
            {
                _lblConferencia.TextColor = TemaNexus.Ok;
                _lblConferencia.Text = "✓ Caixa conferido: bateu certinho!";
            }
            else if (diff > 0m)
            {
                _lblConferencia.TextColor = TemaNexus.Aviso;
                _lblConferencia.Text = $"▲ Sobra de {DadosLocais.FormatarMoeda(diff)} no fechamento.";
            }
            else
            {
                _lblConferencia.TextColor = TemaNexus.Perigo;
                _lblConferencia.Text = $"▼ Falta de {DadosLocais.FormatarMoeda(Math.Abs(diff))} no fechamento.";
            }

            _caixaAberto = false;
            Atualizar();
            _toast("Caixa fechado e conferido!");
        }
    }

    private async Task RegistrarMovimentoAsync(bool sangria)
    {
        var txt = await _prompt(sangria ? "Registrar sangria" : "Registrar suprimento", "Valor em R$:", "");
        if (string.IsNullOrWhiteSpace(txt)) return;
        if (!decimal.TryParse(txt.Replace("R$", "").Trim(), System.Globalization.NumberStyles.Any, DadosLocais.CulturaBr, out var val) || val <= 0m) return;
        if (sangria) _sangrias += val;
        else _suprimentos += val;
        Atualizar();
        _toast(sangria ? $"Sangria de {DadosLocais.FormatarMoeda(val)} registrada." : $"Suprimento de {DadosLocais.FormatarMoeda(val)} registrado.");
    }

    private static Button CriarBotaoSec(string txt) => new()
    {
        Text = txt,
        BackgroundColor = TemaNexus.Cab,
        TextColor = TemaNexus.Texto,
        BorderColor = TemaNexus.BordaCampo,
        BorderWidth = 1,
        CornerRadius = 9,
        FontSize = 13,
        FontAttributes = FontAttributes.Bold,
        HeightRequest = 40
    };
}
