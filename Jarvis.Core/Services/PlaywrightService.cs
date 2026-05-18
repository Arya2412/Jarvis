using System;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace Jarvis.Core.Services;

public class PlaywrightService : IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private bool _initialized = false;

    public async Task<IPage> NewPageAsync()
    {
        if (!_initialized)
            await InitializeAsync();

        var context = await _browser!.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 1366, Height = 768 },
            UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
                        "AppleWebKit/537.36 (KHTML, like Gecko) " +
                        "Chrome/120.0.0.0 Safari/537.36"
        });

        return await context.NewPageAsync();
    }

    private async Task InitializeAsync()
    {
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new()
        {
            Headless = false,
            SlowMo = 100
        });
        _initialized = true;
        Console.WriteLine("  [Playwright] Browser launched.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser != null) await _browser.DisposeAsync();
        _playwright?.Dispose();
    }
}