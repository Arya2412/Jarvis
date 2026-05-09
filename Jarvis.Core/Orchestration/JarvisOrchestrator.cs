using System.Text;
using System.Text.Json;
using System.Net.Http;
using System.Net.Http.Headers;
using Jarvis.Core.Models;
using Jarvis.Core.Tools;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Jarvis.Core.Orchestration;

/// <summary>
/// The brain of Jarvis.
/// 
/// Responsibilities:
/// 1. Send conversation history + tool definitions to Gemini
/// 2. Handle Gemini's response — text reply OR tool call request
/// 3. If tool call: execute tool, send result back, loop again
/// 4. If text reply: return it to the UI layer
/// </summary>
public class JarvisOrchestrator
{
    private readonly HttpClient _http;
    private readonly ToolRegistry _toolRegistry;
    private readonly ConversationMemory _memory;
    private readonly JarvisConfig _config;

    // Gemini REST endpoint (v1beta supports function calling)
    private string GeminiEndpoint =>
        $"https://generativelanguage.googleapis.com/v1beta/models/{_config.GeminiModel}:generateContent?key={_config.GeminiApiKey}";

    public JarvisOrchestrator(
        IHttpClientFactory httpClientFactory,
        ToolRegistry toolRegistry,
        ConversationMemory memory,
        JarvisConfig config)
    {
        _http = httpClientFactory.CreateClient("gemini");
        _toolRegistry = toolRegistry;
        _memory = memory;
        _config = config;
    }

    /// <summary>
    /// Main entry point. Takes user input, runs the full
    /// Gemini + tool loop, returns Jarvis's final reply.
    /// </summary>
    public async Task<string> ProcessAsync(string userInput)
    {
        // 1. Add user message to history
        _memory.AddUserMessage(userInput);

        // 2. Run the tool loop (Gemini may call multiple tools before replying)
        var reply = await RunGeminiLoopAsync();

        // 3. Store assistant reply in history
        _memory.AddAssistantMessage(reply);

        return reply;
    }

    /// <summary>
    /// The core loop:
    /// - Call Gemini
    /// - If it wants a tool → execute tool → feed result back → call Gemini again
    /// - If it returns text → we're done
    /// </summary>
    private async Task<string> RunGeminiLoopAsync()
    {
        const int maxToolRounds = 5; // Safety: prevent infinite loops
        int round = 0;

        while (round++ < maxToolRounds)
        {
            // Build the full request payload
            var requestBody = BuildRequestPayload();
            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            // Call Gemini
            var response = await _http.PostAsync(GeminiEndpoint, content);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                return $"[Gemini API Error {response.StatusCode}]: {responseBody}";
            }

            var geminiResponse = JsonDocument.Parse(responseBody).RootElement;

            // Parse what Gemini returned
            var candidate = geminiResponse
                .GetProperty("candidates")[0]
                .GetProperty("content");

            var parts = candidate.GetProperty("parts");

            // Check if Gemini wants to call a tool
            var toolCallPart = FindToolCallPart(parts);

            if (toolCallPart.HasValue)
            {
                // Gemini requested a tool — execute it
                var toolCall = toolCallPart.Value;
                var toolName = toolCall.GetProperty("functionCall").GetProperty("name").GetString()!;
                var toolArgs = toolCall.GetProperty("functionCall").GetProperty("args");

                Console.WriteLine($"\n  [Tool] Gemini calling: '{toolName}'");

                var tool = _toolRegistry.GetByName(toolName);
                string toolResult;

                if (tool == null)
                {
                    toolResult = $"Error: Tool '{toolName}' is not registered.";
                }
                else
                {
                    toolResult = await tool.ExecuteAsync(toolArgs);
                    Console.WriteLine($"  [Tool] Result: {toolResult[..Math.Min(80, toolResult.Length)]}...");
                }

                // Store tool result in memory — Gemini needs to see it
                _memory.AddToolResult(toolName, toolResult);

                // Loop again — Gemini will now compose a reply using the tool result
                continue;
            }

            // No tool call — extract the text reply
            var textReply = ExtractTextReply(parts);
            return textReply ?? "I'm sorry, I didn't get a response. Please try again.";
        }

        return "I seem to be having trouble completing that request. Please try again.";
    }

    /// <summary>
    /// Builds the full JSON payload for Gemini:
    /// - System instruction (Jarvis personality)
    /// - Full conversation history
    /// - All tool definitions
    /// </summary>
    private object BuildRequestPayload()
    {
        var history = _memory.GetHistory();
        var contents = new List<object>();

        // Build contents array from conversation history
        foreach (var message in history)
        {
            if (message.Role == "user")
            {
                contents.Add(new
                {
                    role = "user",
                    parts = new[] { new { text = message.Content } }
                });
            }
            else if (message.Role == "assistant")
            {
                contents.Add(new
                {
                    role = "model",
                    parts = new[] { new { text = message.Content } }
                });
            }
            else if (message.Role == "tool")
            {
                // Tool result goes back as a functionResponse from "user" role
                // (this is how Gemini's API expects tool results)
                contents.Add(new
                {
                    role = "user",
                    parts = new[]
                    {
                        new
                        {
                            functionResponse = new
                            {
                                name = message.ToolName,
                                response = new { result = message.Content }
                            }
                        }
                    }
                });
            }
        }

        // Build tool declarations from registry
        var toolDeclarations = _toolRegistry.GetAll().Select(tool => new
        {
            name = tool.Name,
            description = tool.Description,
            parameters = tool.GetParameterSchema()
        }).ToList();

        return new
        {
            system_instruction = new
            {
                parts = new[] { new { text = _memory.SystemPrompt } }
            },
            contents,
            tools = new[]
            {
                new { function_declarations = toolDeclarations }
            },
            generation_config = new
            {
                temperature = 0.7,
                max_output_tokens = 1024
            }
        };
    }

    /// <summary>
    /// Looks through response parts for a function call request.
    /// </summary>
    private static JsonElement? FindToolCallPart(JsonElement parts)
    {
        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("functionCall", out _))
                return part;
        }
        return null;
    }

    /// <summary>
    /// Extracts plain text from response parts.
    /// </summary>
    private static string? ExtractTextReply(JsonElement parts)
    {
        var sb = new StringBuilder();
        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("text", out var text))
                sb.Append(text.GetString());
        }
        return sb.Length > 0 ? sb.ToString().Trim() : null;
    }
}
