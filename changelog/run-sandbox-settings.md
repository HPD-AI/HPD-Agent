# Runs no longer define sandbox capabilities

This pre-1.0 change is breaking; there are no aliases.

`AgentSecurityRunConfig` and `AgentSandboxRunConfig`, named below, are themselves renamed `AgentSecuritySettingsOverrides` and `AgentSandboxSettingsOverrides` in [One Definition Per Setting](one-definition-per-setting.md).

Before, `AgentSecurityRunConfig` accepted a sandbox mode, filesystem, network,
and process capabilities, and a host capability ceiling. None of them changed
how commands ran.

After, the host decides what the sandbox allows, and a run chooses a
`Workspace`, `Security.Approval`, and `Security.Sandbox.Escape`.

## Removed

- `AgentSandboxRunConfig.Mode` and `AgentSandboxPolicy`
- `AgentSandboxRunConfig.Capabilities`, `AgentSandboxConfiguration`,
  `AgentSandboxPathGrant`, and `AgentSandboxPathAccess`
- `AgentSecurityRunConfig.CapabilityCeiling` and `AgentSandboxAuthorization`
- `AgentSandboxRuntime`

## Instead

Offer each level of access as a workspace in the resolver given to
`WithSandbox(...)`, and have the run select it by name. To run without
isolation, return a request whose isolation mode is `Disabled`.
