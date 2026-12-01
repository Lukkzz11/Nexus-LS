namespace NexusLS.Android;

/// <summary>Tela da câmera para ler código de barras. Devolve o texto lido, ou nulo se a pessoa voltar.</summary>
public sealed class LeitorPage : ContentPage
{
    private readonly TaskCompletionSource<string?> _fim = new();
    public Task<string?> Resultado => _fim.Task;

    public LeitorPage()
    {
        Title = "Ler código";
        var voltar = new Button { Text = "Voltar", Margin = 12 };
        voltar.Clicked += (_, _) => _fim.TrySetResult(null);
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            Children = { LeitorDeCamera.Criar(texto => _fim.TrySetResult(texto)), voltar }
        };
        Grid.SetRow(voltar, 1);
    }

    protected override bool OnBackButtonPressed()
    {
        _fim.TrySetResult(null);
        return true;
    }
}
