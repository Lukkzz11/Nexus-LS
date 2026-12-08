using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace NexusLS.Core.Atualizacao;

/// <summary>
/// Depois de atualizar (seção 7, passo 11 do VISUAL_NOVO): confere se o programa instalado é igual ao pacote, refaz os
/// atalhos dos apps do Nexus (Área de Trabalho, Menu Iniciar e barra de tarefas) apontando para o exe e o ícone novos e
/// manda o Windows recarregar os ícones. Assim ninguém fica com o desenho antigo depois de atualizar.
/// Nada aqui cancela uma atualização: o que não der certo vira aviso no resultado.
/// </summary>
public static class ArrumarInstalacao
{
    /// <summary>Os apps do Nexus: exe (relativo à pasta de instalação), nome do atalho e argumentos.</summary>
    public static readonly IReadOnlyList<(string Exe, string Nome, string Argumentos)> Programas = new[]
    {
        ("NexusLS.exe", "Nexus LS", ""),
        ("NexusLS.exe", "Nexus Gestão", "--gestao"),
        ("NexusBarTender.exe", "Nexus Etiquetas", ""),
        ("NexusLojaOnline.exe", "Nexus Catálogo", ""),
        ("atualizador.exe", "Nexus Atualizador", ""),
        (@"Alinhavo\alinhavo.exe", "Alinhavo", ""),
    };

    /// <summary>Nomes de exe que são do Nexus (para achar atalhos antigos com outro nome, como o do Hub).</summary>
    private static readonly HashSet<string> ExesDoNexus = new(StringComparer.OrdinalIgnoreCase)
    { "NexusLS.exe", "NexusBarTender.exe", "NexusLojaOnline.exe", "atualizador.exe", "alinhavo.exe" };

    public enum Conferencia { Igual, Corrigido, NaoDeu }

    /// <summary>
    /// Troca o programa pelo do pacote (<see cref="AtualizadorService.TrocarExecutavel"/>, que apaga o pacote no fim) e
    /// confere se o instalado ficou igual a ele (tamanho e SHA-256). Diferente, copia de novo de uma reserva, até
    /// <paramref name="tentativas"/> vezes, esperando o programa soltar o arquivo. Erro na primeira troca sobe como antes.
    /// </summary>
    public static Conferencia TrocarEConferir(string instalado, string pacote, int tentativas = 3, int esperaMs = 1500)
    {
        if (!File.Exists(pacote))
        {
            AtualizadorService.TrocarExecutavel(instalado, pacote); // mesma mensagem de sempre
            return Conferencia.NaoDeu;
        }
        var tamanho = new FileInfo(pacote).Length;
        var esperado = Hash(pacote);
        var reserva = pacote + ".reserva";
        File.Copy(pacote, reserva, overwrite: true);
        try
        {
            AtualizadorService.TrocarExecutavel(instalado, pacote);
            if (Confere(instalado, tamanho, esperado)) return Conferencia.Igual;
            for (var i = 0; i < tentativas; i++)
            {
                Thread.Sleep(esperaMs);
                try
                {
                    var copia = pacote + ".tentativa";
                    File.Copy(reserva, copia, overwrite: true);
                    AtualizadorService.TrocarExecutavel(instalado, copia);
                }
                catch (Exception) { continue; } // em uso: tenta de novo
                if (Confere(instalado, tamanho, esperado)) return Conferencia.Corrigido;
            }
            return Conferencia.NaoDeu;
        }
        finally
        {
            try { File.Delete(reserva); } catch (Exception) { }
            try { File.Delete(pacote + ".tentativa"); } catch (Exception) { }
        }
    }

    private static bool Confere(string arquivo, long tamanho, string hash) =>
        File.Exists(arquivo) && new FileInfo(arquivo).Length == tamanho && Hash(arquivo) == hash;

    /// <summary>Mesmo tamanho e mesmo SHA-256.</summary>
    public static bool Iguais(string a, string b)
    {
        if (!File.Exists(a) || !File.Exists(b)) return false;
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        return Hash(a) == Hash(b);
    }

    public static string Hash(string arquivo)
    {
        using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(f));
    }

    /// <summary>O que foi feito, para mostrar na tela e no log.</summary>
    public sealed record Resultado(int AtalhosRefeitos, IReadOnlyList<string> Avisos)
    {
        public string Resumo => AtalhosRefeitos == 0 && Avisos.Count == 0
            ? "Nenhum atalho do Nexus encontrado para arrumar."
            : $"{AtalhosRefeitos} atalho(s) arrumado(s)" + (Avisos.Count > 0 ? $"; {Avisos.Count} aviso(s)" : "") + ".";
    }

    /// <summary>
    /// Refaz os atalhos dos apps instalados em <paramref name="pastaInstalacao"/>: no Menu Iniciar (pasta Nexus) sempre;
    /// na Área de Trabalho só os que já existem (quem apagou não ganha de volta); e todo atalho do Nexus achado na Área de
    /// Trabalho, no Menu Iniciar ou fixado na barra de tarefas ganha o ícone do exe novo. No fim, o Windows recarrega os ícones.
    /// </summary>
    public static Resultado RefazerAtalhosERecarregar(string pastaInstalacao) =>
        RefazerAtalhosERecarregar(pastaInstalacao,
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nexus"),
            Path.Combine(Environment.GetEnvironmentVariable("APPDATA") ?? "", // a barra de tarefas é do Windows, não uma pasta de dados do Nexus
                @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"),
            recarregar: true);

    /// <summary>O mesmo, com as pastas escolhidas (os testes usam pastas temporárias e não recarregam o Windows).</summary>
    public static Resultado RefazerAtalhosERecarregar(string pastaInstalacao, string desktop, string menu, string barra, bool recarregar)
    {
        var avisos = new List<string>();
        var tocados = new List<string>();
        if (!OperatingSystem.IsWindows()) return new Resultado(0, avisos);

        dynamic? shell = null;
        try
        {
            var tipo = Type.GetTypeFromProgID("WScript.Shell");
            if (tipo is not null) shell = Activator.CreateInstance(tipo);
        }
        catch (Exception e) { avisos.Add("Não deu para abrir o criador de atalhos do Windows: " + e.Message); }
        if (shell is null) { if (recarregar) Recarregar(tocados); return new Resultado(0, avisos); }

        // 1. Atalhos com o nome de sempre: menu sempre, área de trabalho só se já existe.
        foreach (var (exe, nome, args) in Programas)
        {
            var alvo = Path.Combine(pastaInstalacao, exe);
            if (!File.Exists(alvo)) continue;
            foreach (var (pasta, sempre) in new[] { (menu, true), (desktop, false) })
            {
                var lnk = Path.Combine(pasta, nome + ".lnk");
                if (!sempre && !File.Exists(lnk)) continue;
                try
                {
                    Directory.CreateDirectory(pasta);
                    Salvar(shell, lnk, alvo, args);
                    tocados.Add(lnk);
                }
                catch (Exception e) { avisos.Add($"{nome}: {e.Message}"); }
            }
        }

        // 2. Qualquer outro atalho do Nexus (nome antigo, fixado na barra, Hub): só troca o ícone pelo do exe.
        foreach (var pasta in new[] { desktop, menu, barra })
        {
            if (!Directory.Exists(pasta)) continue;
            foreach (var lnk in Directory.EnumerateFiles(pasta, "*.lnk"))
            {
                if (tocados.Contains(lnk, StringComparer.OrdinalIgnoreCase)) continue;
                try
                {
                    dynamic s = shell.CreateShortcut(lnk);
                    string alvo = s.TargetPath ?? "";
                    if (string.IsNullOrWhiteSpace(alvo) || !ExesDoNexus.Contains(Path.GetFileName(alvo))) continue;
                    // aponta para o exe da pasta instalada quando ele existe lá (atalho velho de outra pasta)
                    var naPasta = Programas.Select(p => Path.Combine(pastaInstalacao, p.Exe))
                        .FirstOrDefault(p => string.Equals(Path.GetFileName(p), Path.GetFileName(alvo), StringComparison.OrdinalIgnoreCase) && File.Exists(p));
                    if (naPasta is not null && !File.Exists(alvo)) alvo = naPasta;
                    if (!File.Exists(alvo)) continue;
                    s.TargetPath = alvo;
                    s.IconLocation = alvo + ",0";
                    s.Save();
                    tocados.Add(lnk);
                }
                catch (Exception e) { avisos.Add($"{Path.GetFileName(lnk)}: {e.Message}"); }
            }
        }

        if (recarregar) Recarregar(tocados);
        return new Resultado(tocados.Count, avisos);
    }

    private static void Salvar(dynamic shell, string lnk, string alvo, string args)
    {
        dynamic s = shell.CreateShortcut(lnk);
        s.TargetPath = alvo;
        s.Arguments = args;
        s.WorkingDirectory = Path.GetDirectoryName(alvo);
        s.IconLocation = alvo + ",0";
        s.Save();
    }

    // ===================== Windows: recarregar os ícones =====================

    private const int SHCNE_UPDATEITEM = 0x00002000, SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000, SHCNF_PATHW = 0x0005, SHCNF_FLUSH = 0x1000;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int evento, uint flags, string? item1, IntPtr item2);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int evento, uint flags, IntPtr item1, IntPtr item2);

    /// <summary>Avisa o Windows de cada atalho mudado e das associações; depois pede para ele refazer o cache de ícones.</summary>
    public static void Recarregar(IEnumerable<string> atalhos)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            foreach (var lnk in atalhos) SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, lnk, IntPtr.Zero);
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST | SHCNF_FLUSH, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception) { /* sem shell (serviço, teste): nada a avisar */ }
        try
        {
            // Refaz o cache de ícones do usuário sem apagar nada nem reiniciar o Explorer.
            var ie4 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ie4uinit.exe");
            if (File.Exists(ie4))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ie4, "-show") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception) { }
    }
}
