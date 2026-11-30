using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NexusLS.Core.Pagamentos;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// Mostra o QR Code e o Pix copia e cola e espera o gateway confirmar. Consulta o status a cada poucos segundos.
/// Fechar a janela sem pagamento NÃO cancela a cobrança: reabrir a mesma venda reaproveita o mesmo QR Code.
/// </summary>
public sealed class PixCobrancaWindow : Window
{
    private readonly ServicoPix _pix;
    private readonly string _chave;
    private readonly TextBlock _status = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 18, 0, 0) };
    private readonly TextBox _codigo = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 120, FontSize = 14, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Image _qr = new() { Width = 500, Height = 500, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock _contagem = new() { FontSize = 18, Foreground = Brushes.DimGray, HorizontalAlignment = HorizontalAlignment.Center };
    private DateTime? _expira;
    private bool _consultando;

    public bool Aprovado { get; private set; }

    public PixCobrancaWindow(ServicoPix pix, string chaveVenda, long valorCentavos, bool emOutroMonitor = false)
    {
        _pix = pix;
        _chave = chaveVenda;
        Title = "Pix · " + Dinheiro.Formatar(valorCentavos);
        // Janela grande: o cliente precisa ler o QR de longe. Em tela pequena o Viewbox encolhe tudo junto.
        Width = Math.Min(980, SystemParameters.WorkArea.Width * 0.96);
        Height = Math.Min(620, SystemParameters.WorkArea.Height * 0.96);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var copiar = new Button { Content = "Copiar código Pix", Padding = new Thickness(18, 10, 18, 10), FontSize = 16, Margin = new Thickness(0, 14, 10, 0) };
        copiar.Click += (_, _) => { try { Clipboard.SetText(_codigo.Text); _status.Text = "Código copiado. " + _status.Text; } catch { /* área de transferência ocupada */ } };
        var cancelar = new Button { Content = "Fechar sem pagar", Padding = new Thickness(18, 10, 18, 10), FontSize = 16, Margin = new Thickness(0, 14, 0, 0), IsCancel = true };
        cancelar.Click += (_, _) => Close();

        // Esquerda: o QR bem grande. Direita: valor, situação e o copia e cola.
        var esquerda = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        esquerda.Children.Add(_qr);
        _contagem.Margin = new Thickness(0, 8, 0, 0);
        esquerda.Children.Add(_contagem);

        var direita = new StackPanel { Width = 360, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(28, 0, 0, 0) };
        direita.Children.Add(new TextBlock { Text = "Mostre o QR Code ao cliente", FontSize = 22, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        direita.Children.Add(new TextBlock { Text = Dinheiro.Formatar(valorCentavos), FontSize = 52, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 14) });
        direita.Children.Add(new TextBlock { Text = "Pix copia e cola:", FontSize = 15, Margin = new Thickness(0, 0, 0, 4) });
        direita.Children.Add(_codigo);
        direita.Children.Add(_status);
        var botoes = new WrapPanel();
        botoes.Children.Add(copiar);
        botoes.Children.Add(cancelar);
        direita.Children.Add(botoes);

        var painel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24) };
        painel.Children.Add(esquerda);
        painel.Children.Add(direita);
        Content = new Viewbox { Child = painel, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };

        _status.Text = "Gerando a cobrança...";
        Loaded += async (_, _) => await GerarAsync(valorCentavos);
        _relogio.Tick += (_, _) => AtualizarContagem();
        _timer.Tick += async (_, _) => await ConsultarAsync();
        // O aviso do Mercado Pago (webhook) chega em outra thread: reconsulta na hora, sem esperar o próximo ciclo.
        void AoAvisar(CobrancaPix _) => Dispatcher.BeginInvoke(async () => await ConsultarAsync());
        _pix.CobrancaAtualizada += AoAvisar;
        Closed += (_, _) => { _timer.Stop(); _relogio.Stop(); _pix.CobrancaAtualizada -= AoAvisar; };
        if (emOutroMonitor) ContentRendered += (_, _) => TelasPix.MoverParaOutroMonitor(this);
    }

    private async Task GerarAsync(long valorCentavos)
    {
        try
        {
            var cobranca = await _pix.IniciarAsync(_chave, valorCentavos, "Venda Nexus");
            _codigo.Text = cobranca.CopiaECola;
            if (!string.IsNullOrWhiteSpace(cobranca.QrCodeBase64)) _qr.Source = Imagem(cobranca.QrCodeBase64!);
            _expira = cobranca.ExpiraEm;
            Tratar(cobranca.Status);
            if (!Aprovado) { _timer.Start(); _relogio.Start(); AtualizarContagem(); }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "Não foi possível gerar o Pix: " + ex.Message;
        }
    }

    private void AtualizarContagem()
    {
        if (_expira is not DateTime fim) return;
        var resta = fim - DateTime.Now;
        _contagem.Text = resta > TimeSpan.Zero ? $"Expira em {(int)resta.TotalMinutes:00}:{resta.Seconds:00}" : "QR Code expirado";
        if (resta <= TimeSpan.Zero) _contagem.Foreground = Brushes.Firebrick;
    }

    private async Task ConsultarAsync()
    {
        if (_consultando) return;
        _consultando = true;
        try
        {
            var c = await _pix.AtualizarAsync(_chave);
            if (c is not null) Tratar(c.Status);
        }
        finally { _consultando = false; }
    }

    private void Tratar(StatusPix status)
    {
        switch (status)
        {
            case StatusPix.Aprovado:
                _timer.Stop(); _relogio.Stop(); _contagem.Text = "";
                Aprovado = true;
                _status.Foreground = Brushes.SeaGreen;
                _status.Text = "Pagamento confirmado!";
                DialogResult = true;
                break;
            case StatusPix.Expirado:
            case StatusPix.Cancelado:
                _timer.Stop();
                _status.Foreground = Brushes.Firebrick;
                _status.Text = status == StatusPix.Expirado ? "O QR Code expirou. Feche e tente de novo para gerar outro." : "A cobrança foi cancelada. Feche e tente de novo.";
                break;
            default:
                _status.Text = "Aguardando o pagamento... (sem internet a venda continua pendente)";
                break;
        }
    }

    private static ImageSource? Imagem(string base64)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = new MemoryStream(Convert.FromBase64String(base64));
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception) { return null; }   // sem imagem ainda dá para pagar pelo copia e cola
    }
}
