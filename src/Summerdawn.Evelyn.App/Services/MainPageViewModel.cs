using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

using Summerdawn.Evelyn.App.Models;

namespace Summerdawn.Evelyn.App.Services;

/// <summary>
/// Coordinates persisted connection state, local conversation history, and API-backed messaging for the mobile shell.
/// </summary>
public sealed class MainPageViewModel : INotifyPropertyChanged
{
    private const string DefaultBaseUrl = "http://10.0.2.2:5001/";

    private readonly AppStateStore appStateStore;
    private readonly EvelynApiClient apiClient;
    private readonly ConnectionSettingsValidator connectionSettingsValidator;
    private string baseUrl = DefaultBaseUrl;
    private string apiKey = string.Empty;
    private string inputText = string.Empty;
    private string statusMessage = "Connect the app to your Evelyn API to begin.";
    private string? conversationId;
    private bool hasLoaded;
    private bool isBusy;
    private bool isConfigured;
    private bool isConnected;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainPageViewModel"/> class.
    /// </summary>
    public MainPageViewModel(AppStateStore appStateStore, EvelynApiClient apiClient, ConnectionSettingsValidator connectionSettingsValidator)
    {
        this.appStateStore = appStateStore;
        this.apiClient = apiClient;
        this.connectionSettingsValidator = connectionSettingsValidator;
        Messages.CollectionChanged += OnMessagesChanged;
    }

    /// <summary>
    /// Occurs when a property value changes.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets the current chat transcript.
    /// </summary>
    public ObservableCollection<ChatMessage> Messages { get; } = [];

    /// <summary>
    /// Gets or sets the base API URL shown in the connection flow.
    /// </summary>
    public string BaseUrl
    {
        get => baseUrl;
        set
        {
            if (SetProperty(ref baseUrl, value))
            {
                OnPropertyChanged(nameof(ConnectionSummary));
            }
        }
    }

    /// <summary>
    /// Gets or sets the optional API key shown in the connection flow.
    /// </summary>
    public string ApiKey
    {
        get => apiKey;
        set => SetProperty(ref apiKey, value);
    }

    /// <summary>
    /// Gets or sets the current chat composer text.
    /// </summary>
    public string InputText
    {
        get => inputText;
        set
        {
            if (SetProperty(ref inputText, value))
            {
                OnPropertyChanged(nameof(CanSend));
            }
        }
    }

    /// <summary>
    /// Gets the current connection or activity status message.
    /// </summary>
    public string StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    /// <summary>
    /// Gets a value indicating whether the view model is currently performing work.
    /// </summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                RaiseConnectionComputedProperties();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the app currently has saved connection settings.
    /// </summary>
    public bool IsConfigured
    {
        get => isConfigured;
        private set
        {
            if (SetProperty(ref isConfigured, value))
            {
                RaiseConnectionComputedProperties();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the API endpoint was successfully reached.
    /// </summary>
    public bool IsConnected
    {
        get => isConnected;
        private set
        {
            if (SetProperty(ref isConnected, value))
            {
                RaiseConnectionComputedProperties();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the main screen currently has transcript content.
    /// </summary>
    public bool HasMessages => Messages.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the composer can currently send a message.
    /// </summary>
    public bool CanSend => IsConfigured && IsConnected && !IsBusy && !string.IsNullOrWhiteSpace(InputText);

    /// <summary>
    /// Gets a value indicating whether the connect button should be enabled.
    /// </summary>
    public bool IsReadyToConnect => !IsBusy;

    /// <summary>
    /// Gets a value indicating whether the chat can be reset while keeping the active endpoint.
    /// </summary>
    public bool CanStartNewChat => IsConfigured && !IsBusy;

    /// <summary>
    /// Gets a value indicating whether the saved endpoint can be removed.
    /// </summary>
    public bool CanDisconnect => IsConfigured && !IsBusy;

    /// <summary>
    /// Gets the current caption shown on the connect button.
    /// </summary>
    public string ConnectionButtonText => IsConnected ? "Reconnect" : "Connect";

    /// <summary>
    /// Gets the concise connection-state label shown in the chat header.
    /// </summary>
    public string ConnectionStateLabel => IsBusy ? "Connecting" : IsConnected ? "Connected" : IsConfigured ? "Needs Attention" : "Not Configured";

    /// <summary>
    /// Gets the endpoint summary shown in the app header.
    /// </summary>
    public string ConnectionSummary => IsConfigured ? BaseUrl : "No endpoint configured yet.";

    /// <summary>
    /// Gets the helper text shown in the connection summary card.
    /// </summary>
    public string ConnectionStatusDetail => !IsConfigured
        ? "Add a local or cloud API endpoint to unlock chat."
        : IsConnected
            ? "Ready to query your Evelyn API from this device."
            : "Reconnect or update your endpoint before sending a new question.";

    /// <summary>
    /// Gets the main hero title for the chat screen.
    /// </summary>
    public string WelcomeTitle => HasMessages ? "Continue the conversation" : "Ask Evelyn";

    /// <summary>
    /// Gets the main hero supporting text for the chat screen.
    /// </summary>
    public string WelcomeBody => !IsConfigured
        ? "Set up your endpoint once, then return here to ask about people, meetings, and interactions."
        : IsConnected
            ? "A focused mobile surface for querying your Evelyn data from anywhere."
            : "Your endpoint is saved, but the app needs to reconnect before it can send messages.";

    /// <summary>
    /// Gets the transcript summary shown above the chat history.
    /// </summary>
    public string TranscriptSummary => HasMessages
        ? $"{Messages.Count} message{(Messages.Count == 1 ? string.Empty : "s")} in this thread"
        : IsConfigured
            ? "Your first answer will land here as soon as you send a question."
            : "Connect the app to your API to start a thread.";

    /// <summary>
    /// Gets the title shown when the transcript is empty.
    /// </summary>
    public string EmptyStateTitle => IsConfigured ? "Ask your first question" : "Connect Evelyn";

    /// <summary>
    /// Gets the body shown when the transcript is empty.
    /// </summary>
    public string EmptyStateBody => !IsConfigured
        ? "Open connection settings to point the app at your local or cloud API."
        : IsConnected
            ? "Use a quick prompt or write your own question below."
            : "Reconnect from connection settings before you send the next message.";

    /// <summary>
    /// Loads persisted state and reconnects when prior settings exist.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (hasLoaded)
        {
            return;
        }

        hasLoaded = true;
        var snapshot = await appStateStore.LoadAsync(cancellationToken);
        if (snapshot.ConnectionSettings is not null)
        {
            BaseUrl = snapshot.ConnectionSettings.BaseUrl;
            ApiKey = snapshot.ConnectionSettings.ApiKey ?? string.Empty;
            IsConfigured = true;
        }

        conversationId = snapshot.ConversationId;
        Messages.Clear();
        foreach (var message in snapshot.Messages)
        {
            Messages.Add(message);
        }

        if (snapshot.ConnectionSettings is not null)
        {
            await ConnectAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Applies a suggested prompt to the composer.
    /// </summary>
    public void ApplyPrompt(string prompt) => InputText = prompt.Trim();

    /// <summary>
    /// Validates, saves, and probes the configured API endpoint.
    /// </summary>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectionSettings connectionSettings;
        try
        {
            connectionSettings = connectionSettingsValidator.Create(BaseUrl, ApiKey);
        }
        catch (InvalidOperationException ex)
        {
            IsConfigured = false;
            IsConnected = false;
            StatusMessage = ex.Message;
            return;
        }

        IsBusy = true;
        StatusMessage = $"Connecting to {connectionSettings.BaseUrl}";

        try
        {
            var probeResult = await apiClient.ProbeAsync(connectionSettings, cancellationToken);
            IsConfigured = true;
            IsConnected = probeResult.IsReachable;
            StatusMessage = probeResult.Message;
            await SaveSnapshotAsync(connectionSettings, cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Sends the current message to the API and appends the response to the transcript.
    /// </summary>
    public async Task SendAsync(CancellationToken cancellationToken = default)
    {
        ConnectionSettings connectionSettings;
        try
        {
            connectionSettings = connectionSettingsValidator.Create(BaseUrl, ApiKey);
        }
        catch (InvalidOperationException ex)
        {
            StatusMessage = ex.Message;
            return;
        }

        string question = InputText.Trim();
        if (string.IsNullOrWhiteSpace(question))
        {
            StatusMessage = "Enter a question to send.";
            return;
        }

        if (!IsConnected)
        {
            await ConnectAsync(cancellationToken);
            if (!IsConnected)
            {
                return;
            }
        }

        // Persist the user message immediately so the conversation feels responsive even before the API returns.
        Messages.Add(new ChatMessage
        {
            Text = question,
            IsUser = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
        });
        InputText = string.Empty;
        IsBusy = true;
        StatusMessage = "Waiting for Evelyn...";

        try
        {
            QueryResponse response;
            try
            {
                response = await apiClient.AskAsync(connectionSettings, question, conversationId, cancellationToken);
            }
            // Provider-managed conversation IDs can expire, so retry once without the stale thread identifier.
            catch (HttpRequestException ex) when (conversationId is not null && EvelynApiClient.IsExpiredConversationError(ex))
            {
                conversationId = null;
                response = await apiClient.AskAsync(connectionSettings, question, cancellationToken: cancellationToken);
            }

            conversationId = response.ConversationId;
            Messages.Add(new ChatMessage
            {
                Text = response.Answer,
                IsUser = false,
                CreatedAtUtc = DateTimeOffset.UtcNow,
            });
            IsConnected = true;
            StatusMessage = $"Connected to {connectionSettings.BaseUrl}";
            await SaveSnapshotAsync(connectionSettings, cancellationToken);
        }
        catch (Exception ex)
        {
            IsConnected = false;
            StatusMessage = ex.Message;
            await SaveSnapshotAsync(connectionSettings, cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Clears the active chat transcript while keeping the current connection settings.
    /// </summary>
    public async Task StartNewConversationAsync(CancellationToken cancellationToken = default)
    {
        ConnectionSettings connectionSettings;
        try
        {
            connectionSettings = connectionSettingsValidator.Create(BaseUrl, ApiKey);
        }
        catch (InvalidOperationException ex)
        {
            StatusMessage = ex.Message;
            return;
        }

        conversationId = null;
        Messages.Clear();
        StatusMessage = $"Connected to {connectionSettings.BaseUrl}";
        await SaveSnapshotAsync(connectionSettings, cancellationToken);
    }

    /// <summary>
    /// Removes the saved connection, API key, and local conversation history.
    /// </summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        conversationId = null;
        Messages.Clear();
        BaseUrl = DefaultBaseUrl;
        ApiKey = string.Empty;
        IsConfigured = false;
        IsConnected = false;
        StatusMessage = "Disconnected. Add another endpoint to reconnect.";
        await appStateStore.SaveAsync(new AppSessionSnapshot(null, null, []), cancellationToken);
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Messages));
        OnPropertyChanged(nameof(HasMessages));
        OnPropertyChanged(nameof(WelcomeTitle));
        OnPropertyChanged(nameof(WelcomeBody));
        OnPropertyChanged(nameof(TranscriptSummary));
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateBody));
    }

    private void RaiseConnectionComputedProperties()
    {
        OnPropertyChanged(nameof(CanSend));
        OnPropertyChanged(nameof(IsReadyToConnect));
        OnPropertyChanged(nameof(CanStartNewChat));
        OnPropertyChanged(nameof(CanDisconnect));
        OnPropertyChanged(nameof(ConnectionButtonText));
        OnPropertyChanged(nameof(ConnectionStateLabel));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionStatusDetail));
        OnPropertyChanged(nameof(WelcomeBody));
        OnPropertyChanged(nameof(TranscriptSummary));
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateBody));
    }

    private async Task SaveSnapshotAsync(ConnectionSettings connectionSettings, CancellationToken cancellationToken)
        => await appStateStore.SaveAsync(new AppSessionSnapshot(connectionSettings, conversationId, Messages.ToList()), cancellationToken);

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
