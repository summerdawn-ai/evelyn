using Summerdawn.Evelyn.App.Services;

namespace Summerdawn.Evelyn.App.Maui;

public partial class MainPage : ContentPage
{
    private readonly IServiceProvider services;
    private readonly MainPageViewModel viewModel;
    private bool hasLoaded;
    private bool shouldPromptForConnection = true;

    public MainPage(IServiceProvider services, MainPageViewModel viewModel)
    {
        InitializeComponent();
        this.services = services;
        BindingContext = this.viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try
        {
            if (!hasLoaded)
            {
                hasLoaded = true;
                await viewModel.InitializeAsync();
            }

            if (shouldPromptForConnection && !viewModel.IsConfigured)
            {
                shouldPromptForConnection = false;
                await PresentConnectionPageAsync();
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Startup Error", ex.Message, "OK");
        }
    }

    private async void OnManageConnectionClicked(object? sender, EventArgs e)
    {
        try
        {
            await PresentConnectionPageAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Connection Screen Error", ex.Message, "OK");
        }
    }

    private async void OnNewConversationClicked(object? sender, EventArgs e)
    {
        try
        {
            await viewModel.StartNewConversationAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Conversation Error", ex.Message, "OK");
        }
    }

    private async void OnSendClicked(object? sender, EventArgs e)
    {
        try
        {
            await viewModel.SendAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Send Failed", ex.Message, "OK");
        }
    }

    private async void OnPromptClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string prompt })
        {
            return;
        }

        if (!viewModel.IsConfigured)
        {
            shouldPromptForConnection = false;
            await PresentConnectionPageAsync();
            return;
        }

        viewModel.ApplyPrompt(prompt);
    }

    private async Task PresentConnectionPageAsync()
    {
        if (Navigation.ModalStack.Any(page => page is ConnectionPage))
        {
            return;
        }

        await Navigation.PushModalAsync(services.GetRequiredService<ConnectionPage>());
    }
}
