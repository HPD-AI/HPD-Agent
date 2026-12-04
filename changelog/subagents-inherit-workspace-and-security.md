# Subagents run in their parent's workspace and security

This pre-1.0 change is breaking; there are no aliases.

Before, a subagent's run did not take its parent's workspace or run security. A
parent limited to a read-only workspace could delegate work that wrote to the
default workspace. A `SubAgentRunConfig.Workspace` was also dropped.

After, a subagent and its descendants use the parent run's `Workspace` and
`Security`. A `SubAgentRunConfig` that sets either one replaces it.

## What to check

- A child of an `AutoApprove` run now auto-approves too. Set `Security` on a
  `SubAgentRunConfig` to review a child's actions.
- A subagent run configuration that names a workspace now takes effect.
