using CommunityToolkit.Mvvm.ComponentModel;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Código que toda tela repete: a mensagem de sucesso/erro e a proteção contra exceções.
/// Herdar desta classe evita copiar e colar esse trecho em cada ViewModel.
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty] private string _mensagem = "";
    [ObservableProperty] private bool _mensagemEhErro;

    /// <summary>A mensagem já foi mostrada como aviso animado no canto: a linha da tela fica escondida.</summary>
    [ObservableProperty] private bool _mensagemNoAviso;

    private bool _mostrandoAviso;

    /// <summary>Verdadeiro só na primeira carga da tela: enquanto isso aparece o esqueleto (Aparencia/Transicoes.cs).</summary>
    [ObservableProperty] private bool _carregandoTela;

    private bool _telaJaCarregou;

    /// <summary>A primeira busca de dados da tela. As próximas (trocar período, atualizar) não mostram esqueleto.</summary>
    protected async Task CarregarTelaAsync(Func<Task> carga)
    {
        if (_telaJaCarregou) { await carga(); return; }
        CarregandoTela = true;
        try { await carga(); }
        finally
        {
            _telaJaCarregou = true;
            CarregandoTela = false;
        }
    }

    partial void OnMensagemChanged(string value)
    {
        // Texto posto direto (orientação fixa da tela) continua aparecendo na linha.
        if (!_mostrandoAviso) MensagemNoAviso = false;
    }

    /// <summary>Roda uma ação e transforma qualquer erro em mensagem na tela, em vez de fechar o programa.</summary>
    protected async Task ExecutarAsync(Func<Task> acao)
    {
        try
        {
            await acao();
        }
        catch (RegraDeNegocioException ex)
        {
            MostrarErro(ex.Message);
        }
        catch (Exception ex)
        {
            MostrarErro("Erro inesperado: " + ex.Message);
        }
    }

    /// <summary>Deu certo: aviso animado no canto, que some sozinho e não trava a tela.</summary>
    protected void MostrarSucesso(string texto) => Avisar(false, texto);

    /// <summary>Deu errado: aviso no canto que fica até a pessoa fechar.</summary>
    protected void MostrarErro(string texto) => Avisar(true, texto);

    private void Avisar(bool erro, string texto)
    {
        _mostrandoAviso = true;
        MensagemEhErro = erro;
        Mensagem = texto;
        MensagemNoAviso = !string.IsNullOrWhiteSpace(texto);
        _mostrandoAviso = false;
        Views.Avisos.Mostrar(erro ? Views.TipoAviso.Erro : Views.TipoAviso.Sucesso, texto);
        // 8.7: se o erro cita um campo da tela, o campo treme e a mensagem desliza para baixo dele.
        if (erro && System.Windows.Application.Current is { } app)
            app.Dispatcher.BeginInvoke(() =>
            {
                var janela = app.Windows.OfType<System.Windows.Window>().FirstOrDefault(w => w.IsActive) ?? app.MainWindow;
                if (janela is not null) Aparencia.Detalhes.MarcarCampoComErro(janela, texto);
            });
    }
}
