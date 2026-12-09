# Teams Bots

Teams is different from the generated webhook adapters. The Microsoft 365 Agents SDK owns endpoint routing, token validation, activity deserialization, attachments, and proactive conversation endpoints. HPD takes over after the SDK has produced a turn. Each Teams conversation is one [runtime channel](../channels/overview.md): its messages continue one HPD conversation, also after a restart. How every bot adapter works is in the [Bots Overview](overview.md).

## Quick Start

```csharp
using HPD.Agent;
using HPD.Agent.AspNetCore;
using HPD.Agent.Bots.Teams;
using HPD.Agent.Channels;
using HPD.Agent.Providers.OpenAI;

var builder = WebApplication.CreateBuilder(args);

var support = new AgentConfig { SystemInstructions = "You help with support requests." }
    .WithOpenAI(
        model: builder.Configuration["Agent:Model"]!,
        apiKey: builder.Configuration["OpenAI:ApiKey"]);

builder.Services.AddHPDAgentRuntime("support", runtime => runtime
    .AddAgent("support-agent", support));

builder.AddTeamsBot(options =>
{
    options.AppId = builder.Configuration["Teams:AppId"]!;
    options.AppPassword = builder.Configuration["Teams:AppPassword"];
    options.AppTenantId = builder.Configuration["Teams:TenantId"];
    options.AppType = "SingleTenant";
    options.Binding = new ChannelBinding.Agent("support-agent");
});

var app = builder.Build();

app.MapTeamsBot();
```

`Binding` names who answers: an agent by its id, or a workflow. Without it, the runtime's default agent answers.

`MapTeamsBot()` maps the standard Agents SDK endpoints and the proactive endpoints discovered from Teams continuation handlers.

`AddTeamsBot()` also registers the JWT bearer and authorization services required
by the endpoint mapping. By default it validates Azure Bot Service tokens using
the configured `AppId` audience and the Bot Framework OpenID metadata endpoint.
The `TokenValidation` configuration section can override the audience, tenant,
trusted issuers, cloud, and metadata URL.

Use the `configureAuthentication` callback when the host supplies its own ASP.NET
Core authentication scheme:

```csharp
builder.AddTeamsBot(
    options =>
    {
        options.AppId = builder.Configuration["Teams:AppId"]!;
        options.AppPassword = builder.Configuration["Teams:AppPassword"];
        options.AppTenantId = builder.Configuration["Teams:TenantId"];
        options.AppType = "SingleTenant";
        options.Binding = new ChannelBinding.Agent("support-agent");
    },
    configureAuthentication: services =>
    {
        // Register the host's authentication and JWT bearer options.
    });
```

## Configuration

| Option | Required | Notes |
| --- | --- | --- |
| `AppId` | Yes | Microsoft Entra app/client id. |
| `Binding` / `Route` | Optional | Who answers. Without either, the default agent. |
| `Session` | Optional | Chooses the session a new conversation opens. |
| `WhenBusy` | Optional | What a message does while a turn runs; the agent's setting (`Join`) when null. |
| `IdleTimeout` | Optional | A quiet conversation's channel closes after this long; 15 minutes. |
| `AppPassword` | One auth method | Client secret authentication. |
| `Certificate.CertificatePrivateKey` | One auth method | Certificate private key. |
| `Certificate.CertificateThumbprint` or `Certificate.X5c` | Certificate auth | Certificate identity material. |
| `Federated.ClientId` | One auth method | Workload identity authentication. |
| `Federated.ClientAudience` | Optional | Defaults to `api://AzureADTokenExchange`. |
| `AppType` | Optional | Defaults to `MultiTenant`; use `SingleTenant` when appropriate. |
| `AppTenantId` | Single tenant | Required when `AppType` is `SingleTenant`. |
| `UserName` | Optional | Bot display name used for proactive DM creation. |

Exactly one auth method should be configured: client secret, certificate, or federated workload identity.

## Microsoft 365 Agents SDK Settings

The host app must also provide the outbound Agents SDK connection settings expected
by `Microsoft.Agents.Hosting.AspNetCore`. The exact values depend on your tenant
and app registration, but the shape mirrors Microsoft 365 Agents samples. The
`TokenValidation` section is also read by HPD's default inbound bearer setup:

```json
{
  "Teams": {
    "AppId": "<app-client-id>",
    "AppPassword": "<client-secret>",
    "TenantId": "<tenant-id>"
  },
  "TokenValidation": {
    "Enabled": true,
    "Audiences": ["<app-client-id>"],
    "TenantId": "<tenant-id>"
  },
  "AgentApplication": {
    "StartTypingTimer": false,
    "RemoveRecipientMention": false,
    "NormalizeMentions": false
  },
  "Connections": {
    "ServiceConnection": {
      "Settings": {
        "AuthType": "ClientSecret",
        "AuthorityEndpoint": "https://login.microsoftonline.com/<tenant-id>",
        "ClientId": "<app-client-id>",
        "ClientSecret": "<client-secret>",
        "Scopes": ["https://api.botframework.com/.default"]
      }
    }
  },
  "ConnectionsMap": [
    {
      "ServiceUrl": "*",
      "Connection": "ServiceConnection"
    }
  ]
}
```

Use the Teams Toolkit or Teams CLI workflow to create/sideload the app and verify endpoint reachability. HPD does not currently document arbitrary custom Teams endpoint aliases; use `app.MapTeamsBot()`.

## Conversations

The conversation's key is `teams` / `{conversation id}`: a personal chat, a group chat, or a channel thread (whose conversation id ends in `;messageid=...`). The conversation's session also keeps the Teams service URL, tenant and team and channel IDs in its metadata (`teams.serviceUrl`, `teams.conversationId`, `teams.tenantId`, `teams.channelContext`).

Each message is sent with `ClientInputId` `teams:{conversation id}:{activity id}`, so a redelivered activity is answered once.

File uploads are downloaded by the M365 attachment downloaders and given to the agent with the message.

## Replies

Teams answers within the turn of the message that started it when it can: the bot keeps that Teams turn open while the agent's turn runs, shows `Thinking...`, and streams the text natively, appending each piece as it arrives. When the turn ends the stream ends; a stopped turn adds `(stopped)`, and a failed one the error's code.

A message sent while a turn runs joins it (the default `WhenBusy`): it gets no reply of its own, and the agent reads it in the running turn, whose stream carries the answer. With `WhenBusy = Queue` its Teams turn stays open until its own turn runs and streams there. With `Reject`, the bot replies that it is busy.

Cards are sent as Adaptive Cards in new messages.

### Output Outside The Teams Turn

Other output is posted proactively, as new messages: a turn started from your own code (`BotChannels.SendAsync`, `AgentChannel.SayAsync`), a request or card raised after the Teams turn ended, a turn that runs on after the Agents SDK cancelled its Teams turn, and a turn read back after a restart. When a conversation's first message opens it, the bot keeps its conversation reference and the adapter that received it, and posts through `ContinueConversationAsync` as your `AppId`. Proactive text is not streamed: each message is sent once, complete, and a stopped turn adds `(stopped)` in a message of its own.

The reference is kept in memory. After a restart, the bot posts to a conversation again once a message arrives in it, or once the Agents SDK's proactive endpoints (mapped by `MapTeamsBot`) continue it: the continuation opens the conversation's channel, so a turn that was running or a pending request is shown, and posts nothing itself.

A sent permission or question card keeps its buttons after the request closes; a click on it then is told the request is no longer waiting.

`/stop` stops the running turn and is not sent to the agent. Teams' own Stop on a native stream ends the stream on the client; the Agents SDK does not report it to the bot, so the agent's turn runs on and its remaining text is not shown. Use `/stop` to stop the turn itself.

## Requests

Every request is sent as an Adaptive Card from its prompt:

| Request | Shown as |
| --- | --- |
| Tool permission | Its tool, action, risk and source, with a button per choice (approve positive, deny destructive). |
| Question, or a subagent's question | An input per question (a choice set for a question with options, a text box otherwise), Submit, and the Discuss and Dismiss choices. |
| Client-tool call | The tool and a Decline button. |
| A request that cannot be answered from Teams | Its text, as a message. |

A click answers the request as the Teams user who clicked. A choice's action data is `actionId` `hpd.permission.select`, `requestId` and `choiceId`; Submit's is `actionId` `hpd.request.answer` and `requestId`, with each question's input named `q0`, `q1`, …. A click on a request that was already answered or has ended is told so in a reply.

## Your Own Code

`TeamsBot.Channels` is the bot's `BotChannels`. Use it to open a conversation, send to it, answer a request, or stop its turn from your own code, with keys built as above; output with no open Teams turn is posted proactively to a conversation the bot has seen since it started. Card actions other than the permission choice, task-module submissions and reactions are raised as `OnCardAction`, `OnModalSubmit` and `OnReaction`.

## Capabilities

| Area | HPD Teams behavior |
| --- | --- |
| Inbound messages | Sent to the conversation's channel. |
| Streaming | Native Teams streaming in the Teams turn of the message; otherwise proactive messages, each sent once, complete. |
| Files | File uploads can be downloaded through M365 attachment downloaders and given to the agent. |
| Cards | Adaptive Cards, as new messages. |
| Card actions | Supported through Teams action handling. |
| Requests | Adaptive Cards: choices (`hpd.permission.select`) and question inputs with Submit (`hpd.request.answer`). |
| Stop | `/stop`. |
| Reactions | Receiving reactions is supported; adding/removing reactions is not. |
| History | Graph-backed history is opt-in. |

## Graph History

Register Graph history only when the host already has a configured `GraphServiceClient`:

```csharp
builder.Services.AddTeamsGraphHistory(graphClient);
```

Graph-backed history uses Teams-specific fetch/list options and requires the tenant/app permissions your Graph client needs. Validate Graph permissions in the target tenant before promising history behavior to users.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Unauthorized | Client secret/certificate/federated identity is wrong or expired. |
| Single-tenant auth fails | `AppTenantId` is missing or does not match the app registration. |
| Messages do not reach HPD | Agents SDK `TokenValidation`, `Connections`, or `ConnectionsMap` is missing; app is not installed; endpoint is not public. |
| File uploads missing | M365 attachment downloaders or service permissions are not configured. |
| Graph history unavailable | `AddTeamsGraphHistory(...)` was not registered or Graph permissions are missing. |
| Output from your own code never shows | The bot has not seen the conversation since it started: no message arrived in it and no proactive continuation opened it. |
| Proactive messages fail with 401/403 | The app's `AppId` connection cannot get a token for the conversation's service URL, or the app is not installed there. |
