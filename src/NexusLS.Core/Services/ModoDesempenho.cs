namespace NexusLS.Core.Services;

/// <summary>Como o Nexus escolhe entre o visual completo e o leve (computador simples): automático, sempre leve ou completo.</summary>
public enum ModoDesempenho { Automatico, Leve, Completo }

/// <summary>O que foi achado no computador (para a decisão automática e para mostrar na tela).</summary>
public record InfoComputador(int NucleosLogicos, double MemoriaGb, bool VideoComAceleracao);

/// <summary>Regras do modo leve, sem dependência de tela (por isso testáveis). Veja a seção 4 do plano do visual novo.</summary>
public static class RegrasDeDesempenho
{
    /// <summary>Lê o texto guardado nas preferências; qualquer coisa desconhecida vira Automático.</summary>
    public static ModoDesempenho Ler(string? texto) =>
        Enum.TryParse<ModoDesempenho>(texto, ignoreCase: true, out var modo) && Enum.IsDefined(modo) ? modo : ModoDesempenho.Automatico;

    /// <summary>No automático: leve se não há aceleração de vídeo, ou memória abaixo de 6 GB, ou até 2 núcleos.</summary>
    public static bool ComputadorPedeLeve(InfoComputador pc) =>
        !pc.VideoComAceleracao || pc.MemoriaGb < 6 || pc.NucleosLogicos <= 2;

    /// <summary>Decide se o visual fica leve agora.</summary>
    public static bool UsarLeve(ModoDesempenho modo, InfoComputador pc) => modo switch
    {
        ModoDesempenho.Leve => true,
        ModoDesempenho.Completo => false,
        _ => ComputadorPedeLeve(pc)
    };

    /// <summary>"Computador: 4 núcleos, 8 GB, vídeo com aceleração → completo".</summary>
    public static string Descrever(InfoComputador pc) =>
        $"Computador: {pc.NucleosLogicos} núcleos, {TextoBr.Numero(pc.MemoriaGb, "0.#")} GB, vídeo {(pc.VideoComAceleracao ? "com" : "sem")} aceleração → {(ComputadorPedeLeve(pc) ? "leve" : "completo")}";
}
