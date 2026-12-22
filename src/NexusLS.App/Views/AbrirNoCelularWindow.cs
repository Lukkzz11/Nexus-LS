using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NexusLS.App.Celular;
using NexusLS.Movel.Celular;

namespace NexusLS.App.Views;

/// <summary>
/// "Abrir no celular" (docs/NEXUS_MOBILE.md seção 24): liga o servidor na rede da loja, mostra o QR (novo a cada 2 minutos,
/// de uso único) e lista os celulares conectados, cada um com "Desconectar". Fechar a janela sem celular conectado desliga tudo.
/// </summary>
public sealed class AbrirNoCelularWindow : Window
{
    private static readonly TimeSpan RenovarQr = TimeSpan.FromSeconds(100);   // o código vale 120 s; troca antes de vencer

    private readonly ServidorCelularNoNexus _servidor;
    private readonly Image _qr = new() { Width = 280, Height = 280, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock _estado = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 340, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _validade = new() { Foreground = (Brush)R("CorTextoSuave"), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };
    private readonly StackPanel _lista = new();
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime _qrGeradoEm = DateTime.MinValue;
    private bool _ligado;

    private static object R(string chave) => Application.Current.FindResource(chave);
    private static Style Estilo(string chave) => (Style)Application.Current.FindResource(chave);

    private static Border Cartao(UIElement conteudo, Thickness? margem = null) =>
        new() { Style = Estilo("Painel"), Child = conteudo, Margin = margem ?? new Thickness(0, 0, 0, 12) };

    private static Button Botao(string texto, string estilo, RoutedEventHandler clique, Thickness? margem = null)
    {
        var b = new Button { Content = texto, Style = Estilo(estilo), Margin = margem ?? new Thickness(0) };
        b.Click += clique;
        return b;
    }

    public AbrirNoCelularWindow(ServidorCelularNoNexus servidor)
    {
        _servidor = servidor;
        Title = "Abrir o Nexus no celular";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 860;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)R("CorFundo");
        Foreground = (Brush)R("CorTexto");

        _estado.Foreground = (Brush)R("CorTextoSuave");
        _validade.Foreground = (Brush)R("CorTextoSuave");

        var firewall = new TextBox
        {
            Text = $"netsh advfirewall firewall add rule name=\"Nexus Celular\" dir=in action=allow protocol=TCP localport={ServidorCelularNoNexus.Porta}",
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 6, 0, 0)
        };

        // Faixa azul clara com a explicação (mesmo tom do item selecionado do Nexus).
        var dica = new Border
        {
            Background = (Brush)R("CorSelecao"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 12),
            Child = new TextBlock
            {
                Text = "Aponte a câmera do celular para o QR. O celular precisa estar no mesmo Wi-Fi do computador. Abre direto, já na sua conta, sem instalar nada.",
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)R("CorMenuAtivoTexto")
            }
        };

        var cartaoQr = Cartao(new StackPanel
        {
            Children =
            {
                new Border { Background = Brushes.White, BorderBrush = (Brush)R("CorBorda"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                             Padding = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Center, Child = _qr },
                _validade,
                Botao("Gerar outro QR", "BotaoSecundario", (_, _) => GerarQr(), new Thickness(0, 8, 0, 0)),
                _estado
            }
        });
        _qr.Margin = new Thickness(0);
        ((Button)((StackPanel)cartaoQr.Child).Children[2]).HorizontalAlignment = HorizontalAlignment.Center;
        _estado.Margin = new Thickness(0, 10, 0, 0);
        _estado.HorizontalAlignment = HorizontalAlignment.Center;

        var cartaoLista = Cartao(new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "Celulares conectados", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) },
                _lista,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0),
                    Children =
                    {
                        Botao("Desconectar todos", "BotaoSecundario", (_, _) => _servidor.Opcoes.Sessoes.EncerrarTodas(), new Thickness(0, 0, 8, 0)),
                        Botao("Desligar e fechar", "BotaoPerigo", async (_, _) => { await _servidor.DesligarAsync(); _ligado = false; Close(); })
                    }
                },
                new TextBlock
                {
                    Text = "O celular desconecta sozinho depois de 15 minutos sem uso, ao tocar em Desconectar nele ou ao fechar o Nexus.",
                    TextWrapping = TextWrapping.Wrap, Foreground = (Brush)R("CorTextoSuave"), FontSize = 12, Margin = new Thickness(0, 12, 0, 0)
                }
            }
        });

        var ajuda = Cartao(new Expander
        {
            Header = "O celular não abre a página?",
            Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Confira se o celular está no mesmo Wi-Fi (rede de convidados costuma isolar os aparelhos). Se o Windows bloquear, libere a porta abrindo o PowerShell como administrador e colando:",
                                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = (Brush)R("CorTextoSuave"), Margin = new Thickness(0, 6, 0, 0) },
                    firewall
                }
            }
        }, new Thickness(0));

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Margin = new Thickness(22),
                Children =
                {
                    new TextBlock { Text = "Abrir o Nexus no celular", Style = Estilo("TituloTela"), Margin = new Thickness(0, 0, 0, 10) },
                    dica, cartaoQr, cartaoLista, ajuda
                }
            }
        };

        _relogio.Tick += (_, _) => AoTicTac();
        _servidor.Opcoes.Sessoes.Mudou += AoMudarSessoes;
        Loaded += async (_, _) => await LigarAsync();
        Closed += AoFechar;
    }

    private async Task LigarAsync()
    {
        _estado.Text = "Ligando…";
        try
        {
            await _servidor.LigarAsync();
            _ligado = true;
            GerarQr();
            AtualizarLista();
            _relogio.Start();
        }
        catch (Exception ex)
        {
            _estado.Foreground = (Brush)R("CorPerigo");
            _estado.Text = "Não consegui ligar o acesso pelo celular: " + ex.Message;
        }
    }

    private void GerarQr()
    {
        if (!_ligado) return;
        var endereco = _servidor.EnderecoDoQr();
        if (endereco is null)
        {
            _qr.Source = null;
            _estado.Foreground = (Brush)R("CorPerigo");
            _estado.Text = "Não achei a rede do computador, ou ninguém está com o usuário aberto no Nexus. Conecte ao Wi-Fi e entre com seu usuário.";
            _qrGeradoEm = DateTime.MinValue;
            return;
        }

        _qr.Source = ParearCelularWindow.Gerar(endereco, 280);
        _qrGeradoEm = DateTime.Now;
        _estado.Foreground = (Brush)R("CorTextoSuave");
        _estado.Text = $"Endereço do computador na rede: {_servidor.EnderecoVisivel()}";
    }

    private void AoTicTac()
    {
        if (_qrGeradoEm != DateTime.MinValue)
        {
            var passou = DateTime.Now - _qrGeradoEm;
            if (passou >= RenovarQr)
                GerarQr();
            else
                _validade.Text = $"Este QR vale por mais {Math.Max(0, (int)(RenovarQr - passou).TotalSeconds)} s e só pode ser usado uma vez.";
        }

        // Atualiza o "último uso" e tira da lista quem passou dos 15 minutos.
        if (DateTime.Now.Second % 10 == 0) AtualizarLista();
    }

    private void AoMudarSessoes() => Dispatcher.BeginInvoke(AtualizarLista);

    private void AtualizarLista()
    {
        _lista.Children.Clear();
        var conectados = _servidor.Conectados();
        if (conectados.Count == 0)
        {
            _lista.Children.Add(new TextBlock { Text = "Nenhum celular conectado.", Foreground = (Brush)R("CorTextoSuave") });
            return;
        }

        foreach (var s in conectados)
        {
            var id = s.Id;
            var uso = DateTime.UtcNow - s.UltimoContato;
            var texto = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = $"{s.Pessoa.Nome} · {s.Aparelho}", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock
                    {
                        Text = $"entrou às {s.Entrou.ToLocalTime():HH:mm} · último uso {(uso.TotalMinutes < 1 ? "agora há pouco" : $"há {(int)uso.TotalMinutes} min")}",
                        Foreground = (Brush)R("CorTextoSuave"), FontSize = 12
                    }
                }
            };
            var botao = Botao("Desconectar", "BotaoSecundario", (_, _) => _servidor.Opcoes.Sessoes.Encerrar(id));
            botao.VerticalAlignment = VerticalAlignment.Center;
            var linha = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(botao, 1);
            linha.Children.Add(texto);
            linha.Children.Add(botao);
            _lista.Children.Add(linha);
        }
    }

    private async void AoFechar(object? sender, EventArgs e)
    {
        _relogio.Stop();
        _servidor.Opcoes.Sessoes.Mudou -= AoMudarSessoes;
        _servidor.Opcoes.Codigos.Limpar();   // QR na tela não vale mais
        // Sem celular conectado não há motivo para deixar o servidor ligado (PC fraco); com celular, ele continua até desconectarem.
        if (_ligado && _servidor.Conectados().Count == 0)
        {
            try { await _servidor.DesligarAsync(); }
            catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("desligar o acesso pelo celular", ex); }
        }
    }
}
