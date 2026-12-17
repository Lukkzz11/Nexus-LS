using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Pages;

/// <summary>
/// Escanear documento: abre o scanner, mostra o que foi lido e envia para o Nexus do computador.
/// Passo a passo: 1) Escanear  2) conferir título/tipo  3) Enviar.
/// </summary>
public sealed class EscanearDocumentoPage : ContentPage
{
    private static readonly string[] Tipos = ["Documento", "Nota fiscal", "Comprovante", "Contrato", "Outro"];

    private DocumentoEscaneado? _doc;

    private readonly Entry _titulo;
    private readonly Picker _tipo;
    private readonly Entry _observacao;
    private readonly Button _btnEscanear;
    private readonly Button _btnEnviar;
    private readonly Label _lblResumo;
    private readonly Label _lblTexto;
    private readonly Label _lblStatus;
    private readonly Label _lblDestino;
    private readonly HorizontalStackLayout _miniaturas;
    private readonly ActivityIndicator _carregando;
    private readonly VerticalStackLayout _areaDoc;

    public EscanearDocumentoPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;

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
                new Label { Text = "Escanear documento", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = "Aponte a câmera para a folha. O texto é lido e o documento vai para o computador da loja.", FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        topo.Add(btnFechar, 1, 0);

        _btnEscanear = new Button
        {
            Text = "Escanear com a câmera",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 52
        };
        _btnEscanear.Clicked += async (_, _) => await EscanearAsync();

        _carregando = new ActivityIndicator { IsRunning = false, IsVisible = false, Color = TemaNexus.Prim, HeightRequest = 28 };
        _lblStatus = new Label { FontSize = 12.5, TextColor = TemaNexus.Suave, HorizontalTextAlignment = TextAlignment.Center, IsVisible = false };

        _lblResumo = new Label { FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _miniaturas = new HorizontalStackLayout { Spacing = 8 };
        _lblTexto = new Label { FontSize = 12, TextColor = TemaNexus.Suave, LineHeight = 1.3, MaxLines = 6, LineBreakMode = LineBreakMode.TailTruncation };

        _titulo = Campo("Nome do documento (ex.: Nota do fornecedor)");
        _tipo = new Picker { Title = "Tipo", ItemsSource = Tipos, SelectedIndex = 0, TextColor = TemaNexus.Texto, TitleColor = TemaNexus.Leve };
        _observacao = Campo("Observação (opcional)");

        _lblDestino = new Label { FontSize = 11.5, TextColor = TemaNexus.Leve };
        var btnTrocarDestino = new Button
        {
            Text = "Trocar computador / PIN",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Prim,
            FontSize = 12,
            HeightRequest = 34,
            Padding = 0
        };
        btnTrocarDestino.Clicked += async (_, _) => await TrocarDestinoAsync();

        _btnEnviar = new Button
        {
            Text = "Enviar para o computador",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 52
        };
        _btnEnviar.Clicked += async (_, _) => await EnviarAsync();

        _areaDoc = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 10,
            Children =
            {
                new Border
                {
                    BackgroundColor = TemaNexus.Painel,
                    Stroke = TemaNexus.Borda,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    Padding = 14,
                    Content = new VerticalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            _lblResumo,
                            new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = _miniaturas },
                            new Label { Text = "TEXTO LIDO", FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, Margin = new Thickness(0, 4, 0, 0) },
                            _lblTexto
                        }
                    }
                },
                _titulo,
                _tipo,
                _observacao,
                _btnEnviar,
                _lblDestino,
                btnTrocarDestino
            }
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Padding = new Thickness(0, 0, 0, 28),
                Children =
                {
                    topo,
                    new VerticalStackLayout
                    {
                        Padding = new Thickness(16, 0),
                        Spacing = 12,
                        Children = { _btnEscanear, _carregando, _lblStatus, _areaDoc }
                    }
                }
            }
        };

        AtualizarDestino();
    }

    private static Entry Campo(string dica) => new()
    {
        Placeholder = dica,
        BackgroundColor = Colors.Transparent,
        TextColor = TemaNexus.Texto,
        PlaceholderColor = TemaNexus.Leve,
        FontSize = 14
    };

    private void AtualizarDestino() =>
        _lblDestino.Text = EnviadorDeDocumento.Endereco is { } e
            ? "Vai para: " + e.Replace("http://", "").TrimEnd('/')
            : "Falta informar o computador da loja (toque em \"Trocar computador / PIN\").";

    private void Ocupado(string? mensagem)
    {
        _carregando.IsRunning = _carregando.IsVisible = mensagem is not null;
        _lblStatus.IsVisible = mensagem is not null;
        _lblStatus.TextColor = TemaNexus.Suave;
        _lblStatus.Text = mensagem;
        _btnEscanear.IsEnabled = _btnEnviar.IsEnabled = mensagem is null;
    }

    private void Aviso(string mensagem, bool erro)
    {
        _lblStatus.IsVisible = true;
        _lblStatus.TextColor = erro ? TemaNexus.Aviso : TemaNexus.Ok;
        _lblStatus.Text = mensagem;
    }

    private async Task EscanearAsync()
    {
        Ocupado("Abrindo o scanner...");
        try
        {
            // O scanner tem a própria tela; ao voltar, lemos o texto de cada folha (alguns segundos).
            var resultado = await EscanerDeDocumento.EscanearAsync();
            if (resultado is null)
            {
                Ocupado(null);
                return;
            }

            _doc = resultado;
            Mostrar(resultado);
            Ocupado(null);
        }
        catch (InvalidOperationException erro)
        {
            Ocupado(null);
            Aviso(erro.Message, erro: true);
        }
        catch (Exception erro)
        {
            System.Diagnostics.Debug.WriteLine("escanear: " + erro);
            Ocupado(null);
            Aviso("Não consegui escanear agora. Tente de novo.", erro: true);
        }
    }

    private void Mostrar(DocumentoEscaneado doc)
    {
        var palavras = doc.Texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        _lblResumo.Text = $"{doc.Paginas.Count} página(s) escaneada(s)";
        _lblTexto.Text = string.IsNullOrWhiteSpace(doc.Texto)
            ? "Não consegui ler texto nesta folha. O documento será enviado só como imagem em PDF."
            : $"{palavras} palavras lidas.\n\n{doc.Texto}";

        _miniaturas.Children.Clear();
        foreach (var pagina in doc.Paginas.Take(10))
        {
            var bytes = pagina;
            _miniaturas.Children.Add(new Image
            {
                Source = ImageSource.FromStream(() => new MemoryStream(bytes)),
                HeightRequest = 96,
                Aspect = Aspect.AspectFit
            });
        }

        if (string.IsNullOrWhiteSpace(_titulo.Text))
        {
            _titulo.Text = $"Documento {DateTime.Now:dd/MM HH:mm}";
        }

        _areaDoc.IsVisible = true;
        _lblStatus.IsVisible = false;
    }

    private async Task TrocarDestinoAsync()
    {
        var atual = EnviadorDeDocumento.Endereco?.Replace("http://", "").TrimEnd('/') ?? "";
        var resposta = await DisplayPromptAsync("Endereço do computador",
            "Digite o endereço que aparece na janela do Nexus Móvel no computador da loja (exemplo: 192.168.0.4:5123).",
            "Salvar", "Cancelar", "192.168.0.4:5123", 40, Keyboard.Url, atual);
        if (resposta is null) return;

        var endereco = MainPage.NormalizarEndereco(resposta);
        if (endereco is null)
        {
            await DisplayAlertAsync("Endereço inválido", "Confira o endereço e tente de novo.", "OK");
            return;
        }

        EnviadorDeDocumento.SalvarEndereco(endereco);
        EnviadorDeDocumento.EsquecerPin();
        AtualizarDestino();
    }

    private async Task<string?> PedirPinAsync(string? mensagemExtra = null)
    {
        var pin = await DisplayPromptAsync("PIN do computador",
            (mensagemExtra is null ? "" : mensagemExtra + "\n\n") +
            "Digite os 6 números que aparecem na janela do Nexus Móvel no computador da loja.",
            "Entrar", "Cancelar", "000000", 6, Keyboard.Numeric);
        var limpo = (pin ?? "").Trim();
        return limpo.Length == 6 && limpo.All(char.IsDigit) ? limpo : null;
    }

    private async Task EnviarAsync()
    {
        if (_doc is null) return;

        var endereco = EnviadorDeDocumento.Endereco;
        if (endereco is null)
        {
            await TrocarDestinoAsync();
            endereco = EnviadorDeDocumento.Endereco;
            if (endereco is null) return;
        }

        var pin = await EnviadorDeDocumento.PinSalvoAsync() ?? await PedirPinAsync();
        if (pin is null)
        {
            Aviso("Sem o PIN não dá para enviar. Ele aparece na janela do Nexus Móvel no computador.", erro: true);
            return;
        }

        var titulo = (_titulo.Text ?? "").Trim();
        var tipo = _tipo.SelectedItem as string ?? "Documento";
        var observacao = (_observacao.Text ?? "").Trim();

        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            Ocupado("Enviando para o computador...");
            var retorno = await EnviadorDeDocumento.EnviarAsync(endereco, pin, _doc, titulo, tipo, observacao);
            Ocupado(null);

            if (retorno.Resultado == EnviadorDeDocumento.Resultado.Enviado)
            {
                await EnviadorDeDocumento.SalvarPinAsync(pin);
                Aviso("✓ " + retorno.Mensagem, erro: false);
                _doc = null;
                _areaDoc.IsVisible = false;
                _titulo.Text = _observacao.Text = "";
                return;
            }

            if (retorno.Resultado != EnviadorDeDocumento.Resultado.PinErrado)
            {
                Aviso(retorno.Mensagem, erro: true);
                return;
            }

            EnviadorDeDocumento.EsquecerPin();
            pin = await PedirPinAsync(retorno.Mensagem);
            if (pin is null)
            {
                Aviso("Envio cancelado. O documento continua aqui, é só tocar em Enviar de novo.", erro: true);
                return;
            }
        }
    }
}
