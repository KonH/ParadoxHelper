using System.Text.Json;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.Agents.Claude;

public sealed class ClaudeStreamParser
{
    private bool streamedText;

    public IReadOnlyList<AgentEvent> Parse(string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        var type = root.GetProperty("type").GetString();
        List<AgentEvent> events = [];
        switch (type)
        {
            case "stream_event":
                var evt = root.GetProperty("event");
                if (evt.GetProperty("type").GetString() == "content_block_delta" &&
                    evt.GetProperty("delta").GetProperty("type").GetString() == "text_delta")
                {
                    streamedText = true;
                    events.Add(new AgentMessageEvent(evt.GetProperty("delta").GetProperty("text").GetString()!));
                }
                break;
            case "assistant":
                foreach (var block in root.GetProperty("message").GetProperty("content").EnumerateArray())
                {
                    switch (block.GetProperty("type").GetString())
                    {
                        case "text" when !streamedText:
                            events.Add(new AgentMessageEvent(block.GetProperty("text").GetString()!));
                            break;
                        case "tool_use":
                            events.Add(new AgentToolCallEvent(block.GetProperty("name").GetString()!, block.GetProperty("input").GetRawText()));
                            break;
                    }
                }
                streamedText = false;
                break;
            case "result":
                if (root.GetProperty("is_error").GetBoolean() || root.GetProperty("subtype").GetString() != "success")
                    throw new InvalidDataException($"Claude returned an error result: {root.GetRawText()}");
                events.Add(new AgentTurnCompletedEvent());
                streamedText = false;
                break;
        }
        return events;
    }
}
