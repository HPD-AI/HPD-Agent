# Host Process Isolation

The Host Process Environment backend executes commands on the current machine
and publishes the process and workspace bindings consumed by Agent tools.

```csharp
using HPD.Agent;
using HPD.Agent.Sandbox;
using HPD.Environment.HostProcess;
using HPD.Agent.ToolHarness.Coding;

var coder = new AgentConfig()
    .WithToolHarness<CodingToolHarness>();

await using var runtime = await new AgentRuntimeBuilder()
    .WithPermissions()
    .WithSandbox(new HostProcessProviderModule(), HostProcessSandbox.ForDirectory(workspacePath))
    .AddAgent("coder", coder)
    .BuildAsync();
```

The Environment provider supplies operating-system isolation. The shared Agent
sandbox publishes the process and workspace bindings for the selected session.

Low-level Environment hosts may use `IProcessProvider` or
`IEnvironmentRuntime` directly when they already own an authorized execution
target. Agent-facing tools use the published binding instead.

## Isolation

Host Process supports two related but separate concerns:

1. Process placement through the Host Process Environment provider.
2. Operating-system process isolation described by `ProcessIsolationPolicy`.

Placement can succeed while a requested isolation capability is unavailable.
That case follows the provider's capability and degradation policy. Do not
infer enforcement merely because a process ran through Host Process.

## Platform Boundaries

| Platform | Effective implementation |
| --- | --- |
| macOS | Seatbelt profiles through `sandbox-exec` when dependency checks pass. |
| Linux | Bubblewrap, namespaces, seccomp, and provider-mediated networking when dependencies pass. |
| Windows | AppContainer, for policies within the [Windows limits](#windows-limits). |

Use function permissions, narrow workspace roots, and the shared sandbox
capability flow in addition to the Environment isolation policy. Function
autoapproval does not authorize a boundary crossing; current Coding command
escalations use `PermissionRequestEvent` with
`PermissionDomains.SandboxCapability`.

## Windows Limits

On Windows, `HostProcessSandbox.ForDirectory(...)` runs commands in an
AppContainer. The workspace is granted read-only or read-write, network access is
blocked, and unlisted environment variables are removed. Standard input is
available.

AppContainer cannot enforce a policy that asks for any of these:

- filtered or unrestricted network access;
- custom filesystem path rules;
- an interactive terminal or local port binding;
- Unix socket access;
- TLS trust settings or authority bindings;
- a violation action other than `ObserveOnly`.

Such a request is refused unless the policy explicitly allows provider
degradation. A degraded command runs with **no** operating-system filesystem or
network confinement, and the provider logs a warning. Any network mode other
than unrestricted is refused even when degradation is allowed.

The Windows backend does not report violations, so a blocked command does not
provide the structured violation that macOS and Linux escalation can use.
