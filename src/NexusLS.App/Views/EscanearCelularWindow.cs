using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NexusLS.Core.Escaneamento;
using NexusLS.Core.Pdf;

namespace NexusLS.App.Views;

/// <summary>
/// "Escanear com o celular": mostra o QR do endereço na rede local; o celular tira as fotos e envia; esta janela junta tudo num PDF
/// (propriedade <see cref="Pdf"/>) e fecha. Serve para Comprovantes, Carteira e Arquivos do funcionário.
/// </summary>
public sealed class EscanearCelularWindow : Window
{
    private readonly ServidorEscaneamento _servidor;
    private readonly TextBlock _contador = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
    public byte[]? Pdf { get; private set; }

    public EscanearCelularWindow(string titulo, ServidorEscaneamento? servidor = null)
    {
        _servidor = servidor ?? new ServidorEscaneamento(titulo);
        Title = "Escanear com o celular";
        Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "CorFundo");
        SetResourceReference(ForegroundProperty, "CorTexto");

        var erro = _servidor.Iniciar();
        var corpo = new StackPanel { Margin = new Thickness(28, 24, 28, 22) };
        corpo.Children.Add(new TextBlock { Text = "Escanear com o celular", FontSize = 20, FontWeight = FontWeights.SemiBold });
        if (erro is not null)
        {
            corpo.Children.Add(new TextBlock { Text = erro, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        }
        else
        {
            corpo.Children.Add(new TextBlock
            {
                Text = "1. Deixe o celular na mesma Wi-Fi deste computador.\n2. Aponte a câmera para o QR abaixo e abra o link.\n3. Tire uma foto de cada página e toque em \"Enviar para o Nexus\".",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12), Opacity = 0.85
            });
            corpo.Children.Add(new Image { Source = ParearCelularWindow.Gerar(_servidor.Link, 260), Width = 260, Height = 260, HorizontalAlignment = HorizontalAlignment.Center });
            corpo.Children.Add(new TextBox { Text = _servidor.Link, IsReadOnly = true, Margin = new Thickness(0, 10, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Center, FontSize = 12 });
            corpo.Children.Add(new TextBlock { Text = "O link vale por 10 minutos. Se o Windows perguntar sobre o firewall, permita para redes privadas.", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            _contador.Text = "Aguardando as fotos…";
            corpo.Children.Add(_contador);
        }
        var cancelar = new Button { Content = "Cancelar", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(16, 7, 16, 7) };
        cancelar.SetResourceReference(StyleProperty, "BotaoSecundario");
        cancelar.Click += (_, _) => Close();
        corpo.Children.Add(cancelar);
        Content = corpo;

        _servidor.FotosMudaram += n => Dispatcher.BeginInvoke(() => _contador.Text = n == 0 ? "Aguardando as fotos…" : n == 1 ? "1 foto recebida" : $"{n} fotos recebidas");
        _servidor.Concluido += fotos => Dispatcher.BeginInvoke(() => Montar(fotos));
        Closed += (_, _) => _servidor.Dispose();
    }

    private void Montar(IReadOnlyList<byte[]> fotos)
    {
        try
        {
            // cada foto vira só o papel: recorta, endireita e clareia (se não achar o papel, fica a foto como veio)
            Pdf = PdfDocumento.DeFotos(fotos.Select(Escaneamento.RecorteDeDocumento.Recortar).ToList(), _servidor.Titulo);
            DialogResult = true;
        }
        catch (InvalidOperationException ex)
        {
            _contador.Text = ex.Message;
        }
    }
}
