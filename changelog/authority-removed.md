# HPD.Agent.Authority removed

This pre-1.0 change deletes the core `HPD.Agent.Authority` namespace. It was the ledger layer of the deleted `HPD-Agent.Audio` package, and nothing else used it. It is breaking; there are no aliases or replacement types.

## What is gone

| Removed | Use instead |
| --- | --- |
| `HPD.Agent.Authority`: the authority journal, capacity, privacy capture-grant and copy-reservation ledgers, semantic input acceptance, session lifecycle admission and their codecs | None. Turn admission, interrupts and stop are in the core runtime: see [Thread Execution Lifecycle](../guides/sessions-and-streaming/thread-execution-lifecycle.md). |
| `ProviderComposition.AuthorityCatalog`, `ProviderCatalogV1`, `ProviderAuthorityCatalogFactoryV1` | `ProviderComposition.Descriptors`, `Runtime`, `Serialization` and `SecretAliases`, unchanged. |
| The generated `GeneratedProviderComposition.AuthorityCatalog` | The other generated members, unchanged. |
| The authority and capacity source generators, and diagnostics HPDA001 to HPDA004 | None. |
| `IAgentControlHook`, `IAgentToolAuthorizationGate` (removed earlier) | Middleware: `BeforeInputAsync`, `BeforeFunctionAsync`, and the [Permissions Middleware](../guides/middleware/permissions.md). |

Session journals, thread stores and channel stores do not change and still open. Authority journal files written by earlier builds are no longer read; delete them if you have any.

## New pages

- [Configuration By Task](../guides/agents/configure-by-task.md): where to change a setting, by what you want to do.
- [Hook Levels](../guides/middleware/hook-levels.md): where every middleware hook fires, including `OnChannelOpenedAsync` and the voice call hooks.
