using System.Windows;
using System.Windows.Media;

namespace NexusLS.Atualizador;

public enum TipoDialogo
{
    Informacao,
    Sucesso,
    Aviso,
    Erro,
    Confirmacao
}

public partial class JanelaDialogo : Window
{
    public bool Confirmado { get; private set; }

    public JanelaDialogo(string titulo, string mensagem, TipoDialogo tipo = TipoDialogo.Informacao, Window? proprietario = null)
    {
        InitializeComponent();

        if (proprietario != null && proprietario.IsVisible)
        {
            Owner = proprietario;
        }

        TxtTitulo.Text = titulo;
        TxtMensagem.Text = mensagem;
        TxtTituloBarra.Text = $"Nexus — {titulo}";

        ConfigurarEstiloTipo(tipo);
    }

    /// <summary>Pincel do tema atual (claro, escuro ou cores da empresa).</summary>
    private static Brush Token(string chave) => (Brush)Application.Current.FindResource(chave);

    /// <summary>O cartão cresce de 96% e aparece (com as animações do Windows desligadas, entra direto).</summary>
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (!SystemParameters.ClientAreaAnimation) return;
        var curva = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var cresce = new System.Windows.Media.Animation.DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = curva };
        EscalaCartao.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
        EscalaCartao.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
        BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    private void ConfigurarEstiloTipo(TipoDialogo tipo)
    {
        switch (tipo)
        {
            case TipoDialogo.Sucesso:
                BorderIcone.Background = Token("CorSucessoFundo");
                PathIcone.Fill = Token("CorSucesso");
                PathIcone.Data = Geometry.Parse("M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z");
                BtnCancelar.Visibility = Visibility.Collapsed;
                BtnConfirmar.Content = "Concluir";
                BtnConfirmar.Background = Token("CorSucesso");
                BtnConfirmar.BorderBrush = Token("CorSucesso");
                break;

            case TipoDialogo.Aviso:
                BorderIcone.Background = Token("CorAvisoFundo");
                PathIcone.Fill = Token("CorAviso");
                PathIcone.Data = Geometry.Parse("M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z");
                BtnCancelar.Visibility = Visibility.Collapsed;
                BtnConfirmar.Content = "Entendido";
                BtnConfirmar.Background = Token("CorAviso");
                BtnConfirmar.BorderBrush = Token("CorAviso");
                break;

            case TipoDialogo.Erro:
                BorderIcone.Background = Token("CorPerigoFundo");
                PathIcone.Fill = Token("CorPerigo");
                PathIcone.Data = Geometry.Parse("M19 6.41L17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z");
                BtnCancelar.Visibility = Visibility.Collapsed;
                BtnConfirmar.Content = "Fechar";
                BtnConfirmar.Background = Token("CorPerigo");
                BtnConfirmar.BorderBrush = Token("CorPerigo");
                break;

            case TipoDialogo.Confirmacao:
                BorderIcone.Background = Token("CorDestaqueFundo");
                PathIcone.Fill = Token("CorPrimaria");
                PathIcone.Data = Geometry.Parse("M 19.35,10.04 C 18.67,6.59 15.64,4 12,4 C 9.11,4 6.6,5.64 5.35,8.04 C 2.34,8.36 0,10.91 0,14 C 0,17.31 2.69,20 6,20 L 19,20 C 21.76,20 24,17.76 24,15 C 24,12.36 21.95,10.22 19.35,10.04 Z M 17,13 L 12,18 L 7,13 L 10,13 L 10,9 L 14,9 L 14,13 Z");
                BtnCancelar.Visibility = Visibility.Visible;
                BtnCancelar.Content = "Agora Não";
                BtnConfirmar.Content = "Atualizar Agora";
                BtnConfirmar.Background = Token("CorPrimaria");
                BtnConfirmar.BorderBrush = Token("CorPrimaria");
                break;

            default:
                BorderIcone.Background = Token("CorDestaqueFundo");
                PathIcone.Fill = Token("CorPrimaria");
                PathIcone.Data = Geometry.Parse("M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-6h2v6zm0-8h-2V7h2v2z");
                BtnCancelar.Visibility = Visibility.Collapsed;
                BtnConfirmar.Content = "OK";
                BtnConfirmar.Background = Token("CorPrimaria");
                BtnConfirmar.BorderBrush = Token("CorPrimaria");
                break;
        }
    }

    private void BtnFechar_Click(object sender, RoutedEventArgs e)
    {
        Confirmado = false;
        Close();
    }

    private void BtnCancelar_Click(object sender, RoutedEventArgs e)
    {
        Confirmado = false;
        Close();
    }

    private void BtnConfirmar_Click(object sender, RoutedEventArgs e)
    {
        Confirmado = true;
        Close();
    }

    public static void Mostrar(string titulo, string mensagem, TipoDialogo tipo = TipoDialogo.Informacao, Window? proprietario = null)
    {
        var diag = new JanelaDialogo(titulo, mensagem, tipo, proprietario);
        if (tipo == TipoDialogo.Sucesso)
        {
            // Sucesso nunca trava a tela: aparece e some sozinho (clicar em Concluir fecha antes).
            diag.Show();
            var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            relogio.Tick += (_, _) => { relogio.Stop(); if (diag.IsVisible) diag.Close(); };
            relogio.Start();
            return;
        }
        diag.ShowDialog();
    }

    public static bool Confirmar(string titulo, string mensagem, Window? proprietario = null, string textoConfirmar = "Atualizar Agora", string textoCancelar = "Agora Não")
    {
        var diag = new JanelaDialogo(titulo, mensagem, TipoDialogo.Confirmacao, proprietario);
        if (!string.IsNullOrWhiteSpace(textoConfirmar)) diag.BtnConfirmar.Content = textoConfirmar;
        if (!string.IsNullOrWhiteSpace(textoCancelar)) diag.BtnCancelar.Content = textoCancelar;
        diag.ShowDialog();
        return diag.Confirmado;
    }
}