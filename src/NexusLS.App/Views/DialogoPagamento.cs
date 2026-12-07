using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// Janelinha "Pagar conta" / "Receber conta" igual à web: a conta e o valor em cima, o dia e a forma lado a lado,
/// Voltar e Pagar embaixo. Devolve nulo se o operador voltar.
/// </summary>
public static class DialogoPagamento
{
    public static (DateTime Dia, FormaPagamento Forma)? Pedir(Window? dono, LinhaLancamento conta,
        IReadOnlyList<OpcaoFormaFinanceira> formas, DateTime hoje)
    {
        var receber = conta.Lancamento.Tipo == TipoLancamento.Receita;
        var verbo = receber ? "Receber" : "Pagar";

        TextBlock Rotulo(string t) => new()
        {
            Text = t, FontSize = 12, Margin = new Thickness(0, 0, 0, 5),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("CorTextoSuave")
        };
        var dia = new DatePicker { SelectedDate = hoje.Date, SelectedDateFormat = DatePickerFormat.Short, VerticalContentAlignment = VerticalAlignment.Center };
        var pix = formas.FirstOrDefault(f => f.Forma == FormaPagamento.Pix) ?? formas[0];
        var forma = new ComboBox { ItemsSource = formas, DisplayMemberPath = nameof(OpcaoFormaFinanceira.Nome), SelectedItem = pix };
        System.Windows.Automation.AutomationProperties.SetName(dia, "Dia");
        System.Windows.Automation.AutomationProperties.SetName(forma, "Forma");

        var campos = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        campos.ColumnDefinitions.Add(new ColumnDefinition());
        campos.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        campos.ColumnDefinitions.Add(new ColumnDefinition());
        var colDia = new StackPanel { Children = { Rotulo("Dia"), dia } };
        var colForma = new StackPanel { Children = { Rotulo("Forma"), forma } };
        Grid.SetColumn(colForma, 2);
        campos.Children.Add(colDia);
        campos.Children.Add(colForma);

        var cabecalho = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5 };
        cabecalho.Inlines.Add(new System.Windows.Documents.Run(conta.Descricao) { FontWeight = FontWeights.Bold });
        cabecalho.Inlines.Add(new System.Windows.Documents.Run(" · " + Dinheiro.Formatar(conta.Lancamento.ValorCentavos)));
        cabecalho.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");

        var ok = new Button { Content = verbo, IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "BotaoPrimario");
        var voltar = new Button { Content = "Voltar", IsCancel = true };
        voltar.SetResourceReference(FrameworkElement.StyleProperty, "BotaoSecundario");

        var janela = new Window
        {
            Title = receber ? "Receber conta" : "Pagar conta", Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = dono, ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
                {
                    cabecalho, campos,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), Children = { voltar, ok } }
                }
            }
        };
        janela.SetResourceReference(Window.BackgroundProperty, "CorPainel");
        janela.SetResourceReference(Window.ForegroundProperty, "CorTexto");
        ok.Click += (_, _) =>
        {
            if (dia.SelectedDate is null || forma.SelectedItem is null) return;
            janela.DialogResult = true;
        };
        janela.Loaded += (_, _) => forma.Focus();
        if (janela.ShowDialog() != true) return null;
        return (dia.SelectedDate!.Value, ((OpcaoFormaFinanceira)forma.SelectedItem!).Forma);
    }
}
