using System.Collections.Generic;

namespace Jarvis.Core.Orchestration;

/// <summary>
/// Represents a single message in the conversation.
/// </summary>
public record ConversationMessage(string Role, string Content, string? ToolName = null)
{
    // Role values: "user", "assistant", "tool"
}

/// <summary>
/// Maintains the full conversation history.
/// Every request to Gemini includes the full history so Jarvis
/// remembers context across the entire conversation.
/// </summary>
public class ConversationMemory
{
    private readonly List<ConversationMessage> _history = new();

    // System prompt is kept separate — sent to Gemini as the "system" instruction
    public string SystemPrompt { get; private set; } = string.Empty;

    public void SetSystemPrompt(string prompt)
    {
        SystemPrompt = prompt;
    }

    public void AddUserMessage(string content)
    {
        _history.Add(new ConversationMessage("user", content));
    }

    public void AddAssistantMessage(string content)
    {
        _history.Add(new ConversationMessage("assistant", content));
    }

    public void AddToolResult(string toolName, string result)
    {
        _history.Add(new ConversationMessage("tool", result, toolName));
    }

    /// <summary>
    /// Returns a read-only snapshot of the full history.
    /// </summary>
    public IReadOnlyList<ConversationMessage> GetHistory()
        => _history.AsReadOnly();

    public void Clear() => _history.Clear();

    public int MessageCount => _history.Count;
}
