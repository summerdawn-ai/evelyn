using Summerdawn.Evelyn.App.Services;

namespace Summerdawn.Evelyn.App.Maui;

public partial class ConnectionPage : ContentPage
{
    private readonly MainPageViewModel viewModel;

    public ConnectionPage(MainPageViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = this.viewModel = viewModel;
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        await Navigation.PopModalAsync();
    }

    private async void OnConnectClicked(object? sender, EventArgs e)
    {
        try
        {
            await viewModel.ConnectAsync();
            if (viewModel.IsConnected)
            {
                await Navigation.PopModalAsync();
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Connection Error", ex.Message, "OK");
        }
    }

    private async void OnDisconnectClicked(object? sender, EventArgs e)
    {
        try
        {
            await viewModel.DisconnectAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Disconnect Error", ex.Message, "OK");
        }
    }
}
