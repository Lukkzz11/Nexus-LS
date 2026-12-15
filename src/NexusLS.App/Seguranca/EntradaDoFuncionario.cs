using System.Diagnostics;
using System.IO;
using NexusLS.Core.Models;

namespace NexusLS.App.Seguranca;

/// <summary>"Ao entrar, abrir": para onde o Nexus leva o funcionário depois do PIN (8.23).</summary>
public static class EntradaDoFuncionario
{
    /// <summary>Procura o aplicativo Nexus Etiquetas ao lado do Nexus LS e nos lugares de sempre.</summary>
    public static string? CaminhoDoEtiquetas()
    {
        foreach (var c in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "NexusBarTender.exe"),
            Path.Combine(AppContext.BaseDirectory, "..", "NexusBarTender.exe"),
            @"C:\Nexus\NexusBarTender.exe", @"C:\NexusLS\NexusBarTender.exe",
        })
            if (File.Exists(c)) return Path.GetFullPath(c);
        return null;
    }

    /// <summary>Quem só abre o Nexus Etiquetas (e o aplicativo existe) vai direto para ele, sem a janela principal.</summary>
    public static bool AbrirEtiquetasDireto(Funcionario f)
    {
        if (f.EntradaPadrao != "etiquetas" || !f.Pode(Permissao.Estoque)) return false;
        var caminho = CaminhoDoEtiquetas();
        if (caminho is null) return false;
        try { Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(caminho)! }); return true; }
        catch { return false; }
    }
}
