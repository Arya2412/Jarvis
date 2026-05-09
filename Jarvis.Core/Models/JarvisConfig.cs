namespace Jarvis.Core.Models;

/// <summary>
/// Loaded from appsettings.json — holds all API keys and settings.
/// </summary>
public class JarvisConfig
{
    public string GeminiApiKey { get; set; } = string.Empty;
    public string OpenWeatherApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-2.0-flash";
    public string AssistantName { get; set; } = "Jarvis";
    public string UserName { get; set; } = "Sir";
}
