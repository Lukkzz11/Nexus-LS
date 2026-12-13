namespace NexusLS.Android;

/// <summary>
/// Anota em um arquivo do próprio app o que derrubou o Nexus Mobile, para a gente ler na próxima abertura
/// (o celular não precisa estar ligado no computador). Fica só no aparelho.
/// </summary>
public static class RegistroDeFalhas
{
    private static string Arquivo => Path.Combine(global::Android.App.Application.Context.FilesDir!.AbsolutePath, "falhas.log");

    public static void Ligar()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Gravar("Erro não tratado", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Gravar("Tarefa em segundo plano", e.Exception);
        global::Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => Gravar("Erro do Android", e.Exception);
    }

    public static void Gravar(string origem, Exception? erro)
    {
        try
        {
            var texto = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] v{AppInfo.Current.VersionString} {origem}\n{erro}\n\n";
            File.AppendAllText(Arquivo, texto);
        }
        catch { /* anotar a falha nunca pode causar outra falha */ }
    }

    /// <summary>Devolve o que foi anotado desde a última leitura (e limpa o arquivo), ou nulo se não houve falha.</summary>
    public static string? LerELimpar()
    {
        try
        {
            if (!File.Exists(Arquivo)) return null;
            var texto = File.ReadAllText(Arquivo).Trim();
            File.Delete(Arquivo);
            return texto.Length == 0 ? null : texto;
        }
        catch { return null; }
    }
}
