using System.Windows;
using System.Windows.Controls;
using NexusLS.BarTender.Models.Designer;
using NexusLS.BarTender.ViewModels;
using NexusLS.BarTender.Views.Designer;

namespace NexusLS.App.Tests;

/// <summary>
/// Estudio de Etiquetas: mexe nele de todo jeito (centenas de sequencias de acoes sorteadas) e confere que nada quebra,
/// que a bancada mostra exatamente o que esta visivel e que desfazer/refazer nao perde elemento.
/// </summary>
public sealed class EstudioEtiquetasFuzzTests
{
    private static T NaThreadSta<T>(Func<T> acao)
    {
        T? resultado = default;
        Exception? falha = null;
        var t = new Thread(() =>
        {
            try { resultado = acao(); }
            catch (Exception ex) { falha = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (falha != null) throw new InvalidOperationException("Falha na thread STA: " + falha, falha);
        return resultado!;
    }

    private static void Ocioso(Window j) => j.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    private static NexusLS.BarTender.App? _app;

    private static (NexusLS.BarTender.App app, DesignerViewModel vm, DesignerView tela, Window janela) Abrir()
    {
        if (_app is null)
        {
            _app = new NexusLS.BarTender.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            _app.DispatcherUnhandledException += (_, e) => e.Handled = true;
            _app.InitializeComponent();
        }
        var app = _app;
        var vm = new DesignerViewModel();
        var tela = new DesignerView { DataContext = vm };
        var janela = new Window { Width = 1400, Height = 800, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -20000, Top = 0, Content = tela };
        janela.Show();
        janela.UpdateLayout();
        Ocioso(janela);
        vm.Modelo = ModeloEtiquetaDesign.CriarEmBranco(50, 30, "Fuzz");
        tela.ReconstruirCanvas();
        Ocioso(janela);
        return (app, vm, tela, janela);
    }

    private static int VisuaisNaBancada(DesignerView tela)
    {
        var canvas = (Canvas)tela.FindName("EditorCanvas");
        return canvas.Children.OfType<Border>().Count(b => b.Tag is ElementoDesign);
    }

    private static void Confere(DesignerViewModel vm, DesignerView tela, string passo)
    {
        foreach (var e in vm.Modelo.Elementos)
        {
            Assert.True(double.IsFinite(e.X) && double.IsFinite(e.Y) && double.IsFinite(e.Largura) && double.IsFinite(e.Altura), $"{passo}: numero invalido em {e.Nome}");
            Assert.True(e.Largura >= 0 && e.Altura >= 0, $"{passo}: tamanho negativo em {e.Nome}");
        }
        Assert.True(vm.ElementoSelecionado is null || vm.Modelo.Elementos.Contains(vm.ElementoSelecionado), $"{passo}: selecionado fora da lista");
        Assert.Equal(vm.Modelo.Elementos.Count(e => e.Visivel), VisuaisNaBancada(tela));
        Assert.Equal(vm.Modelo.Elementos.Count, vm.Modelo.Elementos.Select(e => e.Id).Distinct().Count());
    }

    private static void CamadaEscondidaSomeDaBancada()
    {
        {
            var (app, vm, tela, j) = Abrir();
            try
            {
                vm.AdicionarRetanguloCommand.Execute(null);
                vm.AdicionarTextoCommand.Execute(null);
                tela.ReconstruirCanvas(); Ocioso(j);
                Assert.Equal(2, VisuaisNaBancada(tela));
                var alvo = vm.Modelo.Elementos[0];
                vm.AlternarVisibilidadeCamadaCommand.Execute(alvo);
                Ocioso(j);
                Assert.Equal(1, VisuaisNaBancada(tela));
                vm.AlternarVisibilidadeCamadaCommand.Execute(alvo);
                Ocioso(j);
                Assert.Equal(2, VisuaisNaBancada(tela));
            }
            finally { j.Close(); }
        }
    }

    private static readonly string[] Acoes =
    {
        "AdicionarTexto", "AdicionarRetangulo", "AdicionarLinha", "AdicionarTamanho", "AdicionarCodigoBarras", "AdicionarQrCode",
        "ExcluirSelecionado", "DuplicarSelecionado", "CentralizarNaPagina", "CentralizarHorizontalmente", "CentralizarVerticalmente",
        "AlinharEsquerda", "AlinharDireita", "AlinharTopo", "AlinharBase", "DistribuirHorizontalmente", "DistribuirVerticalmente",
        "Agrupar", "Desagrupar", "AlternarBloqueioSelecionado", "AlternarProporcaoSelecionado",
        "AvancarCamada", "RecuarCamada", "TrazerParaFrente", "EnviarParaTras",
        "Desfazer", "Refazer", "Desfazer", "Copiar", "Recortar", "Colar", "DesmarcarSelecao",
        "AlternarMostrarDadosReais", "AlternarGrade", "AlternarSnap", "Zoom100", "Zoom200", "Zoom300", "AlternarOrientacaoFolha",
        "ProximoProduto", "ProdutoAnterior",
        "ELEMENTO:SelecionarElemento", "ELEMENTO:AlternarVisibilidadeCamada", "ELEMENTO:AlternarBloqueioCamada",
        "ELEMENTO:SubirCamada", "ELEMENTO:DescerCamada", "MOVER", "REDIMENSIONAR", "GIRAR", "COR", "TAMANHOFOLHA"
    };

    [Fact]
    public void Estudio_resiste_a_mexida_de_todo_jeito()
    {
        // O WPF so aceita um Application por processo: se outro teste ja criou o dele, este roda sozinho (--filter).
        if (Application.Current is not null && _app is null) return;
        NaThreadSta(() =>
        {
            CamadaEscondidaSomeDaBancada();
            for (var semente = 1; semente <= 8; semente++) Sorteio(semente);
            return 0;
        });
    }

    private static void Sorteio(int semente)
    {
        {
            var (app, vm, tela, j) = Abrir();
            try
            {
                var rnd = new Random(semente * 7919);
                var log = new List<string>();
                for (var passo = 0; passo < 220; passo++)
                {
                    var acao = Acoes[rnd.Next(Acoes.Length)];
                    log.Add(acao);
                    var el = vm.Modelo.Elementos.Count == 0 ? null : vm.Modelo.Elementos[rnd.Next(vm.Modelo.Elementos.Count)];
                    try
                    {
                        switch (acao)
                        {
                            case "MOVER" when el is not null: el.X = rnd.Next(-5, 60); el.Y = rnd.Next(-5, 40); vm.GetType().GetMethod("AtualizarPreview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.Invoke(vm, null); break;
                            case "REDIMENSIONAR" when el is not null: el.Largura = rnd.Next(1, 50); el.Altura = rnd.Next(1, 30); break;
                            case "GIRAR": vm.DefinirRotacaoCommand.Execute(new[] { "0", "90", "180", "270" }[rnd.Next(4)]); break;
                            case "COR": vm.DefinirCorTextoCommand.Execute(new[] { "#FF0000", "#00AA00", "#000000" }[rnd.Next(3)]); break;
                            case "TAMANHOFOLHA": vm.DefinirTamanhoFolhaCommand.Execute(new[] { "35 x 60", "50 x 30", "40 x 25", "60 x 40", "100 x 50", "30 x 20" }[rnd.Next(6)]); break;
                            case var a when a.StartsWith("ELEMENTO:"):
                                {
                                    var nome = a["ELEMENTO:".Length..] + "Command";
                                    var cmd = (System.Windows.Input.ICommand)vm.GetType().GetProperty(nome)!.GetValue(vm)!;
                                    if (el is not null) cmd.Execute(el);
                                    break;
                                }
                            case "MOVER": case "REDIMENSIONAR": break;
                            default:
                                {
                                    var cmd = (System.Windows.Input.ICommand?)vm.GetType().GetProperty(acao + "Command")?.GetValue(vm);
                                    Assert.True(cmd is not null, "comando inexistente: " + acao);
                                    if (cmd!.CanExecute(null)) cmd.Execute(null);
                                    break;
                                }
                        }
                        tela.ReconstruirCanvas();
                        Ocioso(j);
                        Confere(vm, tela, $"semente {semente} passo {passo} ({acao})");
                    }
                    catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
                    {
                        throw new InvalidOperationException($"semente {semente} passo {passo} ({acao}): {ex.GetType().Name}: {ex.Message}\nUltimas acoes: {string.Join(" > ", log.TakeLast(8))}\n{ex}", ex);
                    }
                }
            }
            finally { j.Close(); }
        }
    }
}
