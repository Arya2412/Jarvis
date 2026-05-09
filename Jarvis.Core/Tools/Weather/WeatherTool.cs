using System.Text.Json;
using System.Net.Http;
using Jarvis.Core.Models;
using System.Threading.Tasks;
using System;

namespace Jarvis.Core.Tools.Weather;

/// <summary>
/// Fetches current weather for a given city using OpenWeatherMap free API.
/// Free tier: 1000 calls/day — plenty for personal use.
/// Get your key at: https://openweathermap.org/api
/// </summary>
public class WeatherTool : IToolHandler
{
    private readonly HttpClient _http;
    private readonly string _apiKey;

    // Name Gemini will use to call this tool
    public string Name => "get_weather";

    // Gemini reads this to decide when to use the tool
    public string Description =>
        "Gets the current weather for a specified city. " +
        "Use this when the user asks about weather, temperature, humidity, " +
        "or general weather conditions in any location.";

    public WeatherTool(IHttpClientFactory httpClientFactory, JarvisConfig config)
    {
        _http = httpClientFactory.CreateClient("weather");
        _apiKey = config.OpenWeatherApiKey;
    }

    /// <summary>
    /// JSON Schema Gemini uses to know what to pass.
    /// This tells Gemini: "I need a city name to work."
    /// </summary>
    public object GetParameterSchema() => new
    {
        type = "object",
        properties = new
        {
            city = new
            {
                type = "string",
                description = "The city name to get weather for, e.g. 'Pune', 'Mumbai', 'London'"
            },
            units = new
            {
                type = "string",
                description = "Temperature units: 'metric' (Celsius) or 'imperial' (Fahrenheit). Default: metric",
                @enum = new[] { "metric", "imperial" }
            }
        },
        required = new[] { "city" }
    };

    /// <summary>
    /// Called when Gemini decides to use this tool.
    /// Fetches real weather data and returns it as a readable string.
    /// </summary>
    public async Task<string> ExecuteAsync(JsonElement args)
    {
        // Extract arguments Gemini passed
        var city = args.GetProperty("city").GetString() ?? "London";
        var units = args.TryGetProperty("units", out var u) ? u.GetString() ?? "metric" : "metric";
        var unitLabel = units == "metric" ? "°C" : "°F";
        var windUnit = units == "metric" ? "m/s" : "mph";

        if (string.IsNullOrEmpty(_apiKey) || _apiKey == "YOUR_OPENWEATHER_API_KEY")
        {
            // Return mock data if no API key configured (for testing)
            return $"[MOCK] Weather in {city}: 28{unitLabel}, clear skies, humidity 65%, wind 3{windUnit}. " +
                   "(Add your OpenWeatherMap API key in appsettings.json for real data)";
        }

        try
        {
            var url = $"https://api.openweathermap.org/data/2.5/weather" +
                      $"?q={Uri.EscapeDataString(city)}&appid={_apiKey}&units={units}";

            var response = await _http.GetAsync(url);

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                return $"Could not fetch weather for '{city}'. The city may not exist or there was an API error.";
            }

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonDocument.Parse(json).RootElement;

            // Parse the response
            var temp        = data.GetProperty("main").GetProperty("temp").GetDouble();
            var feelsLike   = data.GetProperty("main").GetProperty("feels_like").GetDouble();
            var humidity    = data.GetProperty("main").GetProperty("humidity").GetInt32();
            var description = data.GetProperty("weather")[0].GetProperty("description").GetString();
            var windSpeed   = data.GetProperty("wind").GetProperty("speed").GetDouble();
            var cityName    = data.GetProperty("name").GetString();
            var country     = data.GetProperty("sys").GetProperty("country").GetString();

            // Visibility (optional field)
            var visibility = data.TryGetProperty("visibility", out var vis)
                ? $"{vis.GetInt32() / 1000.0:F1} km"
                : "N/A";

            // Return a rich, readable string — Gemini will use this to compose its reply
            return $"Weather in {cityName}, {country}:\n" +
                   $"- Condition: {description}\n" +
                   $"- Temperature: {temp:F1}{unitLabel} (feels like {feelsLike:F1}{unitLabel})\n" +
                   $"- Humidity: {humidity}%\n" +
                   $"- Wind Speed: {windSpeed} {windUnit}\n" +
                   $"- Visibility: {visibility}";
        }
        catch (Exception ex)
        {
            return $"Error fetching weather: {ex.Message}";
        }
    }
}
