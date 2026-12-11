using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusLS.Core.Services;

namespace NexusLS.Atualizador;

public partial class MainWindow
{
    // ==================== DESEMPENHO DESTE COMPUTADOR ====================
    // O Hub grava só o campo "Desempenho" do preferencias.json (o mesmo arquivo do Nexus LS). O Nexus aberto percebe e aplica na hora.

    private sealed record OpcaoModo(string Texto, ModoDesempenho Modo, string Descricao)
    {
        public override string ToString() => Texto;
    }

    private static readonly OpcaoModo[] OpcoesModo =
    {
        new("Automático (recomendado)", ModoDesempenho.Automatico, "O Nexus olha o computador e escolhe sozinho."),
        new("Completo", ModoDesempenho.Completo, "Todas as animações e efeitos. Para computador bom."),
        new("Leve", ModoDesempenho.Leve, "Sem animações, sombras e efeitos. Para computador simples ou antigo."),
        new("Muito leve", ModoDesempenho.MuitoLeve, "Tudo do leve, mais busca mais calma e listas menores. Para computador bem fraco (4 GB ou menos).")
    };

    private readonly PreferenciasStore _preferencias = new(PreferenciasStore.CaminhoPadrao());
    private ModoDesempenho _desempenhoGravado;

    private static InfoComputador DetectarComputador()
    {
        var memoria = 8.0;
        try
        {
            var m = new MemoriaStatus { Tamanho = (uint)Marshal.SizeOf<MemoriaStatus>() };
            if (GlobalMemoryStatusEx(ref m)) memoria = m.TotalFisica / 1024.0 / 1024.0 / 1024.0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        var video = RenderCapability.Tier >> 16 >= 2;
        return new InfoComputador(Environment.ProcessorCount, Math.Round(memoria, 1), video);
    }

    private void CarregarDesempenho()
    {
        try
        {
            var pc = DetectarComputador();
            TxtDesempenhoPc.Text = $"Achei: {pc.NucleosLogicos} núcleos, {TextoBr.Numero(pc.MemoriaGb, "0.#")} GB de memória, vídeo {(pc.VideoComAceleracao ? "com" : "sem")} aceleração.";
            TxtDesempenhoRecomendacao.Text = $"Para este computador, o Automático escolhe: {RegrasDeDesempenho.Recomendado(pc)}.";
            _desempenhoGravado = RegrasDeDesempenho.Ler(_preferencias.Carregar().Desempenho);
            CmbDesempenho.ItemsSource = OpcoesModo;
            CmbDesempenho.SelectedItem = OpcoesModo.First(o => o.Modo == _desempenhoGravado);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TxtDesempenhoPc.Text = "Não consegui ler as preferências deste computador.";
        }
    }

    /// <summary>Primeira abertura num PC simples: explica que o Nexus vai ficar no muito leve e deixa escolher. Pergunta uma vez só.</summary>
    private void AvisarPcFracoUmaVez()
    {
        try
        {
            if (Environment.GetCommandLineArgs().Any(a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase))) return;
            var prefs = _preferencias.Carregar();
            if (prefs.PcFracoAvisado) return;
            var modo = RegrasDeDesempenho.Ler(prefs.Desempenho);
            var pc = DetectarComputador();
            if (!RegrasDeDesempenho.UsarMuitoLeve(modo, pc)) return;   // PC bom (ou a pessoa já escolheu): nada a avisar

            prefs.PcFracoAvisado = true;
            _preferencias.Salvar(prefs);   // marca antes de perguntar: nunca repete

            var manter = JanelaDialogo.Confirmar("Computador simples",
                $"Este computador é simples ({pc.NucleosLogicos} núcleos, {TextoBr.Numero(pc.MemoriaGb, "0.#")} GB de memória).\n\n" +
                "Para o Nexus ficar rápido, ele vai usar o modo Muito leve: menos efeitos, busca mais calma e listas menores.\n\n" +
                "Você pode mudar isso a qualquer hora em Diagnóstico › Desempenho.",
                this, "Manter Muito leve", "Deixar completo");
            if (!manter)
            {
                _preferencias.SalvarDesempenho(ModoDesempenho.Completo);
                CarregarDesempenho();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private void CmbDesempenho_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbDesempenho.SelectedItem is not OpcaoModo o) return;
        TxtDesempenhoDescricao.Text = o.Descricao;
        TxtDesempenhoSalvo.Text = "";
        BtnSalvarDesempenho.IsEnabled = o.Modo != _desempenhoGravado;
    }

    private void BtnSalvarDesempenho_Click(object sender, RoutedEventArgs e)
    {
        if (CmbDesempenho.SelectedItem is not OpcaoModo o) return;
        try
        {
            _preferencias.SalvarDesempenho(o.Modo);
            _desempenhoGravado = o.Modo;
            BtnSalvarDesempenho.IsEnabled = false;
            TxtDesempenhoSalvo.Text = $"Salvo: {o.Texto}. Se o Nexus estiver aberto, ele muda sozinho.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TxtDesempenhoSalvo.Foreground = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
            TxtDesempenhoSalvo.Text = "Não consegui salvar: " + ex.Message;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoriaStatus
    {
        public uint Tamanho, CargaMemoria;
        public ulong TotalFisica, DisponivelFisica, TotalPaginacao, DisponivelPaginacao, TotalVirtual, DisponivelVirtual, DisponivelVirtualExtendida;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoriaStatus buffer);
}
