using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.BarTender.Services;
using NexusLS.Core.Etiquetas;

namespace NexusLS.BarTender.ViewModels;

/// <summary>Uma posição da folha A4 adesiva: já usada (riscada), onde vai imprimir agora, ou livre.</summary>
public sealed record PosicaoDaFolha(int Numero, EstadoDaPosicao Estado)
{
    public bool Riscada => Estado == EstadoDaPosicao.Usada;
    public bool VaiImprimir => Estado == EstadoDaPosicao.Imprime;
}

public enum EstadoDaPosicao { Usada, Imprime, Livre }

// Impressora desligada: o Windows diz que a fila está offline; avisa na tela com "Tentar de novo".
// Folha A4 adesiva: o operador diz em qual posição começar (as anteriores já foram usadas e ficam riscadas).
public partial class PreparacaoImpressaoViewModel
{
    /// <summary>Posição da primeira etiqueta na folha (1 = canto de cima, à esquerda).</summary>
    [ObservableProperty] private int _primeiraPosicao = 1;

    public ObservableCollection<PosicaoDaFolha> PosicoesDaFolha { get; } = new();

    /// <summary>Só a folha A4 tem posição inicial; no rolo a impressão sempre começa na primeira.</summary>
    public bool EhFolha => TipoMidia == TipoMidiaEtiqueta.Folha;

    public int ColunasDaFolha => Math.Max(1, MidiaAtual.Colunas);

    /// <summary>Texto curto sob o desenho: "Começa na posição 7 · usa 10 posições · 1 folha".</summary>
    public string ResumoDaFolha
    {
        get
        {
            var total = Selecao?.Total ?? 0;
            if (total <= 0) return $"Começa na posição {PrimeiraPosicao}.";
            var folhas = (int)Math.Ceiling((PrimeiraPosicao - 1 + total) / (double)EtiquetasPorPagina);
            return $"Começa na posição {PrimeiraPosicao} · {total} etiqueta(s) · {folhas} folha(s)";
        }
    }

    partial void OnPrimeiraPosicaoChanged(int value)
    {
        var limite = EtiquetasPorPagina;
        var certo = Math.Clamp(value, 1, limite);
        if (certo != value) { PrimeiraPosicao = certo; return; }
        AtualizarPosicoesDaFolha();
    }

    [RelayCommand]
    private void EscolherPosicao(PosicaoDaFolha? posicao)
    {
        if (posicao is not null) PrimeiraPosicao = posicao.Numero;
    }

    /// <summary>Refaz o desenho da folha (primeira página): riscadas até a posição escolhida, depois as que vão sair.</summary>
    public void AtualizarPosicoesDaFolha()
    {
        OnPropertyChanged(nameof(EhFolha));
        OnPropertyChanged(nameof(ColunasDaFolha));
        OnPropertyChanged(nameof(ResumoDaFolha));
        if (!EhFolha) { PosicoesDaFolha.Clear(); return; }

        var porFolha = EtiquetasPorPagina;
        var total = Selecao?.Total ?? 0;
        var inicio = Math.Clamp(PrimeiraPosicao, 1, porFolha);
        var novas = new List<PosicaoDaFolha>(porFolha);
        for (var n = 1; n <= porFolha; n++)
        {
            var estado = n < inicio ? EstadoDaPosicao.Usada
                : n < inicio + total ? EstadoDaPosicao.Imprime
                : EstadoDaPosicao.Livre;
            novas.Add(new PosicaoDaFolha(n, estado));
        }
        // Só troca o que mudou, para as posições não piscarem a cada letra digitada.
        for (var i = 0; i < novas.Count; i++)
        {
            if (i < PosicoesDaFolha.Count) { if (PosicoesDaFolha[i] != novas[i]) PosicoesDaFolha[i] = novas[i]; }
            else PosicoesDaFolha.Add(novas[i]);
        }
        while (PosicoesDaFolha.Count > novas.Count) PosicoesDaFolha.RemoveAt(PosicoesDaFolha.Count - 1);
    }
}

public partial class PreparacaoImpressaoViewModel
{
    /// <summary>O Windows diz que a impressora escolhida está desligada ou sem conexão.</summary>
    [ObservableProperty] private bool _impressoraDesligada;

    /// <summary>Troca esta função nos testes para não depender do Windows.</summary>
    public Func<string?, bool> ConsultarImpressora { get; set; } = EstadoDaImpressora.EstaDesligada;

    [RelayCommand]
    public async Task ConferirImpressoraAsync()
    {
        var nome = ImpressoraSelecionada;
        var consulta = ConsultarImpressora;
        var desligada = await Task.Run(() => consulta(nome));
        if (nome == ImpressoraSelecionada) ImpressoraDesligada = desligada;
    }
}
