# Hosted input takes one path

This pre-1.0 change makes Hosting submit every input the same way: check the input is public, check the session, thread, and named agent exist, make one runtime call, and map its result. Before, Hosting sorted input into work, active control, and session control and handled each differently. It is breaking; there are no aliases.

## Removed and changed

| Before | After |
| --- | --- |
| `InputSubmissionDto.ActiveExecution`, filled by a second read after control input | Removed. Read `/state` for the thread's active execution |
| A client tool result without a `threadExecutionId` returned `400 ThreadExecutionIdRequired` | Accepted. The result is matched by its `clientOperationId` |
| Control input on a missing session or thread reached the runtime and reported `no_active_execution` | `404`, like every other input |
| A client tool result for an operation that had ended made the runtime throw, and Hosting returned `500` | The runtime returns `AgentInputResult.Control` with `NoActiveExecution`; Hosting returns `202` with `no_active_execution` |

A user message that names a `threadExecutionId` still returns `400 ThreadExecutionIdNotAllowed`. Inside the runtime, such a message resumes work the runtime reserved; callers outside it never name one.
