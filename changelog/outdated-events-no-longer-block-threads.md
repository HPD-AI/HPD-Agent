# Outdated events no longer block a thread

Before, a stored event whose payload no longer fitted its contract, such as
after a field changed type, stopped its thread from loading.

After, the session store keeps it as `UnrecognizedAgentEvent` with
`DecodeError` set and logs a warning. The event has no effect on messages or
thread state. Events that define a thread still fail.
