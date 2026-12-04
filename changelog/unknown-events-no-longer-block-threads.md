# Unknown events no longer block a thread

This pre-1.0 change is breaking; there are no aliases.

Before, a journal that contained an event name the application did not register
could not be read: loading the thread threw `UnknownDurableAgentEventException`,
and `AgentEventCodec.DeserializeEvent` threw
`UnknownAgentEventDiscriminatorException`.

After, the codec returns `UnrecognizedAgentEvent`. The thread loads, forks, and
replays with the event kept as written, and the session store logs a warning.

## Removed

- `UnknownAgentEventDiscriminatorException`
- `UnknownDurableAgentEventException`

## What to check

- An unrecognized event has no effect on messages or thread state. Watch for the
  warning after removing or renaming an event.
- An older build can read a thread written by a newer one, and passes over what
  it does not understand.
- `FileSessionStore` and `HpdBaseSessionStore` accept an optional logger.
