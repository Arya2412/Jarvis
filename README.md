# JARVIS — Personal AI Assistant

A conversational AI assistant powered by **Gemini 2.0 Flash**, built in **.NET 8**.
Supports real-world tool calling, conversation memory, and is designed for voice support later.

---

## Setup

### 1. Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8)
- Gemini API key → [aistudio.google.com](https://aistudio.google.com)
- OpenWeatherMap API key (free) → [openweathermap.org/api](https://openweathermap.org/api)

### 2. Add your API keys
Open `Jarvis.Console/appsettings.json`:
```json
{
  "Jarvis": {
    "GeminiApiKey": "PASTE_YOUR_GEMINI_KEY_HERE",
    "OpenWeatherApiKey": "PASTE_YOUR_WEATHER_KEY_HERE",
    "GeminiModel": "gemini-2.0-flash",
    "AssistantName": "Jarvis",
    "UserName": "Sir"
  }
}
```

### 3. Run
```bash
cd Jarvis.Console
dotnet run
```

---

## Usage

```
  You: Hey Jarvis
  Jarvis: Good day, Sir. How may I assist you?

  You: What's the weather in Pune?
  [Tool] Gemini calling: 'get_weather'
  Jarvis: It's currently 34°C in Pune with clear skies and 60% humidity. 
          Quite warm — I'd suggest staying hydrated, Sir.

  You: What about Mumbai?
  Jarvis: Mumbai is a touch cooler at 31°C with light cloud cover...
```

**Commands:**
- `clear` — reset conversation memory
- `quit` / `exit` / `bye` — exit

---

## Adding a New Tool

1. Create a new class implementing `IToolHandler`:

```csharp
// Jarvis.Core/Tools/News/NewsTool.cs
public class NewsTool : IToolHandler
{
    public string Name => "get_news";
    public string Description => "Fetches latest news headlines for a topic.";
    
    public object GetParameterSchema() => new
    {
        type = "object",
        properties = new
        {
            topic = new { type = "string", description = "The news topic to search" }
        },
        required = new[] { "topic" }
    };

    public async Task<string> ExecuteAsync(JsonElement args)
    {
        var topic = args.GetProperty("topic").GetString();
        // Call your news API here...
        return $"Top news for {topic}: ...";
    }
}
```

2. Register it in `Program.cs`:

```csharp
services.AddSingleton<NewsTool>();
// ...
registry.Register(provider.GetRequiredService<NewsTool>());
```

That's it. Jarvis will automatically offer it to Gemini. 🎉

---

## Project Structure

```
Jarvis/
├── Jarvis.Core/                    ← All logic (no UI dependency)
│   ├── Models/JarvisConfig.cs      ← Settings model
│   ├── Tools/
│   │   ├── IToolHandler.cs         ← Tool contract
│   │   ├── ToolRegistry.cs         ← Tool container
│   │   └── Weather/WeatherTool.cs  ← Weather tool
│   └── Orchestration/
│       ├── ConversationMemory.cs   ← Chat history
│       └── JarvisOrchestrator.cs   ← Gemini + tool loop
│
└── Jarvis.Console/                 ← Text UI (swap for Voice later)
    ├── Program.cs                  ← Entry point + chat loop
    └── appsettings.json            ← Your API keys
```

## Roadmap

- [x] Phase 1 — Console chat + Weather tool
- [ ] Phase 2 — News tool, Flight info tool
- [ ] Phase 3 — Booking confirmation flow (confirm before acting)
- [ ] Phase 4 — Voice input (Whisper) + Voice output (Google TTS)
- [ ] Phase 5 — Always-on background service
