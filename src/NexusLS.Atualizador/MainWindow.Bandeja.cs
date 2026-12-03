using System.ComponentModel;
using System.Windows;
using NexusLS.Core.Diagnostico;
using Forms = System.Windows.Forms;

namespace NexusLS.Atualizador;

/// <summary>
/// Fechar o Hub não encerra: ele fica na bandeja (perto do relógio). Clicar no ícone abre de novo;
/// "Sair do Nexus Hub" no menu do ícone fecha de vez.
/// </summary>
public partial class MainWindow
{
    private Forms.NotifyIcon? _bandeja;
    private bool _saindoDeVez;
    private bool _avisouBandeja;

    private void PrepararBandeja()
    {
        if (_bandeja is not null) return;
        try
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir o Nexus Hub", null, (_, _) => MostrarDaBandeja());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Sair do Nexus Hub", null, (_, _) => SairDeVez());

            _bandeja = new Forms.NotifyIcon
            {
                Text = "Nexus Hub",
                Icon = Environment.ProcessPath is { } exe ? System.Drawing.Icon.ExtractAssociatedIcon(exe) : null,
                ContextMenuStrip = menu,
                Visible = true,
            };
            _bandeja.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) MostrarDaBandeja(); };
            _bandeja.BalloonTipClicked += (_, _) => MostrarDaBandeja();

            Closing += FecharParaABandeja;
            Application.Current.SessionEnding += (_, _) => _saindoDeVez = true; // desligando o PC: fecha de verdade
            Application.Current.Exit += (_, _) => TirarDaBandeja();
        }
        catch (Exception erro)
        {
            // Sem bandeja o Hub só volta a fechar como antes.
            RegistroDeLog.Falha("criar o ícone do Hub na bandeja", erro);
            _bandeja = null;
        }
    }

    private void FecharParaABandeja(object? sender, CancelEventArgs e)
    {
        if (_saindoDeVez || _bandeja is null) return;
        e.Cancel = true;
        Hide();
        if (_avisouBandeja) return;
        _avisouBandeja = true;
        _bandeja.ShowBalloonTip(4000, "O Nexus Hub continua aberto",
            "Ele fica aqui na bandeja. Para fechar de vez, clique no ícone com o botão direito e escolha Sair.",
            Forms.ToolTipIcon.Info);
    }

    /// <summary>Volta com a janela do Hub (da bandeja ou de trás de outras janelas).</summary>
    public void MostrarDaBandeja()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        InstanciaUnica.TrazerParaFrente(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    /// <summary>Fecha o Hub de verdade (menu da bandeja, atualização do próprio Hub).</summary>
    public void SairDeVez()
    {
        _saindoDeVez = true;
        TirarDaBandeja();
        Application.Current.Shutdown();
    }

    private void TirarDaBandeja()
    {
        if (_bandeja is null) return;
        _bandeja.Visible = false; // sem isso o ícone fica "fantasma" até passar o mouse
        _bandeja.Dispose();
        _bandeja = null;
    }
}
