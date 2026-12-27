namespace ParadoxHelper.Core.Agents;

public abstract record AgentEvent;

public sealed record AgentMessageEvent(string Text) : AgentEvent;

public sealed record AgentToolCallEvent(string ToolName, string InputJson) : AgentEvent;

public sealed record AgentTurnCompletedEvent : AgentEvent;
