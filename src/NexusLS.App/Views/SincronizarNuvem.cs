using System.Windows;
using NexusLS.Core.Diagnostico;

namespace NexusLS.App.Views;

/// <summary>
/// Sincronizar com a nuvem quando a pessoa pede: um clique envia o que é daqui e traz o que mudou lá, com aviso de que está
/// rodando e do resultado (verde se deu certo, vermelho com o motivo se não). O PC não fica vigiando a nuvem sozinho.
/// </summary>
public static class SincronizarNuvem
{
    private static bool _rodando;

    /// <summary>A nuvem está ligada neste PC (para mostrar ou esconder botões e perguntas).</summary>
    public static bool Disponivel
    {
        get { try { return App.Servicos.SincronizadorNuvem.Disponivel; } catch { return false; } }
    }

    /// <summary>Pergunta "Sincronizar com a nuvem?" ao abrir o programa (só se a nuvem estiver ligada).</summary>
    public static async Task PerguntarAoAbrirAsync(Window dono)
    {
        try
        {
            if (!Disponivel) return;
            var resposta = CaixaDeMensagem.Mostrar(dono,
                "Quer trazer da nuvem o que os outros PCs e o celular fizeram e enviar o que foi feito neste PC?",
                "Sincronizar com a nuvem?", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (resposta == MessageBoxResult.Yes) await ExecutarAsync(dono);
        }
        catch (Exception erro) when (erro is not OutOfMemoryException) { RegistroDeLog.Falha("perguntar a sincronização ao abrir", erro); }
    }

    /// <summary>Depois de cadastrar algo (produto novo): manda para a nuvem na hora, sem esperar o próximo envio e sem buscar nada.</summary>
    public static void EnviarAgora()
    {
        if (!Disponivel) return;
        _ = ExecutarAsync(null, receber: false, enviar: true);
    }

    /// <summary>Roda a sincronização e avisa o resultado sem travar a tela.</summary>
    public static async Task ExecutarAsync(Window? janela, bool receber = true, bool enviar = true)
    {
        if (_rodando) { Avisos.Mostrar(TipoAviso.Info, "Já estou sincronizando com a nuvem.", janela); return; }
        _rodando = true;
        try
        {
            Avisos.Mostrar(TipoAviso.Info, "Sincronizando com a nuvem...", janela);
            var r = await App.Servicos.SincronizadorNuvem.SincronizarAsync(receber, enviar);
            Avisos.Mostrar(r.Falhou ? TipoAviso.Erro : TipoAviso.Sucesso, r.Texto, janela);
        }
        catch (Exception erro) when (erro is not OutOfMemoryException)
        {
            RegistroDeLog.Falha("sincronizar com a nuvem", erro);
            Avisos.Mostrar(TipoAviso.Erro, "Não consegui sincronizar: " + NexusLS.Core.Importacao.Erp.SincronizadorNuvem.MotivoReal(erro), janela);
        }
        finally { _rodando = false; }
    }
}
