# Unused run and agent settings are removed

This pre-1.0 change is breaking; there are no aliases.

These settings had no effect and are removed:

- `AgentContextRunConfig.ToolInstances` and `SharedToolInstances`

## Provider background responses are removed

HPD could ask a provider to run a response in the background but never returned
the continuation token needed to collect it. There is no replacement.

- `AgentConfig.BackgroundResponses`, `BackgroundResponsesConfig`, and
  `WithBackgroundResponses(...)`
- `AgentRunConfig.BackgroundResponses` and `BackgroundResponsesRunConfig`

Background tool calls, subagents, workflows, and their notifications are
unchanged.
