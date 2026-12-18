# Workflow files

A workflow file is an HPD-Graph file in YAML or JSON.

```yaml
start: [research]
nodes:
  research: { agentId: researcher }
  write:
    agent:
      name: writer
      systemInstructions: Write clearly.
      clients: { chat: { provider: { key: openai }, modelName: gpt-5-mini } }
  edit: { agentFile: ./agents/editor.yaml }
edges:
  - { from: research, to: write }
  - { from: write, to: edit }
```

```csharp
var post = AgentWorkflow.FromFile("workflows/post.yaml");
builder.AddWorkflow("post", post);                    // register at startup
await runtime.Workflows.CreateAsync("post2", post);   // or save it
```

A node names a registered agent (`agentId`), writes its own (`agent`), or names a file (`agentFile`). `FromFile`
reads agent files relative to the workflow file and makes them part of the graph. `AgentWorkflow.Parse` reads text,
which cannot use `agentFile`. `graphId` and `name` are optional: the id is given when you register or save.

## Node keys

| Key | Meaning |
| --- | --- |
| `thread`, `retention` | A shared thread, or how the node's own thread is kept |
| `inputTemplate`, `includeRequest` | What the node receives |
| `output`, `outputMode`, `union`, `handoff` | The shape of the answer |
| `approval` | A person approves the node's outputs |
| `run` | The node's run config |
| `subAgentRuns` | Run configs for the subagents of the node's agent |
| `map` | Run a graph or agent once for each item of a list |

## Run configs

`run` is an ordinary agent run config, written as it is sent over HTTP. Anything a run config has can be set.

```yaml
nodes:
  write:
    agentId: writer
    run:
      clients: { chat: { modelName: gpt-5-mini, temperature: 0.2 } }
      systemInstructions: { append: Keep it short. }
```

A step takes subagent run configs beside its own, as a normal run does:

```yaml
nodes:
  write:
    agentId: writer
    subAgentRuns: [ { allowUserQuestions: false } ]
```

Shared threads, and run configs for every agent node, go under `config`:

```yaml
config:
  threads: { floor: { retention: Reuse } }
  run: { clients: { chat: { temperature: 0.2 } } }
```

A workflow's `run` and a run entry for all nodes cannot set `security` or reset it: a file or entry that does is refused with
`override_section_not_workflow_settable`. A node's tool permissions are its agent's own. A node's own `run`, and a run entry
that names a node, may set `security`, so decide who may write your workflow files and stored workflows.

In code, use `WithRunConfig` and `WithSubAgentRunConfigs` on a node or on the workflow. A list of subagent run
configs is not merged: what the run is given replaces the node's list, which replaces the workflow's. Parts that exist only in code, such as a client object, work
in a workflow registered in code; such a workflow cannot be saved to a store.
