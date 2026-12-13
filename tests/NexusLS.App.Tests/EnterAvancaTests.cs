using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Tests;

/// <summary>Enter pula para o próximo campo nos cadastros, sem atrapalhar buscas, caixas de várias linhas e listas abertas.</summary>
public sealed class EnterAvancaTests
{
    private static T Painel<T>(T campo, bool ativo = true) where T : FrameworkElement
    {
        var painel = new StackPanel();
        EnterAvanca.SetAtivo(painel, ativo);
        painel.Children.Add(campo);
        return campo;
    }

    private static bool Avanca(Func<FrameworkElement> criar, Key tecla = Key.Enter, ModifierKeys mod = ModifierKeys.None)
    {
        var resultado = false;
        Capturador.Rodar(() => resultado = EnterAvanca.DeveAvancar(criar(), tecla, mod));
        return resultado;
    }

    [Fact]
    public void Enter_numa_caixa_de_uma_linha_dentro_de_painel_marcado_avanca()
        => Assert.True(Avanca(() => Painel(new TextBox())));

    [Fact]
    public void Fora_de_painel_marcado_o_Enter_continua_como_antes()
        => Assert.False(Avanca(() => Painel(new TextBox(), ativo: false)));

    [Fact]
    public void Outras_teclas_e_Ctrl_Enter_nao_avancam()
    {
        Assert.False(Avanca(() => Painel(new TextBox()), Key.Tab));
        Assert.False(Avanca(() => Painel(new TextBox()), Key.Enter, ModifierKeys.Control));
        Assert.False(Avanca(() => Painel(new TextBox()), Key.Enter, ModifierKeys.Alt));
    }

    [Fact]
    public void Caixa_de_varias_linhas_e_somente_leitura_mantem_o_Enter()
    {
        Assert.False(Avanca(() => Painel(new TextBox { AcceptsReturn = true })));
        Assert.False(Avanca(() => Painel(new TextBox { IsReadOnly = true })));
    }

    [Fact]
    public void Caixa_com_acao_propria_no_Enter_como_busca_nao_avanca()
    {
        Assert.False(Avanca(() =>
        {
            var busca = new TextBox();
            busca.InputBindings.Add(new KeyBinding(ApplicationCommands.Find, Key.Enter, ModifierKeys.None));
            return Painel(busca);
        }));
        Assert.False(Avanca(() =>
        {
            var busca = new TextBox();
            busca.InputBindings.Add(new KeyBinding(ApplicationCommands.Find, Key.Return, ModifierKeys.None));
            return Painel(busca);
        }));
    }

    [Fact]
    public void Lista_fechada_avanca_e_lista_com_enter_proprio_nao()
    {
        // (a lista aberta só existe numa tela já mostrada: o WPF não deixa abrir uma que não foi carregada)
        Assert.True(Avanca(() => Painel(new ComboBox())));
        Assert.False(Avanca(() =>
        {
            var lista = new ComboBox();
            lista.InputBindings.Add(new KeyBinding(ApplicationCommands.Find, Key.Enter, ModifierKeys.None));
            return Painel(lista);
        }));
    }

    [Fact]
    public void O_valor_vale_para_tudo_que_esta_dentro_do_painel_marcado()
    {
        var avanca = false;
        Capturador.Rodar(() =>
        {
            var interno = new StackPanel();
            var caixa = new TextBox();
            interno.Children.Add(caixa);
            var raiz = new Grid();
            EnterAvanca.SetAtivo(raiz, true);
            raiz.Children.Add(interno);
            avanca = EnterAvanca.DeveAvancar(caixa, Key.Enter, ModifierKeys.None);
        });
        Assert.True(avanca);
    }

    [Fact]
    public void Na_tela_de_verdade_o_foco_anda_de_campo_em_campo_e_cai_no_botao()
    {
        string andou = "";
        Capturador.Rodar(() =>
        {
            EnterAvanca.Registrar();
            var nome = new TextBox { Name = "nome" };
            var cpf = new TextBox { Name = "cpf" };        // opcional: vazio, só Enter
            var obs = new TextBox { Name = "obs", AcceptsReturn = true };
            var salvar = new Button { Name = "salvar", Content = "Salvar" };
            var painel = new StackPanel();
            EnterAvanca.SetAtivo(painel, true);
            foreach (var c in new UIElement[] { nome, cpf, obs, salvar }) painel.Children.Add(c);
            var janela = new Window { Content = painel, Width = 300, Height = 300, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000 };
            janela.Show();
            try
            {
                nome.Focus();
                void Enter(UIElement de) => de.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(janela)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                string Onde() => (Keyboard.FocusedElement as FrameworkElement)?.Name ?? "?";
                andou = Onde();
                Enter(nome); andou += ">" + Onde();
                Enter(cpf); andou += ">" + Onde();
                Enter(obs); andou += ">" + Onde(); // várias linhas: o Enter é dela, o foco não sai
            }
            finally { janela.Close(); }
        });
        Assert.Equal("nome>cpf>obs>obs", andou);
    }
}
