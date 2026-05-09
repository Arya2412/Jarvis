using System.Text.Json;
using System.Threading.Tasks;

namespace Jarvis.Core.Tools;

/// <summary>
/// Every Jarvis tool implements this interface.
/// The orchestrator auto-discovers and registers all implementations.
/// </summary>
public interface IToolHandler
{
    /// <summary>
    /// The exact function name Gemini will use to call this tool.
    /// Use snake_case e.g. "get_weather", "search_news"
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Human-readable description. Gemini reads this to decide
    /// WHEN and WHETHER to use this tool — write it clearly!
    /// </summary>
    string Description { get; }

    /// <summary>
    /// JSON Schema describing the parameters this tool accepts.
    /// Gemini uses this to know what arguments to pass.
    /// </summary>
    object GetParameterSchema();

    /// <summary>
    /// Called by the orchestrator when Gemini selects this tool.
    /// Receives the arguments Gemini extracted from the user's message.
    /// Must return a plain string result (Gemini reads it and responds).
    /// </summary>
    Task<string> ExecuteAsync(JsonElement args);
}
