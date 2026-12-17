using System.Net;
using System.Net.Http.Headers;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Manda o documento escaneado para o Nexus Móvel do computador da loja, pelo Wi-Fi.
/// O endereço é o mesmo da tela "Nexus Móvel" do app; o PIN de 6 números é pedido uma vez e fica no cofre do aparelho.
/// </summary>
public static class EnviadorDeDocumento
{
    private const string ChaveEndereco = "endereco";
    private const string ChavePin = "documentos.pin";

    public static string? Endereco => Preferences.Default.Get<string?>(ChaveEndereco, null);

    public static void SalvarEndereco(string endereco) => Preferences.Default.Set(ChaveEndereco, endereco);

    public static async Task<string?> PinSalvoAsync()
    {
        try { return await SecureStorage.Default.GetAsync(ChavePin); }
        catch { return null; }
    }

    public static async Task SalvarPinAsync(string pin)
    {
        try { await SecureStorage.Default.SetAsync(ChavePin, pin); }
        catch { /* sem cofre: o PIN só será pedido de novo na próxima vez */ }
    }

    public static void EsquecerPin()
    {
        try { SecureStorage.Default.Remove(ChavePin); }
        catch { }
    }

    public enum Resultado { Enviado, PinErrado, SemConexao, Recusado }

    public sealed record Retorno(Resultado Resultado, string Mensagem);

    public static async Task<Retorno> EnviarAsync(
        string endereco, string pin, DocumentoEscaneado doc, string titulo, string tipo, string observacao, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(titulo), "titulo" },
            { new StringContent(tipo), "tipo" },
            { new StringContent(observacao), "observacao" },
            { new StringContent(doc.Texto), "texto" },
            { new StringContent(DeviceInfo.Current.Name ?? "Celular"), "aparelho" }
        };

        var pdf = new ByteArrayContent(doc.Pdf);
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "pdf", "documento.pdf");

        foreach (var pagina in doc.Paginas)
        {
            var imagem = new ByteArrayContent(pagina);
            imagem.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(imagem, "pagina", "pagina.jpg");
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(endereco), "api/documentos")) { Content = form };
            pedido.Headers.Add("X-Pin", pin);

            using var resposta = await http.SendAsync(pedido, ct);
            if (resposta.IsSuccessStatusCode)
            {
                return new Retorno(Resultado.Enviado, "Documento enviado para o computador da loja.");
            }

            if (resposta.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new Retorno(Resultado.PinErrado, "O PIN não confere. Veja o PIN na janela do Nexus Móvel no computador.");
            }

            if (resposta.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new Retorno(Resultado.Recusado, "Muitas tentativas com PIN errado. Espere um minuto.");
            }

            var corpo = await resposta.Content.ReadAsStringAsync(ct);
            var erro = TentarLerErro(corpo);
            return new Retorno(Resultado.Recusado, erro ?? "O computador não aceitou o documento.");
        }
        catch (Exception erro) when (erro is HttpRequestException or TaskCanceledException or IOException)
        {
            System.Diagnostics.Debug.WriteLine("envio de documento: " + erro.Message);
            return new Retorno(Resultado.SemConexao,
                "Não consegui falar com o computador da loja. Confira se o Nexus Móvel está aberto lá e se o celular está no mesmo Wi-Fi.");
        }
    }

    private static string? TentarLerErro(string corpo)
    {
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(corpo);
            return json.RootElement.TryGetProperty("erro", out var e) ? e.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
