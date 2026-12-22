using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Impressao;

/// <summary>Como uma impressora está: <paramref name="Problema"/> nulo significa pronta.</summary>
public record SituacaoImpressora(string? Nome, string? Problema, int TrabalhosNaFila);

/// <summary>
/// Imprime o cupom numa impressora do Windows (térmica de bobina ou comum). O texto já vem pronto do
/// MontadorCupom, em colunas fixas; aqui ele só é posto num documento de fonte de largura fixa e enviado
/// à impressora configurada (ou à padrão do Windows), sem abrir caixa de diálogo.
/// </summary>
public class ImpressoraWindows : IImpressoraCupom
{
    public const string ImpressoraPadrao = "(Impressora padrão do Windows)";

    /// <summary>Nomes das impressoras instaladas. Lista vazia se o Windows não conseguir informar.</summary>
    public static IReadOnlyList<string> ListarImpressoras()
    {
        try
        {
            using var servidor = new LocalPrintServer();
            // Inclui as impressoras de rede conectadas a este usuário, não só as instaladas no computador.
            return servidor.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections })
                .Select(f => f.FullName).Distinct().OrderBy(n => n).ToList();
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>O nome real da impressora (resolve o "padrão do Windows") e como ela está agora.</summary>
    public static SituacaoImpressora Consultar(string? nome)
    {
        try
        {
            var fila = LocalizarFila(nome);
            fila.Refresh();
            var problema =
                fila.IsOffline || !NexusLS.Core.Impressao.PortaUsb.Conectada(fila.QueuePort?.Name) ? "está desligada ou desconectada"
                : fila.IsOutOfPaper ? "está sem papel"
                : fila.IsPaperJammed ? "está com papel preso"
                : fila.IsDoorOpened ? "está com a tampa aberta"
                : fila.IsPaused ? "está com a fila pausada"
                : fila.IsInError ? "está com erro (confira cabo, energia e papel)"
                : null;
            return new SituacaoImpressora(fila.FullName, problema, fila.NumberOfJobs);
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("consultar a impressora", ex);
            return new SituacaoImpressora(null, "não foi encontrada neste computador", 0);
        }
    }

    public Task ImprimirAsync(string texto, ConfiguracaoLoja loja) => Enviar(texto, loja, null);

    public Task ImprimirComQrAsync(string texto, ConfiguracaoLoja loja, string conteudoQr) => Enviar(texto, loja, null, conteudoQr);

    public Task ImprimirComCodigoAsync(string texto, ConfiguracaoLoja loja, string codigo) => Enviar(texto, loja, codigo);

    private static Task Enviar(string texto, ConfiguracaoLoja loja, string? codigo, string? qr = null)
    {
        if (loja.NaoImprimeComprovantes) return Task.CompletedTask; // a loja escolheu não imprimir comprovantes
        var dispatcher = Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("A impressão só funciona com o programa aberto.");

        // A impressão do WPF precisa rodar na thread da interface. Prioridade baixa: deixa a tela
        // de sucesso aparecer antes de começar a imprimir.
        return dispatcher.InvokeAsync(() => Imprimir(texto, loja, codigo, qr), DispatcherPriority.Background).Task;
    }

    /// <summary>A fila com este nome; vazio ou "padrão" = a impressora padrão do Windows. Nunca troca de impressora sozinho.</summary>
    public static PrintQueue LocalizarFila(string? nome)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(nome) || nome == ImpressoraPadrao) return LocalPrintServer.GetDefaultPrintQueue();
            using var servidor = new LocalPrintServer();
            return servidor.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections })
                       .FirstOrDefault(f => f.Name == nome || f.FullName == nome)
                   ?? throw new InvalidOperationException($"A impressora \"{nome}\" não foi encontrada. Escolha outra.");
        }
        catch (PrintSystemException)
        {
            throw new InvalidOperationException("Nenhuma impressora disponível. Instale uma ou escolha outra.");
        }
    }

    private static void Imprimir(string texto, ConfiguracaoLoja loja, string? codigo, string? qr = null)
    {
        // Com código de barras, as linhas em branco do corte vão para DEPOIS dele (senão ficaria um vão no meio).
        var linhasDeCorte = 0;
        if (codigo is not null)
        {
            var semSobra = texto.TrimEnd('\n', ' ');
            linhasDeCorte = texto[semSobra.Length..].Count(c => c == '\n');
            texto = semSobra;
        }

        var fila = LocalizarFila(loja.ImpressoraCupom);

        var dialogo = new PrintDialog { PrintQueue = fila };
        var largura = dialogo.PrintableAreaWidth > 0 ? dialogo.PrintableAreaWidth : 300;
        var altura = dialogo.PrintableAreaHeight > 0 ? dialogo.PrintableAreaHeight : 1000;
        const double margem = 6;

        // Consolas tem cada letra com ~0,55 da altura da fonte: escolhe o tamanho para a linha cheia caber na bobina.
        var fonte = Math.Clamp((largura - 2 * margem) / (loja.LarguraCupom * 0.55), 6, 14);
        var disponivel = largura - 2 * margem;

        var blocos = new List<Block>();
        var paragrafo = new Paragraph { Margin = new Thickness(0) };
        foreach (var linha in NexusLS.Core.Services.MontadorCupom.Estilizar(texto, loja))
        {
            // Nome da loja: linha própria, centralizada e com letra maior (sem os espaços de centralização, que
            // no tamanho maior empurrariam o nome para fora da bobina).
            if (linha.Any(s => s.Grande))
            {
                if (paragrafo.Inlines.Count > 0)
                {
                    blocos.Add(paragrafo);
                    paragrafo = new Paragraph { Margin = new Thickness(0) };
                }

                var nome = string.Concat(linha.Select(s => s.Texto)).Trim();
                // Não passa de 1,4x e diminui se o nome for comprido, para nunca sair do papel.
                var escala = linha.First(s => s.Grande).Escala;
                var tamanho = Math.Max(fonte, Math.Min(fonte * escala, disponivel / (Math.Max(1, nome.Length) * 0.55)));
                blocos.Add(new Paragraph(new Run(nome) { FontWeight = FontWeights.Bold, FontSize = tamanho })
                {
                    Margin = new Thickness(0),
                    TextAlignment = TextAlignment.Center
                });
                continue;
            }

            foreach (var s in linha)
                paragrafo.Inlines.Add(new Run(s.Texto)
                {
                    FontWeight = s.Negrito ? FontWeights.Bold : FontWeights.Normal,
                    // As demais linhas mantêm o tamanho para as colunas continuarem alinhadas.
                    FontSize = fonte
                });
            paragrafo.Inlines.Add(new LineBreak());
        }
        if (paragrafo.Inlines.LastOrDefault() is LineBreak) paragrafo.Inlines.Remove(paragrafo.Inlines.Last());
        if (paragrafo.Inlines.Count > 0) blocos.Add(paragrafo);

        var documento = new FlowDocument
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = fonte,
            PagePadding = new Thickness(margem),
            PageWidth = largura,
            ColumnWidth = largura,
            PageHeight = altura
        };
        // Logo no topo, centralizado e em preto e branco puro (a térmica não imprime cinza). Vai pelo driver do Windows,
        // junto com o texto.
        if (loja.CupomMostrarLogo && LogoCupom.ParaImpressao(loja.LogoCupom) is { } logo)
        {
            var largLogo = Math.Min(logo.PixelWidth, (largura - 2 * margem) * 0.7);
            documento.Blocks.Add(new BlockUIContainer(new System.Windows.Controls.Image
            {
                Source = logo,
                Width = largLogo,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            }));
        }
        foreach (var bloco in blocos) documento.Blocks.Add(bloco);

        if (codigo is not null)
        {
            var barras = CodigoDeBarras(codigo);
            // Cada barra fina ocupa um número inteiro de pontos da térmica (203 dpi), senão o leitor não lê.
            const double ponto = 96.0 / 203;
            var pontosPorModulo = Math.Clamp((int)(disponivel / (barras.PixelWidth * ponto)), 1, 3);
            var imagem = new System.Windows.Controls.Image
            {
                Source = barras,
                Width = barras.PixelWidth * pontosPorModulo * ponto,
                Height = MontadorCupom.AlturaDoCodigo(loja),
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            RenderOptions.SetBitmapScalingMode(imagem, BitmapScalingMode.NearestNeighbor);
            documento.Blocks.Add(new BlockUIContainer(imagem));
            var folga = new Thickness(0, 0, 0, Math.Max(24, linhasDeCorte * fonte * 1.2)); // folga para o corte do papel
            // O código de troca da venda leva o aviso ao cliente; a etiqueta de defeito não.
            var aviso = MontadorCupom.AvisoSobBarras(loja, codigo);
            documento.Blocks.Add(new Paragraph(new Run(MontadorCupom.LegendaDoCodigo(loja, codigo)))
            {
                TextAlignment = TextAlignment.Center,
                Margin = aviso is null ? folga : new Thickness(0)
            });
            if (aviso is not null)
            {
                var paragrafoAviso = new Paragraph
                {
                    TextAlignment = TextAlignment.Center,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 6, 0, folga.Bottom)
                };
                var partes = aviso.ReplaceLineEndings("\n").Split('\n');
                for (var i = 0; i < partes.Length; i++)
                {
                    if (i > 0) paragrafoAviso.Inlines.Add(new LineBreak());
                    paragrafoAviso.Inlines.Add(new Run(partes[i]));
                }
                documento.Blocks.Add(paragrafoAviso);
            }
        }

        if (qr is not null)
        {
            // Quadrado de no máximo ~45 mm; a folga embaixo é para o corte do papel.
            var lado = Math.Min(170, disponivel * 0.75);
            var imagem = new System.Windows.Controls.Image
            {
                Source = Views.ParearCelularWindow.Gerar(qr, 290),
                Width = lado,
                Height = lado,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 48)
            };
            RenderOptions.SetBitmapScalingMode(imagem, BitmapScalingMode.NearestNeighbor);
            documento.Blocks.Add(new BlockUIContainer(imagem));
        }

        dialogo.PrintDocument(((IDocumentPaginatorSource)documento).DocumentPaginator, "Cupom Nexus");
    }

    /// <summary>Code 128 em preto e branco: um pixel de largura por módulo, com a margem branca que o leitor exige.</summary>
    public static BitmapSource CodigoDeBarras(string conteudo)
    {
        const int margem = 10, altura = 60;
        var modulos = NexusLS.Core.Etiquetas.Code128.Modulos(conteudo);
        var largura = modulos.Count + 2 * margem;
        var pontos = new byte[largura * altura];
        Array.Fill(pontos, (byte)255);
        for (var y = 0; y < altura; y++)
            for (var x = 0; x < modulos.Count; x++)
                if (modulos[x]) pontos[y * largura + margem + x] = 0;

        var imagem = BitmapSource.Create(largura, altura, 96, 96, PixelFormats.Gray8, null, pontos, largura);
        imagem.Freeze();
        return imagem;
    }
}
