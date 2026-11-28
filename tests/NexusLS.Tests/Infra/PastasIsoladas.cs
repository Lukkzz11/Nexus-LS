using System.IO;
using System.Runtime.CompilerServices;
using NexusLS.Core.Data;

namespace NexusLS.Tests.Infra;

/// <summary>
/// Roda antes de qualquer teste: banco, configurações, logs e backups vão para uma pasta temporária.
/// Sem isto, um teste que abrisse uma tela chegava aos serviços de verdade e gravava nos dados da loja.
/// A pasta fica no %TEMP% e não é apagada pelos testes; a limpeza do Windows cuida dela.
/// </summary>
internal static class PastasIsoladas
{
    [ModuleInitializer]
    internal static void Isolar()
    {
        var raiz = Path.Combine(Path.GetTempPath(), "NexusLS-testes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);
        PastasDoUsuario.RaizSubstituta = raiz;
    }
}
