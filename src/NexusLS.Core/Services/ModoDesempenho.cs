namespace NexusLS.Core.Services;

/// <summary>Como o Nexus escolhe entre o visual completo e o leve (computador simples): automático, sempre leve, muito leve (PC bem fraco) ou completo.</summary>
public enum ModoDesempenho { Automatico, Leve, Completo, MuitoLeve }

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

    /// <summary>No automático: "muito leve" se a memória é de 4 GB ou menos, ou se não há aceleração de vídeo e há até 2 núcleos.</summary>
    public static bool ComputadorPedeMuitoLeve(InfoComputador pc) =>
        pc.MemoriaGb <= 4 || (!pc.VideoComAceleracao && pc.NucleosLogicos <= 2);

    /// <summary>Decide se o visual fica leve agora (o muito leve também é leve).</summary>
    public static bool UsarLeve(ModoDesempenho modo, InfoComputador pc) => modo switch
    {
        ModoDesempenho.Leve or ModoDesempenho.MuitoLeve => true,
        ModoDesempenho.Completo => false,
        _ => ComputadorPedeLeve(pc)
    };

    /// <summary>Decide se o modo "muito leve" (busca mais calma, listas menores) vale agora.</summary>
    public static bool UsarMuitoLeve(ModoDesempenho modo, InfoComputador pc) => modo switch
    {
        ModoDesempenho.MuitoLeve => true,
        ModoDesempenho.Automatico => ComputadorPedeMuitoLeve(pc),
        _ => false
    };

    /// <summary>"Computador: 4 núcleos, 8 GB, vídeo com aceleração → completo".</summary>
    public static string Descrever(InfoComputador pc) =>
        $"Computador: {pc.NucleosLogicos} núcleos, {TextoBr.Numero(pc.MemoriaGb, "0.#")} GB, vídeo {(pc.VideoComAceleracao ? "com" : "sem")} aceleração → {Recomendado(pc)}";

    /// <summary>O nível que o Automático escolhe para este computador: "muito leve", "leve" ou "completo".</summary>
    public static string Recomendado(InfoComputador pc) =>
        ComputadorPedeMuitoLeve(pc) ? "muito leve" : ComputadorPedeLeve(pc) ? "leve" : "completo";
}
