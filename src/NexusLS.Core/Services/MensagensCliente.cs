using System.Text;

namespace NexusLS.Core.Services;

/// <summary>Mensagens prontas para o cliente (aniversário, cobrança e clientes sumidos por WhatsApp). Só monta texto e link: não envia nada.</summary>
public static class MensagensCliente
{
    public const int MaximoCaracteres = 600;

    public const string CobrancaPadrao =
        "Olá, {cliente}! Aqui é da {loja}. Passando para lembrar que há {vencido} em aberto e vencido na sua conta (vencimento em {vencimento}). Qualquer dúvida é só responder aqui. Obrigado!";

    public const string AniversarioPadrao =
        "Olá, {cliente}! A equipe da {loja} deseja um feliz aniversário, com muita saúde e sucesso! Sempre que quiser passar por aqui, será muito bem-vindo(a).";

    public const string SumidoPadrao =
        "Olá, {cliente}! Aqui é da {loja}. Faz {dias} dias desde a sua última visita por aqui — chegaram novidades na loja e vamos adorar te receber novamente!";

    /// <summary>Textos da aba Mensagens (iguais aos da web aprovada). {nome} = primeiro nome, {divida} = quanto deve, {loja} = nome da loja.</summary>
    public const string CobrancaTela =
        "Oi {nome}, tudo bem? Aqui é da {loja}. Passando para lembrar do valor de {divida} em aberto. Qualquer coisa estamos à disposição!";
    public const string AniversarioTela =
        "Feliz aniversário, {nome}! 🎉 Passa aqui na {loja} esta semana que tem um presente para você.";
    public const string SumidoTela =
        "Oi {nome}, tudo bem? Faz {dias} dias que você não passa na {loja}. Chegou coisa nova, vem conferir!";
    public const string NovidadePadrao =
        "Oi {nome}! Chegou coleção nova na {loja}. Vem conferir!";

    public static readonly string[] Campos = { "{cliente}", "{loja}", "{valor}", "{vencido}", "{vencimento}" };
    public static readonly string[] CamposAniversario = { "{cliente}", "{loja}", "{idade}" };
    public static readonly string[] CamposSumido = { "{cliente}", "{loja}", "{dias}" };

    private static string PrimeiroNome(string? cliente) =>
        (cliente ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";

    /// <summary>Troca os campos do modelo pelos dados. Modelo vazio usa o padrão. {cliente} vira só o primeiro nome.</summary>
    public static string Montar(string? modelo, string cliente, string loja, long devidoCentavos, long vencidoCentavos, DateTime? vencimento)
    {
        var texto = string.IsNullOrWhiteSpace(modelo) ? CobrancaPadrao : modelo;
        return texto
            .Replace("{cliente}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{nome}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{loja}", loja, StringComparison.OrdinalIgnoreCase)
            .Replace("{divida}", Dinheiro.Formatar(devidoCentavos), StringComparison.OrdinalIgnoreCase)
            .Replace("{valor}", Dinheiro.Formatar(devidoCentavos), StringComparison.OrdinalIgnoreCase)
            .Replace("{vencido}", Dinheiro.Formatar(vencidoCentavos), StringComparison.OrdinalIgnoreCase)
            .Replace("{vencimento}", vencimento is DateTime d ? d.ToString("dd/MM/yyyy") : "", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Monta a mensagem de aniversário trocando {cliente}, {loja} e {idade}.</summary>
    public static string MontarAniversario(string? modelo, string cliente, string loja, int idade)
    {
        var texto = string.IsNullOrWhiteSpace(modelo) ? AniversarioPadrao : modelo;
        return texto
            .Replace("{cliente}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{nome}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{divida}", "", StringComparison.OrdinalIgnoreCase)
            .Replace("{loja}", loja, StringComparison.OrdinalIgnoreCase)
            .Replace("{idade}", idade > 0 ? idade.ToString() : "", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Monta a mensagem para cliente sumido trocando {cliente}, {loja} e {dias}.</summary>
    public static string MontarSumido(string? modelo, string cliente, string loja, int diasSemComprar)
    {
        var texto = string.IsNullOrWhiteSpace(modelo) ? SumidoPadrao : modelo;
        return texto
            .Replace("{cliente}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{nome}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{divida}", "", StringComparison.OrdinalIgnoreCase)
            .Replace("{loja}", loja, StringComparison.OrdinalIgnoreCase)
            .Replace("{dias}", Math.Max(0, diasSemComprar).ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Monta a mensagem de novidades trocando {nome}/{cliente} e {loja}.</summary>
    public static string MontarNovidade(string? modelo, string cliente, string loja)
    {
        var texto = string.IsNullOrWhiteSpace(modelo) ? NovidadePadrao : modelo;
        return texto
            .Replace("{cliente}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{nome}", PrimeiroNome(cliente), StringComparison.OrdinalIgnoreCase)
            .Replace("{divida}", "", StringComparison.OrdinalIgnoreCase)
            .Replace("{loja}", loja, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Link do WhatsApp com a mensagem pronta (o cliente do WhatsApp só abre; quem envia é você). Nulo se o telefone não serve.</summary>
    public static string? LinkWhatsApp(string? telefone, string mensagem)
    {
        var digitos = new string((telefone ?? "").Where(char.IsDigit).ToArray()).TrimStart('0');
        if (digitos.Length is 10 or 11) digitos = "55" + digitos;
        if (!(digitos.Length is 12 or 13 && digitos.StartsWith("55"))) return null;
        return $"https://wa.me/{digitos}?text={Uri.EscapeDataString(mensagem)}";
    }
}
