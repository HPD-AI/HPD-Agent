# Subagent configuration resolves at run time

This pre-1.0 change stops storing a subagent's configuration in the journal. It is breaking; there are no aliases, and journals written with execution policies no longer load.

Each run of a subagent, including a later `continue`, resolves its configuration in memory from three layers, highest last: the runtime's composition, the subagent's own `AgentConfig`, and the parent's current subagent run configuration. Input sent directly to a controlled subagent uses its definition and the runtime only. A parent configured with a literal API key, such as `WithOpenAI(model, apiKey)`, can run subagents, and the key is never written to the journal.

## Removed and changed

| Before | After |
| --- | --- |
| `SubAgentExecutionPolicy`, `SubAgentClientSelectionSource`, and the client propagation-state records | Removed |
| `SubAgentChildReference.ExecutionPolicy`, `SubAgentChildTombstone.ExecutionPolicyFingerprint` | Removed; a child record holds only its identity |
| `SubAgentCreationRequest.ExecutionPolicy` | `HandoffCompaction`, kept so creating the child's thread can resume after a crash |
| A child kept the client, security, and propagation it was admitted with | A child uses the current configuration on every run |
| A child's security was intersected with the parent's run security | A child gets the runtime's permissions, overridable by a subagent run configuration |
| `subagent_credential_reference_not_portable`, `subagent_custom_header_not_portable`, `subagent_run_config_not_portable`, `subagent_locked_client_override_forbidden` | Removed |
| A child's definition middleware ran beside the runtime's middleware of the same type | It replaces it for that child |
