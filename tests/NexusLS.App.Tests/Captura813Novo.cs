using System.IO;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.Views;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Capturas da 8.13 (Gestão: login e menu verde, recolher) e da 8.11 (faixa Simulação). Só desenham com NEXUSLS_PRINTS.</summary>
public sealed class Captura813Novo
{
    private static string? Saida()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Janela(string arquivo, bool recolher)
    {
        Capturador.Rodar(() =>
        {
            var janela = new GestaoWindow(new GestaoJanelaTests.GestaoFalsa()) { WindowState = WindowState.Normal, Width = 1100, Height = 700, ShowInTaskbar = false, ShowActivated = false, Left = -20000, Top = 0 };
            janela.Show();
            if (recolher)
            {
                var botao = (Button)janela.FindName("BotaoRecolher");
                botao.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            janela.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            janela.UpdateLayout();
            var alvo = (FrameworkElement)janela.Content;
            var img = new System.Windows.Media.Imaging.RenderTargetBitmap((int)alvo.ActualWidth, (int)alvo.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            img.Render(alvo);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
            using var f = File.Create(arquivo);
            png.Save(f);
            janela.Close();
        });
    }

    [Fact]
    public void Gera_gestao_813()
    {
        var saida = Saida();
        if (saida is null) return;

        void Tudo(string tema)
        {
            Janela(Path.Combine(saida, $"gestao-813-menu-{tema}.png"), recolher: false);
            Janela(Path.Combine(saida, $"gestao-813-menu-recolhido-{tema}.png"), recolher: true);

        }
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeDesempenho.Aplicar(NexusLS.Core.Services.ModoDesempenho.Leve)); // sem animação, para ver o estado final
        Tudo("claro");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Tudo("escuro"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
        Capturador.Rodar(() =>
        {
            var faixa = new FaixaSimulacao();
            var tam = new Size(1000, 40);
            faixa.Measure(tam);
            faixa.Arrange(new Rect(tam));
            faixa.UpdateLayout();
            var img = new System.Windows.Media.Imaging.RenderTargetBitmap(1000, 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            img.Render(faixa);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
            using var f = File.Create(Path.Combine(saida, "simulacao-faixa.png"));
            png.Save(f);
        });
    }
}

/// <summary>Capturas do menu lateral com a marca editável (8.12). Usa uma pasta de dados temporária: nunca toca nos dados da loja.</summary>
public sealed class Captura812Novo
{
    [Fact]
    public void Gera_menu_812()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var raiz = Path.Combine(Path.GetTempPath(), "NexusLS-cap812-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);
        NexusLS.Core.Data.PastasDoUsuario.RaizSubstituta = raiz;
        try
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeDesempenho.Aplicar(NexusLS.Core.Services.ModoDesempenho.Leve));
            void Menu(string arquivo)
            {
                Capturador.Desenhar(() =>
                {
                    using (var db = new NexusLS.Core.Data.PdvDbContext(NexusLS.App.App.OpcoesBanco)) db.Database.Migrate();
                    var vm = new NexusLS.App.ViewModels.MainViewModel(NexusLS.App.App.Servicos);
                    return new MenuLateral { DataContext = vm, HorizontalAlignment = HorizontalAlignment.Left };
                }, Path.Combine(saida, arquivo), 300, 760);
            }
            Menu("menu-812-claro.png");
            Capturador.Rodar(() => { var p = NexusLS.App.App.Servicos.Preferencias.Carregar(); p.MarcaNome = "Life Surf"; p.MarcaSubtitulo = "Loja Centro"; NexusLS.App.App.Servicos.Preferencias.Salvar(p); });
            Menu("menu-812-marca-editada.png");
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
            try { Menu("menu-812-escuro.png"); }
            finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
        }
        finally { NexusLS.Core.Data.PastasDoUsuario.RaizSubstituta = null; }
    }
}
