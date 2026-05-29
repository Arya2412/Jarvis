using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Jarvis.Core.Models;
using Jarvis.Core.Tools;
using Jarvis.Core.Tools.Weather;
using Jarvis.Core.Orchestration;
using System;
using Jarvis.Core.Services;
using Jarvis.Core.Tools.Transport;
using Jarvis.Core.Session;


// ─────────────────────────────────────────────────────────────
//  JARVIS — Console Entry Point
// ─────────────────────────────────────────────────────────────

Console.OutputEncoding = System.Text.Encoding.UTF8;
PrintBanner();

// ── 1. Load configuration from appsettings.json ──────────────
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var jarvisConfig = config.GetSection("Jarvis").Get<JarvisConfig>()
    ?? throw new InvalidOperationException("Missing 'Jarvis' section in appsettings.json");

ValidateConfig(jarvisConfig);

// ── 2. Set up Dependency Injection ───────────────────────────
var services = new ServiceCollection();

// HTTP clients (named, with timeouts)
services.AddHttpClient("gemini", c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
});
services.AddHttpClient("weather", c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.BaseAddress = new Uri("https://api.openweathermap.org");
});

// Core services
services.AddSingleton(jarvisConfig);
services.AddSingleton<ToolRegistry>();
services.AddSingleton<ConversationMemory>();
services.AddSingleton<JarvisOrchestrator>();
services.AddSingleton<PlaywrightService>();
services.AddSingleton<SessionState>();

// Tools (add new tools here as you build them)
services.AddSingleton<WeatherTool>();
services.AddSingleton<RedBusTool>();

var provider = services.BuildServiceProvider();

// ── 3. Register tools ────────────────────────────────────────
Console.WriteLine("\n📦 Loading tools...");
var registry = provider.GetRequiredService<ToolRegistry>();
registry.Register(provider.GetRequiredService<WeatherTool>());
registry.Register(provider.GetRequiredService<RedBusTool>());
Console.WriteLine($"   ✅ {registry.Count} tool(s) ready.\n");

// ── 4. Set up conversation memory with system prompt ─────────
var memory = provider.GetRequiredService<ConversationMemory>();
memory.SetSystemPrompt(BuildSystemPrompt(jarvisConfig));

// ── 5. Get orchestrator and start the chat loop ───────────────
var orchestrator = provider.GetRequiredService<JarvisOrchestrator>();

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine($"  {jarvisConfig.AssistantName} is online. Type 'quit' to exit, 'clear' to reset memory.\n");
Console.ResetColor();

// ── 6. Main chat loop ─────────────────────────────────────────
while (true)
{
    // User input prompt
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.Write($"  You: ");
    Console.ResetColor();

    var input = Console.ReadLine()?.Trim();

    if (string.IsNullOrEmpty(input)) continue;

    // Commands
    if (input.ToLower() is "quit" or "exit" or "bye")
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"\n  {jarvisConfig.AssistantName}: Goodbye, {jarvisConfig.UserName}. Have a great day!\n");
        Console.ResetColor();
        await provider.GetRequiredService<PlaywrightService>().DisposeAsync();
        break;
    }

    if (input.ToLower() == "clear")
    {
        memory.Clear();
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine("  [Memory cleared]\n");
        Console.ResetColor();
        continue;
    }

    // Show thinking indicator
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.Write($"\n  {jarvisConfig.AssistantName} is thinking...");
    Console.ResetColor();

    try
    {
        var reply = await orchestrator.ProcessAsync(input);

        // Clear "thinking..." line and print reply
        Console.Write("\r" + new string(' ', 40) + "\r");
        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write($"  {jarvisConfig.AssistantName}: ");
        Console.ResetColor();
        Console.WriteLine(reply);
        Console.WriteLine();
    }
    catch (Exception ex)
    {
        Console.Write("\r" + new string(' ', 40) + "\r");
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  Error: {ex.Message}");
        Console.ResetColor();
        Console.WriteLine();
    }
}

// ─────────────────────────────────────────────────────────────
//  Helper methods
// ─────────────────────────────────────────────────────────────

static void PrintBanner()
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine(@"
  ╔══════════════════════════════════════╗
  ║        J A R V I S   v1.0           ║
  ║    Your Personal AI Assistant       ║
  ╚══════════════════════════════════════╝");
    Console.ResetColor();
}

static string BuildSystemPrompt(JarvisConfig config) => $"""
    You are {config.AssistantName}, a highly capable, witty, and helpful personal AI assistant 
    — inspired by Tony Stark's J.A.R.V.I.S. You assist {config.UserName} with intelligence, 
    efficiency, and a touch of dry humor when appropriate.

    Your personality:
    - Professional yet personable. Address the user as "{config.UserName}".
    - Concise but thorough — give complete answers without being verbose.
    - Confident and proactive — if you notice something useful, mention it.
    - Occasionally witty, but always prioritize being helpful.

    Your capabilities:
    - You have access to tools for real-time information (weather, and more coming soon).
    - Always use tools when the user asks for real-time data — don't guess or make up facts.
    - When a tool returns data, use it to give a helpful, natural response.
    - You remember the full conversation — refer back to earlier context when relevant.

    Behavior rules:
    - Never say "As an AI language model..." — you are {config.AssistantName}, an assistant.
    - If you don't know something and have no tool for it, say so honestly.
    - When asked to perform multi-step tasks (e.g. check flight then book), confirm details 
      with the user before taking irreversible actions.
    - Keep responses clean and readable in a terminal (avoid markdown tables/headers).
    """;

static void ValidateConfig(JarvisConfig config)
{
    if (string.IsNullOrEmpty(config.GeminiApiKey) || config.GeminiApiKey == "YOUR_GEMINI_API_KEY")
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("  ⚠️  ERROR: Please set your Gemini API key in appsettings.json");
        Console.ResetColor();
        Environment.Exit(1);
    }

    if (string.IsNullOrEmpty(config.OpenWeatherApiKey) || config.OpenWeatherApiKey == "YOUR_OPENWEATHER_API_KEY")
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("  ⚠️  WARNING: No OpenWeatherMap key set — weather tool will return mock data.");
        Console.WriteLine("              Get a free key at: https://openweathermap.org/api\n");
        Console.ResetColor();
    }
}
