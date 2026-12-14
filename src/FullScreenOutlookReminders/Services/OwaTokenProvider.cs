using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using FullScreenOutlookReminders.Core;
using CoreWebView2 = Microsoft.Web.WebView2.Core.CoreWebView2;

namespace FullScreenOutlookReminders.Services;

public interface IOutlookTokenProvider : IDisposable
{
    string Host { get; }
    Task<string> GetTokenAsync();
    void Invalidate();
}

// Adapted from shanselman/opencalendarcompanion src/Companion.Core/OwaTokenProvider.cs.
// Copyright (c) 2026 Scott Hanselman. Licensed under the MIT License; see THIRD-PARTY-NOTICES.txt.
public sealed class OwaTokenProvider(string profilePath) : IOutlookTokenProvider
{
    private const string OutlookUrl = "https://outlook.office.com/mail/";
    private static readonly TimeSpan SignInPromptDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan UnavailableDelay = TimeSpan.FromSeconds(45);

    private readonly Window authWindow = new()
    {
        Title = "Sign in to Microsoft 365 - Outlook reminders",
        Width = 900,
        Height = 760,
        WindowStartupLocation = WindowStartupLocation.CenterScreen,
        ShowInTaskbar = false,
        Opacity = 0,
    };
    private readonly WebView2 webView = new();
    private readonly Dictionary<string, DateTimeOffset> tokenExpiry = [];
    private readonly TaskCompletionSource<string> initialization = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<string>? pending;
    private DispatcherTimer? promptTimer;
    private DispatcherTimer? giveUpTimer;
    private string? token;
    private bool signInVisible;
    private bool initialized;
    private bool capturedSinceNavigate;

    public string Host { get; private set; } = "https://outlook.office.com";
    public bool IsSignInWindowVisible => signInVisible;
    public event Action? IdentityInvalidated;

    public async Task InitializeAsync()
    {
        if (initialized) return;
        initialized = true;
        authWindow.Content = webView;
        authWindow.Closing += (_, args) =>
        {
            if (!signInVisible) return;
            args.Cancel = true;
            FailPending("Sign-in was cancelled.");
            HideSignIn();
        };

        try
        {
            authWindow.Show();
            var environment = await CoreWebView2Environment.CreateAsync(
                userDataFolder: profilePath,
                options: new CoreWebView2EnvironmentOptions
                {
                    AllowSingleSignOnUsingOSPrimaryAccount = true,
                });
            await webView.EnsureCoreWebView2Async(environment);
            foreach (var filter in M365Origins.CaptureFilters())
            {
                webView.CoreWebView2.AddWebResourceRequestedFilter(
                    filter,
                    CoreWebView2WebResourceContext.All,
                    CoreWebView2WebResourceRequestSourceKinds.All);
            }
            webView.CoreWebView2.WebResourceRequested += OnRequest;
            webView.CoreWebView2.NewWindowRequested += (_, args) => args.Handled = true;
            webView.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var destination) ||
                    M365Origins.MayNavigate(destination))
                {
                    if (destination is null) args.Cancel = true;
                    return;
                }
                args.Cancel = true;
                webView.CoreWebView2.Navigate(OutlookUrl);
            };
            authWindow.Opacity = 1;
            HideSignIn();
            initialization.TrySetResult(string.Empty);
        }
        catch (Exception ex)
        {
            initialization.TrySetException(ex);
            throw;
        }
    }

    public async Task<string> GetTokenAsync()
    {
        await initialization.Task;
        if (token is not null &&
            tokenExpiry.TryGetValue(token, out var expires) &&
            DateTimeOffset.UtcNow < expires - TimeSpan.FromMinutes(5))
        {
            return token;
        }

        if (pending is not null) return await pending.Task;
        pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        LoadOutlook();
        return await pending.Task;
    }

    public async Task ShowForSignInAsync()
    {
        await InitializeAsync();
        Invalidate();
        ShowSignIn();
        _ = GetTokenAsync();
    }

    public async Task SwitchAccountAsync()
    {
        await InitializeAsync();
        webView.CoreWebView2.CookieManager.DeleteAllCookies();
        await webView.CoreWebView2.Profile.ClearBrowsingDataAsync();
        Invalidate();
        ShowSignIn();
        _ = GetTokenAsync();
    }

    public void Invalidate()
    {
        token = null;
        tokenExpiry.Clear();
        IdentityInvalidated?.Invoke();
    }

    private void LoadOutlook()
    {
        capturedSinceNavigate = false;
        webView.CoreWebView2.Navigate(OutlookUrl);
        promptTimer?.Stop();
        promptTimer = NewTimer(SignInPromptDelay, () =>
        {
            if (pending is not null && !capturedSinceNavigate) ShowSignIn();
        });
        giveUpTimer?.Stop();
        giveUpTimer = NewTimer(UnavailableDelay, () =>
        {
            if (pending is not null && capturedSinceNavigate)
            {
                FailPending("The Outlook calendar service is unavailable for this account.");
                HideSignIn();
                webView.CoreWebView2.Navigate("about:blank");
            }
        });
    }

    private DispatcherTimer NewTimer(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
        return timer;
    }

    private void ShowSignIn()
    {
        signInVisible = true;
        authWindow.Show();
        authWindow.ShowInTaskbar = true;
        authWindow.Opacity = 1;
        authWindow.Topmost = true;
        authWindow.Activate();
        authWindow.Topmost = false;
    }

    private void HideSignIn()
    {
        signInVisible = false;
        authWindow.ShowInTaskbar = false;
        authWindow.Opacity = 0;
        authWindow.Hide();
    }

    private void FailPending(string message)
    {
        var current = pending;
        pending = null;
        promptTimer?.Stop();
        giveUpTimer?.Stop();
        current?.TrySetException(new InvalidOperationException(message));
    }

    private void OnRequest(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        if (!args.Request.Headers.Contains("Authorization")) return;
        var authorization = args.Request.Headers.GetHeader("Authorization");
        if (string.IsNullOrWhiteSpace(authorization)) return;
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            authorization = "Bearer " + authorization;

        var uri = new Uri(args.Request.Uri);
        var pageOrigin = Uri.TryCreate(webView.CoreWebView2.Source, UriKind.Absolute, out var current) &&
                         current.Scheme == Uri.UriSchemeHttps
            ? current
            : new Uri(OutlookUrl);
        if (M365Origins.ApiBaseFor(uri, pageOrigin) is not { } apiBase) return;
        Host = apiBase;

        capturedSinceNavigate = true;
        token = authorization;
        tokenExpiry[token] = ReadExpiry(token) ?? DateTimeOffset.UtcNow.AddMinutes(45);
        if (pending is { } waiting)
        {
            pending = null;
            promptTimer?.Stop();
            giveUpTimer?.Stop();
            HideSignIn();
            webView.CoreWebView2.Navigate("about:blank");
            waiting.TrySetResult(token);
        }
    }

    private static DateTimeOffset? ReadExpiry(string bearer)
    {
        try
        {
            var parts = bearer["Bearer ".Length..].Split('.');
            if (parts.Length < 2) return null;
            var base64 = parts[1].Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
            return document.RootElement.TryGetProperty("exp", out var expiry)
                ? DateTimeOffset.FromUnixTimeSeconds(expiry.GetInt64())
                : null;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        promptTimer?.Stop();
        giveUpTimer?.Stop();
        signInVisible = false;
        authWindow.Close();
        webView.Dispose();
    }
}
