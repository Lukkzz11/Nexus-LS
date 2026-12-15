using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using NexusLS.BarTender.Services;
using NexusLS.BarTender.ViewModels;
using NexusLS.BarTender.Views;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.App.Tests;

/// <summary>
/// Captura as telas do Nexus Etiquetas (visual novo). Só roda com NEXUSLS_CAPTURAS_BARTENDER apontando para uma pasta.
/// Usa pasta de dados temporária: nunca toca nos dados reais da loja.
/// </summary>
public sealed class CapturaCatalogoEtiquetas
{
    [Fact]
    public void Captura_o_catalogo_novo_claro_e_escuro()
    {
        var pasta = Environment.GetEnvironmentVariable("NEXUSLS_CAPTURAS_BARTENDER");
        if (string.IsNullOrWhiteSpace(pasta)) return;
        Directory.CreateDirectory(pasta);

        Exception? falha = null;
        var thread = new Thread(() =>
        {
            var raiz = Path.Combine(Path.GetTempPath(), "nexus_cap_" + Guid.NewGuid().ToString("N"));
            try
            {
                PastasDoUsuario.RaizSubstituta = raiz;
                var app = new NexusLS.BarTender.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (_, e) => e.Handled = true;
                app.InitializeComponent();

                var banco = Path.Combine(raiz, "cap.db");
                Directory.CreateDirectory(raiz);
                var opcoes = new DbContextOptionsBuilder<PdvDbContext>().UseSqlite($"Data Source={banco}").Options;
                using (var db = new PdvDbContext(opcoes))
                {
                    db.Database.EnsureCreated();
                    var nomes = new[] { "Camiseta Onda Classic", "Camiseta Maré Alta", "Bermuda Tactel Surf", "Boné Aba Reta", "Jaqueta Corta Vento" };
                    for (var i = 0; i < nomes.Length; i++)
                        db.Produtos.Add(new Produto
                        {
                            Nome = nomes[i], Referencia = $"REF-{100 + i}", CodigoInterno = $"INT-{i:000000}", Categoria = i == 2 ? "Bermuda" : "Camiseta",
                            Ativo = true, PrecoVendaCentavos = 7990 + i * 1000, PrecoAtacadoCentavos = 4800 + i * 500,
                            CodigoBarras = i % 2 == 0 ? "789000037" + i + "1" : null,
                            Tamanhos = new List<ProdutoTamanho>
                            {
                                new() { Tamanho = "P", Ordem = 1, Estoque = 5 }, new() { Tamanho = "M", Ordem = 2, Estoque = 7 }, new() { Tamanho = "G", Ordem = 3, Estoque = 3 },
                            },
                        });
                    db.SaveChanges();
                }

                var vm = new MainViewModel(new BancoDadosService(banco), new Silencioso(), iniciarAutomaticamente: false);
                var carga = vm.RecarregarDadosAsync();
                for (var i = 0; i < 200 && !carga.IsCompleted; i++) { Esperar(); Thread.Sleep(20); }
                Esperar();
                vm.TelaAtiva = "Catalogo";

                var janela = new NexusLS.BarTender.Views.MainWindow { DataContext = vm, Width = 1360, Height = 860, ShowInTaskbar = false, ShowActivated = false, Left = -20000, Top = 0, WindowState = WindowState.Normal };
                NexusLS.BarTender.Aparencia.GerenciadorDeTema.Aplicar(false);
                janela.Show();
                // a abertura animada cobre a tela por alguns segundos: nas capturas ela sai do caminho
                if (janela.Content is System.Windows.Controls.Grid raizCaptura)
                    foreach (var abertura in raizCaptura.Children.OfType<AberturaEtiquetas>().ToList()) raizCaptura.Children.Remove(abertura);
                vm.ProdutoSelecionado = vm.TodosProdutos.First();
                janela.UpdateLayout();
                Esperar();
                Salvar(janela, Path.Combine(pasta, "30-catalogo-claro.png"), 1360, 860);

                vm.PuxarEstoqueAtualCommand.Execute(null);
                for (var i = 0; i < 50; i++) { Esperar(); Thread.Sleep(20); }
                vm.TelaAtiva = "Fila";
                janela.UpdateLayout();
                Esperar();
                Salvar(janela, Path.Combine(pasta, "32-fila-claro.png"), 1360, 860);
                vm.TelaAtiva = "Configuracoes";
                janela.Height = 1500;
                janela.UpdateLayout();
                Esperar();
                Salvar(janela, Path.Combine(pasta, "33-configuracoes.png"), 1360, 1500);
                janela.Height = 860;
                janela.UpdateLayout();
                vm.TelaAtiva = "Estudio";
                janela.UpdateLayout();
                Esperar();
                Salvar(janela, Path.Combine(pasta, "34-estudio.png"), 1360, 860);
                vm.TelaAtiva = "Catalogo";
                janela.UpdateLayout();

                NexusLS.BarTender.Aparencia.GerenciadorDeTema.Aplicar(true);
                janela.UpdateLayout();
                Esperar();
                Salvar(janela, Path.Combine(pasta, "31-catalogo-escuro.png"), 1360, 860);

                NexusLS.BarTender.Aparencia.GerenciadorDeTema.Aplicar(false);
                janela.Close();
                app.Shutdown();
            }
            catch (Exception ex) { falha = ex; }
            finally { PastasDoUsuario.RaizSubstituta = null; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        Assert.Null(falha);
    }

    private static void Esperar()
    {
        // deixa o WPF terminar o layout e os bindings pendentes
        var quadro = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => quadro.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(quadro);
    }

    private static void Salvar(FrameworkElement elemento, string caminho, int largura, int altura)
    {
        var bitmap = new RenderTargetBitmap(largura, altura, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(elemento);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var arquivo = File.Create(caminho);
        png.Save(arquivo);
    }

    private sealed class Silencioso : IDialogoService
    {
        public bool Confirmar(string mensagem, string titulo = "Confirmação", string textoConfirmar = "Confirmar", string textoCancelar = "Cancelar") => true;
        public void Informar(string mensagem, string titulo = "Informação") { }
        public void Erro(string mensagem, string titulo = "Erro") { }
        public void Sucesso(string mensagem, string titulo = "Sucesso") { }
    }
}
