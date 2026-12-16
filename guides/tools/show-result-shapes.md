# Show Result Shapes

A model sees each tool's name, description and parameters, but not what the tool returns. Turn on result shapes and each tool's description ends with a `Returns:` line, so the model knows the fields of a result before it calls the tool:

```
Search open issues by text and state.
Returns: { items: { id: string, title: string, updated: datetime }[], total: integer }
```

## Turn It On

```csharp
var agent = new AgentConfig
{
    ToolOutputs = new ToolOutputConfig { ShowResultShape = true }
};
```

```json
{ "toolOutputs": { "showResultShape": true } }
```

A run can change it for one execution with `AgentRunConfig.ToolOutputs = new ToolOutputConfigOverrides { ShowResultShape = false }`. The run's setting wins. An explicit `null` (`"showResultShape": null` in JSON) clears the agent's value for the run, which gives back the default in the table below; a member the run leaves out keeps the agent's.

| `ShowResultShape` | Agent without ToolGraph | Agent with ToolGraph |
| --- | --- | --- |
| not set | off | on |
| `true` | on | on |
| `false` | off | validation error |

ToolGraph needs result shapes, because a plan refers to fields of results before those tools run. See [ToolGraph](tool-graph.md).

## Read A Shape

| Text | Meaning |
| --- | --- |
| `{ id: string, total: integer }` | an object and its fields |
| `parent?: Issue` | the field may be missing |
| `string \| null` | the value may be null |
| `Issue[]` | a list |
| `{ [key]: integer }` | an object with any keys |
| `"open" \| "closed"` | one of these values |
| `datetime`, `uri`, ... | a string in that format |
| `unknown` | the tool declares no shape |
| `…` | the shape was cut, either because it is too deep or too long |

A type the schema defines once and refers to by name, such as a type that contains itself, is named once and spelled out after the shape, for example `Issue[]; Issue = { id: string, parent?: Issue | null }`.

## Where Shapes Come From

Tools generated from C# methods declare their shape from the return type. MCP tools use the output schema their server publishes. Every tool gets a line, and a tool without a declared shape shows `Returns: unknown`.

Only the description the model receives changes. The tool's parameters, how it runs, its events and what hosts see when they inspect it stay the same. Chat and realtime (voice) turns receive the same lines. With the setting off, requests are exactly as before.

The line costs tokens on every request, so leave the setting off unless the model needs it.

## See Also

- [AI Function Parameter Contracts](ai-function-parameter-contracts.md)
- [Collapsing And Containers](collapsing-and-containers.md): a collapsed tool's line appears only once its container is expanded.
- [ToolGraph](tool-graph.md): a plan reads result shapes to refer to fields of results before the tools run.
- [MCP Tools](mcp-servers.md)
