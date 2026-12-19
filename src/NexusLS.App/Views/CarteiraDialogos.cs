using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>As janelinhas da Carteira (entrada, saída, transferência, novo cartão ou conta, meta, despesa fixa). Cada uma valida e chama o ViewModel.</summary>
internal static class CarteiraDialogos
{
    private static TextBox Caixa(string texto = "") => new() { Text = texto, MinHeight = 34 };

    private static StackPanel Campo(string rotulo, UIElement c)
    {
        var r = new TextBlock { Text = rotulo, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4), Opacity = 0.75 };
        return new StackPanel { Children = { r, c } };
    }

    /// <summary>Abre a janelinha e devolve verdadeiro se confirmou (e <paramref name="validar"/> não achou erro).</summary>
    private static bool Janela(Window? dono, string titulo, string botao, double largura, UIElement[] corpo, Func<string?> validar)
    {
        var erro = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        var ok = new Button { Content = botao, IsDefault = true, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0) };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "BotaoPrimario");
        var voltar = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(16, 7, 16, 7) };
        voltar.SetResourceReference(FrameworkElement.StyleProperty, "BotaoSecundario");
        var painel = new StackPanel { Margin = new Thickness(24, 20, 24, 18) };
        painel.Children.Add(new TextBlock { Text = titulo, FontSize = 19, FontWeight = FontWeights.SemiBold });
        foreach (var c in corpo) painel.Children.Add(c);
        painel.Children.Add(erro);
        painel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Children = { voltar, ok } });
        var w = new Window { Title = titulo, Width = largura, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, Owner = dono, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = painel };
        w.SetResourceReference(Window.BackgroundProperty, "CorFundo");
        w.SetResourceReference(Window.ForegroundProperty, "CorTexto");
        ok.Click += (_, _) => { var e = validar(); if (e is null) w.DialogResult = true; else erro.Text = e; };
        return w.ShowDialog() == true;
    }

    private static bool Valor(TextBox t, out long centavos, string nome = "O valor")
    {
        centavos = 0;
        return Dinheiro.TentarConverter(t.Text, out centavos) && centavos > 0;
    }

    private static ComboBox ComboContas(IEnumerable<ContaNaCarteira> contas, int? selecionar = null)
    {
        var c = new ComboBox { MinHeight = 34, DisplayMemberPath = "Nome" };
        foreach (var x in contas) c.Items.Add(x);
        c.SelectedItem = c.Items.OfType<ContaNaCarteira>().FirstOrDefault(x => x.Id == selecionar) ?? c.Items.OfType<ContaNaCarteira>().FirstOrDefault();
        return c;
    }

    public static async Task MovimentoAsync(Window? dono, CarteiraViewModel vm, string tipo)
    {
        var contas = vm.Contas;
        var titulo = tipo switch { "entrada" => "Nova entrada", "saida" => "Nova saída", "retirada" => "Retirada do dono", "salario" => "Pagar salário", _ => "Transferir entre contas" };
        var desc = Caixa(); var valor = Caixa(); var conta = ComboContas(contas); var destino = ComboContas(contas.Skip(1).Concat(contas.Take(1)));
        var func = new ComboBox { MinHeight = 34, DisplayMemberPath = "Nome" };
        var lista = tipo == "salario" ? await vm.FuncionariosAtivosAsync() : new List<Funcionario>();
        foreach (var f in lista) func.Items.Add(f);
        if (func.Items.Count > 0) func.SelectedIndex = 0;
        var corpo = new List<UIElement>();
        if (tipo == "salario") corpo.Add(Campo("Funcionário", func));
        else if (tipo is "entrada" or "saida") corpo.Add(Campo("Descrição", desc));
        corpo.Add(Campo("Valor (R$)", valor));
        corpo.Add(Campo(tipo == "transferir" ? "De" : tipo == "entrada" ? "Entrou em" : "Saiu de", conta));
        if (tipo == "transferir") corpo.Add(Campo("Para", destino));
        long v = 0;
        var ok = Janela(dono, titulo, "Confirmar", 440, corpo.ToArray(), () =>
        {
            if (!Valor(valor, out v)) return "Digite um valor maior que zero. Exemplo: 150,00";
            if (conta.SelectedItem is null) return "Escolha a conta.";
            if (tipo == "transferir" && ((ContaNaCarteira)conta.SelectedItem).Id == ((ContaNaCarteira?)destino.SelectedItem)?.Id) return "Escolha contas diferentes.";
            if (tipo == "salario" && func.SelectedItem is null) return "Escolha o funcionário.";
            return null;
        });
        if (!ok) return;
        var cid = ((ContaNaCarteira)conta.SelectedItem).Id;
        switch (tipo)
        {
            case "entrada": await vm.EntradaAsync(desc.Text, v, cid); break;
            case "saida": await vm.SaidaAsync(desc.Text, v, cid); break;
            case "retirada": await vm.RetiradaAsync(v, cid); break;
            case "salario": await vm.SalarioAsync(((Funcionario)func.SelectedItem).Nome, v, cid); break;
            default: await vm.TransferirAsync(cid, ((ContaNaCarteira)destino.SelectedItem).Id, v); break;
        }
    }

    private static UIElement Cores(out Func<string> cor, out Action<string> definir)
    {
        var escolhida = CarteiraService.Cores[0];
        var painel = new WrapPanel();
        var botoes = new List<Border>();
        foreach (var hex in CarteiraService.Cores)
        {
            var b = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand, BorderThickness = new Thickness(3),
                BorderBrush = Brushes.Transparent, Background = (Brush)new BrushConverter().ConvertFromString(hex)!, Tag = hex };
            b.MouseLeftButtonUp += (_, _) => { escolhida = hex; foreach (var x in botoes) x.BorderBrush = x.Tag as string == hex ? Brushes.DimGray : Brushes.Transparent; };
            botoes.Add(b); painel.Children.Add(b);
        }
        botoes[0].BorderBrush = Brushes.DimGray;
        cor = () => escolhida;
        definir = hex =>
        {
            escolhida = hex;
            var b = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(3), BorderBrush = Brushes.DimGray, Background = (Brush)new BrushConverter().ConvertFromString(hex)!, Tag = hex };
            foreach (var x in botoes) x.BorderBrush = Brushes.Transparent;
            if (painel.Children.Count > CarteiraService.Cores.Length) painel.Children.RemoveAt(painel.Children.Count - 1);
            painel.Children.Add(b);
        };
        return painel;
    }

    public static async Task NovoCartaoOuContaAsync(Window? dono, CarteiraViewModel vm)
    {
        var tipo = new ComboBox { MinHeight = 34 };
        tipo.Items.Add("Conta de banco"); tipo.Items.Add("Cartão de crédito"); tipo.SelectedIndex = 0;
        var nome = Caixa(); var final = Caixa(); var bandeira = new ComboBox { MinHeight = 34 };
        foreach (var b in new[] { "Visa", "Mastercard", "Elo", "American Express", "Hipercard", "Outra" }) bandeira.Items.Add(b);
        bandeira.SelectedIndex = 0;
        var saldo = Caixa(); var numero = Caixa(); var validade = Caixa(); var titular = Caixa(); var limite = Caixa(); var fecha = Caixa("1"); var vence = Caixa("10");
        var seletorCor = Cores(out var cor, out var definirCor);
        var banco = new ComboBox { MinHeight = 34 };
        var bancos = new (string Nome, string Cor)[] { ("Nubank", "#8A05BE"), ("Itaú", "#EC7000"), ("Bradesco", "#CC092F"), ("Santander", "#EC0000"), ("Inter", "#FF7A00"), ("C6 Bank", "#242424"), ("Banco do Brasil", "#0038A8"), ("Caixa", "#005CA9"), ("Mercado Pago", "#009EE3"), ("PicPay", "#11C76F"), ("Outro", "") };
        foreach (var b in bancos) banco.Items.Add(b.Nome);
        banco.SelectedIndex = bancos.Length - 1;
        banco.SelectionChanged += (_, _) =>
        {
            var b = bancos[Math.Max(0, banco.SelectedIndex)];
            if (b.Cor.Length == 0) return;
            nome.Text = b.Nome; definirCor(b.Cor);
        };
        var camposConta = new StackPanel { Children = { Campo("Saldo de hoje (R$)", saldo) } };
        var camposCartao = new StackPanel { Visibility = Visibility.Collapsed, Children = { Campo("Número do cartão (opcional · fica criptografado)", numero), Campo("Validade (MM/AA)", validade), Campo("Nome impresso no cartão", titular), Campo("Bandeira", bandeira), Campo("Limite (R$)", limite), new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(10) }, new ColumnDefinition() } } } };
        var grade = (Grid)camposCartao.Children[2];
        var cf = Campo("Dia que a fatura fecha", fecha); var cv = Campo("Dia do vencimento", vence); Grid.SetColumn(cv, 2);
        grade.Children.Add(cf); grade.Children.Add(cv);
        tipo.SelectionChanged += (_, _) => { var credito = tipo.SelectedIndex == 1; camposCartao.Visibility = credito ? Visibility.Visible : Visibility.Collapsed; camposConta.Visibility = credito ? Visibility.Collapsed : Visibility.Visible; };
        long s = 0, lim = 0; int dF = 1, dV = 10;
        var ok = Janela(dono, "Adicionar cartão ou conta", "Adicionar", 460, new UIElement[]
        {
            Campo("O que é", tipo), Campo("Banco (já coloca a cor certa)", banco), Campo("Nome (ex.: Nubank, Itaú Black)", nome), Campo("Últimos 4 números (opcional)", final), Campo("Cor", seletorCor), camposConta, camposCartao
        }, () =>
        {
            if (string.IsNullOrWhiteSpace(nome.Text)) return "Dê um nome.";
            if (tipo.SelectedIndex == 0) { if (!string.IsNullOrWhiteSpace(saldo.Text) && !Dinheiro.TentarConverter(saldo.Text, out s)) return "O saldo não parece um valor."; }
            else
            {
                if (!string.IsNullOrWhiteSpace(limite.Text) && !Dinheiro.TentarConverter(limite.Text, out lim)) return "O limite não parece um valor.";
                if (!string.IsNullOrWhiteSpace(numero.Text))
                {
                    if (!CarteiraService.NumeroValido(numero.Text)) return "O número do cartão não confere. Confira os dígitos.";
                    if (!System.Text.RegularExpressions.Regex.IsMatch(validade.Text.Trim(), @"^(0[1-9]|1[0-2])/\d{2}$")) return "Validade no formato MM/AA (ex.: 08/29).";
                }
                if (!int.TryParse(fecha.Text, out dF) || !int.TryParse(vence.Text, out dV)) return "Dias de fechamento e vencimento: números de 1 a 28.";
            }
            return null;
        });
        if (!ok) return;
        if (tipo.SelectedIndex == 0) await vm.NovaContaAsync(nome.Text, s, cor(), final.Text);
        else await vm.NovoCartaoAsync(nome.Text, string.IsNullOrWhiteSpace(numero.Text) ? bandeira.SelectedItem as string : null, final.Text, cor(), lim, dF, dV,
            string.IsNullOrWhiteSpace(numero.Text) ? null : new CarteiraService.DadosDoCartao(numero.Text, validade.Text, titular.Text));
        await Task.CompletedTask;
    }

    /// <summary>Mostra o número completo do cartão (só quando o usuário clica). O código de segurança nunca é guardado.</summary>
    public static async Task VerDadosDoCartaoAsync(Window? dono, CarteiraViewModel vm, int cartaoId)
    {
        var d = await vm.RevelarDadosAsync(cartaoId);
        if (d is null) { MessageBox.Show(dono, "Não consegui abrir os dados deste cartão neste computador.", "Cartão", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var formatado = string.Join(" ", Enumerable.Range(0, (d.Numero.Length + 3) / 4).Select(i => d.Numero.Substring(i * 4, Math.Min(4, d.Numero.Length - i * 4))));
        var numero = new TextBox { Text = formatado, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 20, MinHeight = 38, Padding = new Thickness(8, 4, 8, 4) };
        var info = new TextBlock { Text = $"Validade {d.Validade}   ·   {d.Titular}", Margin = new Thickness(0, 8, 0, 0), Opacity = 0.8 };
        var aviso = new TextBlock { Text = "Estes dados ficam criptografados neste computador (só o seu usuário do Windows abre). O código de segurança (CVV) não é guardado.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7, Margin = new Thickness(0, 10, 0, 0) };
        var copiar = new Button { Content = "Copiar número", Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6, 12, 6) };
        copiar.Click += (_, _) => { try { Clipboard.SetText(d.Numero); } catch (System.Runtime.InteropServices.COMException) { } };
        Janela(dono, "Dados do cartão", "Fechar", 440, new UIElement[] { numero, info, copiar, aviso }, () => null);
    }

    public static async Task CompraNoCartaoAsync(Window? dono, CarteiraViewModel vm, int cartaoId)
    {
        var desc = Caixa(); var valor = Caixa(); long v = 0;
        if (Janela(dono, "Compra no cartão", "Lançar", 420, new UIElement[] { Campo("O que foi comprado", desc), Campo("Valor (R$)", valor) }, () => Valor(valor, out v) ? null : "Digite um valor maior que zero."))
            await vm.CompraNoCartaoAsync(cartaoId, desc.Text, v);
    }

    public static async Task PagarFaturaAsync(Window? dono, CarteiraViewModel vm, int cartaoId)
    {
        var conta = ComboContas(vm.Contas);
        if (Janela(dono, "Pagar a fatura", "Pagar", 420, new UIElement[] { Campo("Sai de qual conta?", conta) }, () => conta.SelectedItem is null ? "Escolha a conta." : null))
            await vm.PagarFaturaAsync(cartaoId, ((ContaNaCarteira)conta.SelectedItem).Id);
    }

    public static async Task MetaAsync(Window? dono, CarteiraViewModel vm, string escopo, string titulo)
    {
        var valor = Caixa(); long v = 0;
        if (Janela(dono, titulo, "Salvar", 420, new UIElement[] { Campo("Meta de vendas do mês (R$)", valor) }, () => Dinheiro.TentarConverter(valor.Text, out v) && v >= 0 ? null : "Digite um valor. Exemplo: 15.000,00"))
            await vm.SalvarMetaAsync(escopo, v);
    }

    public static async Task FixaAsync(Window? dono, CarteiraViewModel vm)
    {
        var nome = Caixa(); var valor = Caixa(); var dia = Caixa("5"); var sozinho = new CheckBox { Content = "Lançar sozinho todo mês como conta a pagar", IsChecked = true, Margin = new Thickness(0, 12, 0, 0) };
        long v = 0; int d = 5;
        if (Janela(dono, "Nova despesa fixa", "Salvar", 440, new UIElement[] { Campo("Nome (ex.: Aluguel, Internet)", nome), Campo("Valor por mês (R$)", valor), Campo("Dia do vencimento (1 a 28)", dia), sozinho },
            () => string.IsNullOrWhiteSpace(nome.Text) ? "Dê um nome." : !Dinheiro.TentarConverter(valor.Text, out v) || v <= 0 ? "Digite um valor maior que zero." : !int.TryParse(dia.Text, out d) || d is < 1 or > 28 ? "O dia fica entre 1 e 28." : null))
            await vm.SalvarFixaAsync(null, nome.Text, v, d, sozinho.IsChecked == true);
    }
}
