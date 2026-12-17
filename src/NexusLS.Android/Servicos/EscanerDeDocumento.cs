using Android.Gms.Tasks;
using Xamarin.Google.MLKit.Vision.Common;
using Google.MLKit.Vision.Documentscanner;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace NexusLS.Android.Servicos;

/// <summary>Folha(s) escaneada(s): o PDF pronto, uma imagem por página e o texto lido.</summary>
public sealed record DocumentoEscaneado(byte[] Pdf, IReadOnlyList<byte[]> Paginas, string Texto);

/// <summary>
/// Escaneia documento com o scanner do Google que já vem no celular (acha as bordas da folha, endireita,
/// tira sombra e deixa legível) e lê o texto de cada página, tudo no aparelho, sem internet.
/// </summary>
public static class EscanerDeDocumento
{
    private const int CodigoDaTela = 4417;
    private const int MaximoDePaginas = 20;

    private static TaskCompletionSource<global::Android.Content.Intent?>? _aguardando;

    /// <summary>A MainActivity repassa aqui o resultado da tela do scanner.</summary>
    public static void AoResultado(int codigo, global::Android.App.Result resultado, global::Android.Content.Intent? dados)
    {
        if (codigo != CodigoDaTela) return;
        var espera = _aguardando;
        _aguardando = null;
        espera?.TrySetResult(resultado == global::Android.App.Result.Ok ? dados : null);
    }

    /// <summary>Abre a tela do scanner. Devolve <c>null</c> se a pessoa saiu sem escanear. Lança <see cref="InvalidOperationException"/> com texto simples se não der.</summary>
    public static async Task<DocumentoEscaneado?> EscanearAsync()
    {
        var atividade = Platform.CurrentActivity ?? throw new InvalidOperationException("A tela do aplicativo não está disponível agora.");

        var opcoes = new GmsDocumentScannerOptions.Builder()
            .SetGalleryImportAllowed(true)
            .SetPageLimit(MaximoDePaginas)
            .SetResultFormats(GmsDocumentScannerOptions.ResultFormatJpeg, GmsDocumentScannerOptions.ResultFormatPdf)
            .SetScannerMode(GmsDocumentScannerOptions.ScannerModeFull)
            .Build();

        global::Android.Content.IntentSender intentSender;
        try
        {
            var ouvinte = new Ouvinte<global::Android.Content.IntentSender>();
            GmsDocumentScanning.GetClient(opcoes).GetStartScanIntent(atividade).AddOnSuccessListener(ouvinte).AddOnFailureListener(ouvinte);
            intentSender = await ouvinte.Tarefa;
        }
        catch (Exception erro)
        {
            System.Diagnostics.Debug.WriteLine("scanner: " + erro);
            throw new InvalidOperationException("O scanner de documentos do Google não abriu neste celular. Atualize os \"Serviços do Google Play\" e tente de novo.");
        }

        _aguardando = new TaskCompletionSource<global::Android.Content.Intent?>();
        atividade.StartIntentSenderForResult(intentSender, CodigoDaTela, null, 0, 0, 0);
        var dados = await _aguardando.Task;
        if (dados is null) return null;

        var resultado = GmsDocumentScanningResult.FromActivityResultIntent(dados);
        var uriPdf = resultado?.GetPdf()?.Uri;
        var paginas = resultado?.Pages;
        if (uriPdf is null || paginas is null || paginas.Count == 0)
        {
            throw new InvalidOperationException("O scanner não devolveu nenhuma página.");
        }

        var pdf = Ler(atividade, uriPdf);
        var imagens = new List<byte[]>();
        foreach (var pagina in paginas)
        {
            if (pagina.ImageUri is { } uri) imagens.Add(Ler(atividade, uri));
        }

        var texto = await LerTextoAsync(imagens);
        return new DocumentoEscaneado(pdf, imagens, texto);
    }

    private static byte[] Ler(global::Android.App.Activity atividade, global::Android.Net.Uri uri)
    {
        using var entrada = atividade.ContentResolver!.OpenInputStream(uri) ?? throw new InvalidOperationException("Não consegui abrir a página escaneada.");
        using var memoria = new MemoryStream();
        entrada.CopyTo(memoria);
        return memoria.ToArray();
    }

    /// <summary>Lê o texto de cada página (alfabeto latino: português, com acentos). Se falhar, o documento ainda segue, só sem o texto.</summary>
    private static async Task<string> LerTextoAsync(IReadOnlyList<byte[]> paginas)
    {
        var partes = new List<string>();
        try
        {
            var leitor = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
            foreach (var jpeg in paginas)
            {
                using var imagem = global::Android.Graphics.BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length);
                if (imagem is null) continue;

                var ouvinte = new Ouvinte<Java.Lang.Object>();
                leitor.Process(InputImage.FromBitmap(imagem, 0)).AddOnSuccessListener(ouvinte).AddOnFailureListener(ouvinte);
                var lido = await ouvinte.Tarefa;
                var texto = (lido as Text)?.GetText();
                if (!string.IsNullOrWhiteSpace(texto)) partes.Add(texto.Trim());
            }

            leitor.Close();
        }
        catch (Exception erro)
        {
            System.Diagnostics.Debug.WriteLine("ocr: " + erro);
        }

        return string.Join("\n\n", partes);
    }

    /// <summary>Transforma a resposta do Google Play Services (ouvinte) em algo que dá para esperar com await.</summary>
    private sealed class Ouvinte<T> : Java.Lang.Object, IOnSuccessListener, IOnFailureListener where T : class
    {
        private readonly TaskCompletionSource<T> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<T> Tarefa => _tcs.Task;
        public void OnSuccess(Java.Lang.Object? resultado) => _tcs.TrySetResult((resultado as T)!);
        public void OnFailure(Java.Lang.Exception erro) => _tcs.TrySetException(new InvalidOperationException(erro.Message));
    }
}
