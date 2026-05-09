using System;
using System.Collections.Generic;

namespace Jarvis.Core.Tools;

/// <summary>
/// Holds all registered tools.
/// The orchestrator calls GetAll() to send definitions to Gemini,
/// and GetByName() when Gemini requests a specific tool.
/// 
/// To add a new tool: just call Register() — nothing else changes.
/// </summary>
public class ToolRegistry
{
    private readonly Dictionary<string, IToolHandler> _tools = new();

    /// <summary>
    /// Register a tool. Called at startup for each tool.
    /// </summary>
    public void Register(IToolHandler tool)
    {
        _tools[tool.Name] = tool;
        Console.WriteLine($"  [Registry] Registered tool: '{tool.Name}'");
    }

    /// <summary>
    /// Returns the tool with the given name, or null if not found.
    /// </summary>
    public IToolHandler? GetByName(string name)
    {
        _tools.TryGetValue(name, out var tool);
        return tool;
    }

    /// <summary>
    /// Returns all registered tools (sent to Gemini as function definitions).
    /// </summary>
    public IEnumerable<IToolHandler> GetAll() => _tools.Values;

    public int Count => _tools.Count;
}
