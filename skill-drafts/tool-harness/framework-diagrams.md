# Tool Harness Engineering — Framework Diagrams

Mermaid source for the consolidated framework. These are design and documentation
artifacts for people; the skill itself uses the list/table/step equivalents.

Color key: domain = blue, model-facing = purple, runtime-facing = green,
host-owned = slate, security/guarantees = red, result = dark green.

---

# I. Engineering foundation

## 1. The three pillars

```mermaid
flowchart TD
    THE["Tool Harness Engineering"]
    THE --> D["1. Domain Engineering"]
    THE --> M["2. Model-facing Engineering"]
    THE --> R["3. Runtime-facing Engineering"]
    D --> DU["Usefulness"]
    M --> MU["Usability"]
    R --> RD["Dependability"]
    DU --> P["Production-ready Tool Harness"]
    MU --> P
    RD --> P

    classDef domain fill:#2563eb,color:#fff,stroke:#1d4ed8
    classDef model fill:#7c3aed,color:#fff,stroke:#6d28d9
    classDef runtime fill:#059669,color:#fff,stroke:#047857
    classDef result fill:#166534,color:#fff
    class D,DU domain
    class M,MU model
    class R,RD runtime
    class P result
```

## 2. Domain engineering

Determine what capabilities the harness should provide.

```mermaid
flowchart LR
    DE["Domain Engineering"]

    DE --> A["1. Problem and task analysis"]
    A --> A1["User goals"]
    A --> A2["Representative tasks"]
    A --> A3["Scope and use cases"]

    DE --> B["2. Capability identification"]
    B --> B1["Meaningful operations"]
    B --> B2["Required functionality"]
    B --> B3["Capability coverage"]

    DE --> C["3. Operation semantics, risk and consequences"]
    C --> C1["Reads and mutations"]
    C --> C2["Reversibility"]
    C --> C3["Idempotency"]
    C --> C4["Risk and sensitivity"]
    C --> C5["Duration and preconditions"]
    C --> C6["Side effects and concurrency"]
    C --> C7["Partial failures"]

    DE --> E["4. Entities, resources and relationships"]
    E --> E1["Domain vocabulary"]
    E --> E2["Entities and resources"]
    E --> E3["Relationships"]
    E --> E4["Domain state"]

    DE --> F["5. Constraints and invariants"]
    F --> F1["Business rules"]
    F --> F2["Domain validation"]
    F --> F3["Consistency"]

    DE --> G["6. Capability boundaries and abstraction"]
    G --> G1["Granularity"]
    G --> G2["Operation grouping"]
    G --> G3["Internal vs exposed operations"]
    G --> G4["Deterministic orchestration"]

    DE --> H["7. Success and failure criteria"]
    H --> H1["Expected outcomes"]
    H --> H2["Completion conditions"]
    H --> H3["Failure scenarios"]
    H --> H4["Recovery possibilities"]

    DE --> I["8. External system selection"]
    I --> I1["Libraries"]
    I --> I2["APIs and protocols"]
    I --> I3["External services"]
    I --> I4["Existing implementations"]

    classDef root fill:#2563eb,color:#fff
    class DE root
```

## 3. Operation semantics and engineering consequences

Domain operation characteristics drive model-facing and runtime-facing decisions.

```mermaid
flowchart LR
    OA["Domain Operation Analysis"]

    OA --> MUT["Mutation"]
    OA --> REV["Reversibility"]
    OA --> IDEM["Idempotency"]
    OA --> RISK["Risk"]
    OA --> SENS["Sensitivity"]
    OA --> DUR["Duration"]
    OA --> PRE["Preconditions"]
    OA --> CONC["Concurrency"]
    OA --> PF["Partial failure"]
    OA --> OBS["Observable effects"]

    MUT --> PERM["Permissions"]
    MUT --> STATE["State management"]
    MUT --> SCF["State change feedback"]
    REV --> APPR["Approval requirements"]
    REV --> RECS["Recovery strategy"]
    IDEM --> REPLAY["Replay policy"]
    IDEM --> RETRY["Retry eligibility"]
    RISK --> PAUTH["Permission authority"]
    RISK --> PPOL["Permission policy"]
    SENS --> AUTHZ["Authorization"]
    SENS --> CSENS["Content sensitivity"]
    DUR --> INV["Invocation mode"]
    DUR --> TOUT["Timeout requirements"]
    PRE --> INC["Input contracts"]
    PRE --> VAL["Validation"]
    CONC --> ISO["Isolation"]
    CONC --> SYNC["Synchronization"]
    PF --> RES["Result design"]
    PF --> RGUIDE["Recovery guidance"]
    OBS --> DEV["Domain events"]
    OBS --> MFB["Model feedback"]

    classDef root fill:#2563eb,color:#fff
    class OA root
```

## 4. Model-facing engineering

Design an interface that models can discover, understand and operate.

```mermaid
flowchart LR
    MF["Model-facing Engineering"]

    MF --> CR["1. Capability representation"]
    CR --> CR1["AIFunction"]
    CR --> CR2["AIFunctionAction"]
    CR --> CR3["Per-action policy overrides"]
    CR --> CR4["Skill"]
    CR --> CR5["SubAgent"]
    CR --> CR6["Workflow"]
    CR --> CR7["MCP / OpenAPI"]
    CR --> CR8["ToolKind.Output — terminates run"]

    MF --> CE["2. Contract engineering"]
    CE --> CE1["Tool names and descriptions"]
    CE --> CE2["Typed parameters"]
    CE --> CE3["Parameter guidance"]
    CE --> CE4["Discriminated unions"]
    CE --> CE5["Generated schemas"]
    CE --> CE6["Strict binding"]
    CE --> CE7["Meaningful defaults"]
    CE --> CE8["Contract compatibility"]
    CE --> CE9["Model-visible instruction delivery"]
    CE9 --> CE9a["Tool and parameter descriptions"]
    CE9 --> CE9b["SystemPrompt and skill instructions"]
    CE9 --> CE9c["Verify the generated contract"]
    CE9 --> CE9d["XML docs are never model-visible"]

    MF --> FE["3. Feedback engineering"]
    FE --> FE1["Typed results"]
    FE --> FE2["Operation outcomes"]
    FE --> FE3["State changes"]
    FE --> FE4["Actionable errors"]
    FE --> FE5["Evidence and limitations"]
    FE --> FE6["Recovery guidance"]
    FE --> FE7["Operation notifications"]

    MF --> CX["4. Context engineering"]
    CX --> CX1["Collapse"]
    CX --> CX2["CollapseFunction"]
    CX --> CX3["SystemPrompt"]
    CX --> CX4["Skill instructions"]
    CX --> CX5["Offload"]
    CX --> CX6["Content retrieval"]
    CX --> CX7["Context middleware"]
    CX --> CX8["Per-message-turn visibility lifecycle"]
    CX --> CX9["Host-controlled visibility overrides"]

    MF --> IE["5. Interaction engineering"]
    IE --> IE1["Deterministic orchestration"]
    IE --> IE2["Action grouping"]
    IE --> IE3["Background invocation"]
    IE --> IE4["Reduce redundant calls"]
    IE --> IE5["Reduce polling"]
    IE --> IE6["Minimize reasoning overhead"]
    IE --> IE7["Actionable recovery"]
    IE --> IE8["Collapse recovery — safety net"]

    classDef root fill:#7c3aed,color:#fff
    class MF root
```

## 5. Runtime-facing engineering

Ensure capabilities execute reliably, securely and efficiently within an application.

```mermaid
flowchart LR
    RF["Runtime-facing Engineering"]

    RF --> S["1. Security"]
    S --> S1["RequiresPermission"]
    S --> S2["PermissionAuthority"]
    S --> S3["IPermissionPolicy"]
    S --> S4["Invocation-bound grants"]
    S --> S5["Sandboxing and environment bindings"]
    S --> S6["ISecretResolver"]
    S --> S7["Content sensitivity"]
    S --> S8["Capability escalation"]

    RF --> X["2. Execution"]
    X --> X1["InvocationModePolicy"]
    X --> X2["InvocationModeHandling"]
    X --> X3["FunctionExecutionContext"]
    X --> X4["StartOperationAsync"]
    X --> X5["Operation management"]
    X --> X6["CancellationToken"]

    RF --> SC["3. State, concurrency and resources"]
    SC --> SC1["Constructor injection"]
    SC --> SC2["ToolHarnessDependency"]
    SC --> SC3["ToolHarnessAgentResource"]
    SC --> SC4["MiddlewareState"]
    SC --> SC5["Scoped services"]
    SC --> SC6["Content stores"]
    SC --> SC7["Thread safety and isolation"]
    SC --> SC8["Ownership and disposal"]

    RF --> CI["4. Construction, integration and ownership"]
    CI --> CI1["Registration and activation"]
    CI --> CI2["ToolHarnessRegistry"]
    CI --> CI3["Constructor rules"]
    CI --> CI4["Source generation"]
    CI --> CI5["Packaging and event modules"]
    CI --> CI6["Composition and serialization"]
    CI --> CI7["Native AOT"]
    CI --> CI8["Responsibility boundaries"]
    CI --> CI9["Host integration contract"]

    RF --> RL["5. Reliability"]
    RL --> RL1["Replay policies"]
    RL --> RL2["Host-configured retries"]
    RL --> RL3["Host-configured timeouts"]
    RL --> RL4["Validation"]
    RL --> RL5["Failure handling and recovery"]
    RL --> RL6["Testing"]

    RF --> CF["6. Configuration"]
    CF --> CF1["IConfig and IConfigValidator"]
    CF --> CF2["RunOverridable"]
    CF --> CF3["AgentRunConfig"]
    CF --> CF4["Middleware configuration"]
    CF --> CF5["Precedence and ownership"]
    CF --> CF6["YAML / JSON definitions"]

    RF --> OB["7. Observability"]
    OB --> OB1["AgentEvent, EventFamily, EventType"]
    OB --> OB2["Live events"]
    OB --> OB3["DurableEvent"]
    OB --> OB4["StructEvents"]
    OB --> OB5["Runtime-provided lifecycle events"]

    RF --> EV["8. Evolution and compatibility"]
    EV --> EV1["Activation identities"]
    EV --> EV2["Event discriminators and durable shapes"]
    EV --> EV3["Settings schemas"]
    EV --> EV4["Permission authorities"]
    EV --> EV5["Policy SemanticVersion"]

    RF --> PL["9. Pipeline"]
    PL --> PL1["IAgentMiddleware"]
    PL --> PL2["IToolHarnessMiddleware"]
    PL --> PL3["Eager middleware"]
    PL --> PL4["Expansion-gated middleware"]
    PL --> PL5["Lifecycle hooks"]
    PL --> PL6["Execution-local activation"]
    PL --> PL7["ResultMetadata"]

    RF --> CM["10. Communication"]
    CM --> CM1["RequestAsync"]
    CM --> CM2["Request and response events"]
    CM --> CM3["Host interactions and user participation"]
    CM --> CM4["Operation notifications"]
    CM --> CM5["Request termination"]

    classDef root fill:#059669,color:#fff
    class RF root
```

---

# II. Engineering priorities

## 6. Overall engineering priorities

Safety and correctness are production gates. Compatibility becomes mandatory wherever
existing public or persisted contracts must be preserved.

```mermaid
flowchart TD
    EP["Engineering Priorities"]
    EP --> NN["Non-negotiable guarantees"]
    NN --> SAF["Safety"]
    NN --> COR["Correctness"]
    EP --> PO["Primary objectives"]
    PO --> P1["1. Usefulness"] --> P2["2. Usability"] --> P3["3. Reliability"]
    EP --> OE["Optimization and evolution"]
    OE --> O4["4. Efficiency"] --> O5["5. Composability"] --> O6["6. Maintainability"] --> O7["7. Compatibility and extensibility"]

    classDef mandatory fill:#b91c1c,color:#fff
    classDef primary fill:#2563eb,color:#fff
    classDef opt fill:#059669,color:#fff
    class NN,SAF,COR mandatory
    class PO,P1,P2,P3 primary
    class OE,O4,O5,O6,O7 opt
```

## 7. Engineering doctrine

```mermaid
flowchart LR
    ED["Engineering Doctrine"]
    ED --> D1["1. Domain first"]
    ED --> D2["2. Deterministic guarantees"]
    ED --> D3["3. Model-oriented interfaces"]
    ED --> D4["4. Actionable feedback"]
    ED --> D5["5. Respect runtime ownership"]
    D5 --> D5a["Reuse HPD infrastructure"]
    D5 --> D5b["Do not duplicate runtime responsibilities"]
    D5 --> D5c["Respect host configuration ownership"]
    ED --> D6["6. Explicit resource and state ownership"]
    ED --> D7["7. Justified complexity"]
    ED --> D8["8. Separation of concerns"]
    ED --> D9["9. Progressive disclosure"]
    ED --> D10["10. Composability"]
    ED --> D11["11. Empirical validation"]
    ED --> D12["12. Contract stability"]

    classDef root fill:#2563eb,color:#fff
    class ED root
```

---

# III. HPD infrastructure

## 8. Infrastructure classification

Classified by applicability, not sophistication.

```mermaid
flowchart TD
    INF["HPD Tool Harness Infrastructure"]
    INF --> A["A. Foundational"]
    INF --> B["B. Requirement-dependent"]
    INF --> C["C. Cross-cutting guarantees"]
    A --> A1["Understand universally"]
    B --> B1["Apply when required"]
    C --> C1["Preserve throughout development"]
    A1 --> PR["Production-ready Harness"]
    B1 --> PR
    C1 --> PR

    classDef foundation fill:#2563eb,color:#fff
    classDef conditional fill:#7c3aed,color:#fff
    classDef guarantee fill:#059669,color:#fff
    class A,A1 foundation
    class B,B1 conditional
    class C,C1 guarantee
```

### 8A. Foundational infrastructure

```mermaid
flowchart LR
    FI["Foundational Infrastructure"]
    FI --> F1["1. AIFunction"]
    FI --> F2["2. Tool names and descriptions"]
    FI --> F3["3. Parameter design and typed arguments"]
    FI --> F4["4. Generated schemas and strict binding"]
    FI --> F5["5. Typed results and actionable feedback"]
    FI --> F6["6. Registration and activation"]
    FI --> F7["7. Constructors and source generation"]
    FI --> F8["8. FunctionExecutionContext"]
    FI --> F9["9. Cancellation and error handling"]
    FI --> F10["10. Packaging and composition"]

    classDef root fill:#2563eb,color:#fff
    class FI root
```

### 8B. Requirement-dependent infrastructure

Host-owned configuration (slate) is distinguished from harness implementation and
flows into the host integration contract.

#### Capability and context requirements

```mermaid
flowchart LR
    CC["Capability and Context Requirements"]

    CC --> CAP["Capability requirements"]
    CAP --> c1["Related operations → AIFunctionAction"]
    CAP --> c2["Per-action policies → action overrides"]
    CAP --> c3["Procedural knowledge → Skill"]
    CAP --> c4["Independent reasoning → SubAgent"]
    CAP --> c5["Exposed orchestration → Workflow"]
    CAP --> c6["External tools → MCP / OpenAPI"]
    CAP --> c7["Terminating structured result → ToolKind.Output"]

    CC --> CTX["Context requirements"]
    CTX --> x1["Context-heavy harness → Collapse"]
    CTX --> x2["Context-heavy function → CollapseFunction"]
    CTX --> x3["Specialized instructions → SystemPrompt"]
    CTX --> x4["Large results → Offload"]
    CTX --> x5["Selective retrieval → Content tool"]
    CTX --> x6["Dynamic context → harness middleware"]
    CTX --> h1["Frequently used harness → NeverCollapse (host)"]
    CTX --> h2["Frequently used function → NeverCollapseFunctions (host)"]
    CTX --> h3["Persistent content → WithContentStore (host)"]

    h1 --> HIC["Host Integration Contract"]
    h2 --> HIC
    h3 --> HIC

    classDef root fill:#7c3aed,color:#fff
    classDef host fill:#64748b,color:#fff
    class CC root
    class h1,h2,h3,HIC host
```

#### Execution and integration requirements

```mermaid
flowchart LR
    EI["Execution and Integration Requirements"]

    EI --> EX["Execution requirements"]
    EX --> e1["Long-running work → background invocation"]
    EX --> e2["Runtime-managed execution → Runtime handling"]
    EX --> e3["Partial or tool-controlled background work → ToolBody"]
    EX --> e4["Custom operation → StartOperationAsync"]
    EX --> e5["Safe repetition → Idempotent replay declaration"]
    EX --> eh1["Transient failure → WithRetry (host)"]
    EX --> eh2["Execution limits → WithFunctionTimeout (host)"]

    EI --> IN["Integration requirements"]
    IN --> i1["Custom behavior → IConfig"]
    IN --> i2["Configuration constraints → IConfigValidator"]
    IN --> i3["Per-run settings → RunOverridable"]
    IN --> i4["External services → constructor injection"]
    IN --> i5["Library defaults → ToolHarnessDependency"]
    IN --> i6["Shared resources → ToolHarnessAgentResource"]
    IN --> i7["Input-local services → scoped services"]
    IN --> i8["Cross-input state → MiddlewareState"]
    IN --> i9["Credentials → ISecretResolver"]
    IN --> ih1["Registration overrides → UseDependency (host)"]
    IN --> ih2["Service registration (host)"]
    IN --> ih3["Secret sources (host)"]
    IN --> ih4["AgentRunConfig values (caller)"]

    eh1 --> HIC["Host Integration Contract"]
    eh2 --> HIC
    ih1 --> HIC
    ih2 --> HIC
    ih3 --> HIC
    ih4 --> HIC

    classDef root fill:#7c3aed,color:#fff
    classDef host fill:#64748b,color:#fff
    class EI root
    class eh1,eh2,ih1,ih2,ih3,ih4,HIC host
```

#### Security and pipeline requirements

```mermaid
flowchart LR
    SP["Security and Pipeline Requirements"]

    SP --> SEC["Security requirements"]
    SEC --> s1["Sensitive operations → RequiresPermission"]
    SEC --> s2["Distinct risks → PermissionAuthority"]
    SEC --> s3["Argument-dependent risk → IPermissionPolicy"]
    SEC --> s4["Reusable approvals → session or validated rules"]
    SEC --> s5["Workspace access → RuntimeWorkspaceBinding"]
    SEC --> s6["Process execution → RuntimeProcessExecutionBinding"]
    SEC --> s7["Boundary exceptions → capability permissions"]
    SEC --> s8["Protected output → content sensitivity"]
    SEC --> s9["Escalation helper is internal → build request manually"]
    SEC --> sh1["WithPermissions (host)"]
    SEC --> sh2["WithSandbox (host)"]
    SEC --> sh3["Sandbox escape policy (host)"]

    SP --> PIP["Pipeline requirements"]
    PIP --> p1["Cross-cutting behavior → harness middleware"]
    PIP --> p2["Always-required behavior → eager middleware"]
    PIP --> p3["Expansion-only behavior → expansion-gated middleware"]
    PIP --> p4["Customizable middleware → middleware configuration"]
    PIP --> p5["Per-call middleware data → ResultMetadata"]
    PIP --> p6["Security must not depend on expansion"]
    PIP --> ph1["Application-specific behavior → IAgentMiddleware (host)"]

    sh1 --> HIC["Host Integration Contract"]
    sh2 --> HIC
    sh3 --> HIC
    ph1 --> HIC

    classDef root fill:#7c3aed,color:#fff
    classDef host fill:#64748b,color:#fff
    classDef security fill:#b91c1c,color:#fff
    class SP root
    class sh1,sh2,sh3,ph1,HIC host
    class s9,p6 security
```

#### Observability and communication requirements

```mermaid
flowchart LR
    OC["Observability and Communication Requirements"]

    OC --> OBS["Observability requirements"]
    OBS --> o1["Domain changes → custom domain events"]
    OBS --> o2["Temporary progress → live events"]
    OBS --> o3["Historical reconstruction → DurableEvent"]
    OBS --> o4["Essential durability → Required durable events"]
    OBS --> o5["High-frequency telemetry → StructEvents"]
    OBS --> o6["Do not duplicate runtime lifecycle events"]
    OBS --> o7["Generated event module"]
    OBS --> oh1["Explicit composition selection (host, only with multiple applications)"]
    OBS --> oh2["Persistence infrastructure (host)"]

    OC --> COM["Communication requirements"]
    COM --> m1["User participation → RequestAsync"]
    COM --> m2["Host action → bidirectional events"]
    COM --> m3["Background completion → operation notifications"]
    COM --> m4["Request termination → runtime request lifecycle"]
    COM --> mh1["Request presentation and response handling (host)"]

    oh1 --> HIC["Host Integration Contract"]
    oh2 --> HIC
    mh1 --> HIC

    classDef root fill:#7c3aed,color:#fff
    classDef host fill:#64748b,color:#fff
    class OC root
    class oh1,oh2,mh1,HIC host
```

### 8C. Cross-cutting guarantees

```mermaid
flowchart LR
    CG["Cross-cutting Guarantees"]
    CG --> G1["1. Safety"]
    G1 --> G1a["Deterministic enforcement"]
    G1 --> G1b["Authorization and isolation"]
    CG --> G2["2. Correctness"]
    G2 --> G2a["Domain invariants"]
    G2 --> G2b["Execution invariants"]
    CG --> G3["3. State and concurrency integrity"]
    G3 --> G3a["Session isolation"]
    G3 --> G3b["Thread safety"]
    G3 --> G3c["No unintended shared state"]
    CG --> G4["4. Validation and testing"]
    G4 --> G4a["Software correctness"]
    G4 --> G4b["Model effectiveness"]
    G4 --> G4c["Host integration"]
    CG --> G5["5. Lifecycle and ownership"]
    G5 --> G5a["Creation"]
    G5 --> G5b["Ownership"]
    G5 --> G5c["Disposal"]
    CG --> G6["6. Composability"]
    G6 --> G6a["Runtime boundaries"]
    G6 --> G6b["Application boundaries"]
    G6 --> G6c["Harness coexistence"]
    CG --> G7["7. Versioning and compatibility"]
    G7 --> G7a["Public contracts"]
    G7 --> G7b["Persisted schemas"]
    G7 --> G7c["Policy evolution"]
    CG --> G8["8. Maintainability"]
    G8 --> G8a["Separation of concerns"]
    G8 --> G8b["Justified complexity"]
    G8 --> G8c["Infrastructure reuse"]

    classDef root fill:#059669,color:#fff
    class CG root
```

---

# IV. Responsibility ownership

## 9. Responsibility boundaries

```mermaid
flowchart TD
    subgraph SYS["Agent System"]
        MODEL["Model"]
        HARN["Tool Harness"]
        DEF["Agent Definition"]
        RT["Agent Runtime"]
        APP["Application / Caller"]
        ENV["Environment Provider"]
        EXT["External Domain System"]
    end

    MODEL --- M1["Reasoning, capability selection, task-level decisions"]
    HARN --- H1["Domain implementation, model-facing contracts, requirement declarations, domain-specific policies"]
    DEF --- DF1["Agent configuration, visibility policies, retry and timeout policies"]
    RT --- R1["Execution lifecycle, permission enforcement, event delivery and journaling, background operations, managed resource lifetimes"]
    APP --- A1["Runtime composition, dependency and secret sources, security posture, environment selection, per-run configuration, application UI"]
    ENV --- E1["Environmental execution, isolation enforcement"]
    EXT --- X1["Underlying operations, domain data, system-of-record guarantees"]

    classDef model fill:#7c3aed,color:#fff
    classDef harness fill:#2563eb,color:#fff
    classDef runtime fill:#059669,color:#fff
    classDef external fill:#64748b,color:#fff
    class MODEL model
    class HARN harness
    class DEF,RT,APP runtime
    class ENV,EXT external
```

## 10. Declaration, configuration and enforcement

The harness declares and implements. The host configures. The runtime and providers
realize and enforce.

```mermaid
flowchart LR
    subgraph H["Harness declares"]
        h1["Replay safety"]
        h2["Permission requirements"]
        h3["Collapse boundaries"]
        h4["Settings and defaults"]
        h5["Secret names"]
        h6["Dependency contracts"]
        h7["Environment requirements"]
        h8["Domain events"]
        h9["Invocation policies"]
        h10["Offloaded result members"]
    end

    subgraph C["Agent / Host configures"]
        c1["Retry and timeout policies"]
        c2["WithPermissions and approval posture"]
        c3["CollapsingConfig"]
        c4["Configuration and run overrides"]
        c5["Secret sources"]
        c6["DI and UseDependency"]
        c7["WithSandbox"]
        c8["Event composition selection (conditional)"]
        c9["Session and operation infrastructure"]
        c10["Content store configuration"]
    end

    subgraph R["Runtime / Provider realizes"]
        r1["Eligible retries and timeouts"]
        r2["Permission enforcement"]
        r3["Capability visibility"]
        r4["Effective settings"]
        r5["Secret resolution"]
        r6["Dependency activation"]
        r7["Environment bindings and isolation"]
        r8["Event composition, delivery and journaling"]
        r9["Operation lifecycle"]
        r10["Content storage and retrieval"]
    end

    h1 --> c1 --> r1
    h2 --> c2 --> r2
    h3 --> c3 --> r3
    h4 --> c4 --> r4
    h5 --> c5 --> r5
    h6 --> c6 --> r6
    h7 --> c7 --> r7
    h8 --> c8 --> r8
    h9 --> c9 --> r9
    h10 --> c10 --> r10

    classDef harness fill:#2563eb,color:#fff
    classDef host fill:#7c3aed,color:#fff
    classDef runtime fill:#059669,color:#fff
    class h1,h2,h3,h4,h5,h6,h7,h8,h9,h10 harness
    class c1,c2,c3,c4,c5,c6,c7,c8,c9,c10 host
    class r1,r2,r3,r4,r5,r6,r7,r8,r9,r10 runtime
```

## 11. Information consumers

Route information by its intended consumer.

```mermaid
flowchart LR
    TH["Tool Harness"]
    TH -->|"Tool definitions and instructions"| MOD["Model"]
    TH -->|"Tool results"| MOD
    TH -->|"Content references"| MOD
    TH -->|"Operation notifications"| MOD
    TH -->|"Content bodies"| ACC["Authorized content consumers"]
    TH -->|"Domain events"| SUB["Application and event subscribers"]
    TH -->|"ResultMetadata"| MW["Middleware"]
    TH -->|"Bidirectional requests"| USR["User or host"]
    USR -->|"Correlated response"| TH
    TH -->|"Integration contract"| DEV["Application developer"]

    classDef harness fill:#2563eb,color:#fff
    classDef model fill:#7c3aed,color:#fff
    classDef runtime fill:#059669,color:#fff
    classDef external fill:#64748b,color:#fff
    class TH harness
    class MOD model
    class ACC,SUB,MW runtime
    class USR,DEV external
```

## 12. Runtime infrastructure duplication rules

Does not prohibit legitimate domain services, dependency-level retries or
resource-managed workers; it prohibits duplicating responsibilities HPD owns.

```mermaid
flowchart LR
    RO["Respect Runtime Ownership"]

    RO --> L["Tool lifecycle"]
    L --> La["Avoid: duplicate lifecycle events"]
    L --> Lu["Use: HPD lifecycle events"]

    RO --> AZ["Authorization"]
    AZ --> AZa["Avoid: custom permission middleware"]
    AZ --> AZu["Use: permission declarations and policies"]

    RO --> BG["Background execution"]
    BG --> BGa["Avoid: unmanaged fire-and-forget"]
    BG --> BGu["Use: runtime-owned operations"]

    RO --> RT["Function retries"]
    RT --> RTa["Avoid: invocation retry loops"]
    RT --> RTu["Use: replay policy and host retries"]

    RO --> EV["Event delivery"]
    EV --> EVa["Avoid: separate event bus"]
    EV --> EVu["Use: HPD events"]

    RO --> RC["Request correlation"]
    RC --> RCa["Avoid: custom request tracking"]
    RC --> RCu["Use: bidirectional requests"]

    RO --> OF["Output offloading"]
    OF --> OFa["Avoid: separate conversational content system"]
    OF --> OFu["Use: HPD content infrastructure"]

    RO --> IS["Execution isolation"]
    IS --> ISa["Avoid: bypassing the runtime environment"]
    IS --> ISu["Use: runtime environment bindings"]

    classDef avoid fill:#b91c1c,color:#fff
    classDef use fill:#059669,color:#fff
    class La,AZa,BGa,RTa,EVa,RCa,OFa,ISa avoid
    class Lu,AZu,BGu,RTu,EVu,RCu,OFu,ISu use
```

---

# V. Lifecycle, integration and evolution

## 13. State, concurrency and resource lifetimes

The registry and isolated session state are illustrative patterns for stateful
harnesses, not requirements for every harness.

```mermaid
flowchart TD
    subgraph AGENT["Built Agent Lifetime"]
        HI["Shared Harness Instance"]
        AR["Agent-owned Resources"]
        REG["Thread-safe Resource Registry"]
        AR --> REG
        REG --> SA["Isolated Session A State"]
        REG --> SB["Isolated Session B State"]

        subgraph INA["Accepted Input A"]
            MWA["Input-local Harness Middleware"]
            SSA["Input-local Service Scope"]
            FA1["Function Invocation A1"] --> LA1["Invocation-local state"]
            FA2["Function Invocation A2"] --> LA2["Invocation-local state"]
        end

        subgraph INB["Accepted Input B"]
            MWB["Input-local Harness Middleware"]
            SSB["Input-local Service Scope"]
            FB1["Function Invocation B1"] --> LB1["Invocation-local state"]
            FB2["Function Invocation B2"] --> LB2["Invocation-local state"]
        end

        HI --> FA1
        HI --> FA2
        HI --> FB1
        HI --> FB2
    end

    classDef shared fill:#2563eb,color:#fff
    classDef execution fill:#7c3aed,color:#fff
    classDef resource fill:#059669,color:#fff
    class HI,AR,REG shared
    class MWA,SSA,FA1,FA2,MWB,SSB,FB1,FB2 execution
    class SA,SB,LA1,LA2,LB1,LB2 resource
```

## 14. Collapse and middleware lifecycle

Message-turn visibility and input-local middleware have distinct lifetimes.

```mermaid
flowchart TD
    IN["New accepted input"] --> EAG["Activate eager harness middleware"]
    EAG --> TURN["Begin message turn"]
    TURN --> COL{"Collapsing enabled?"}
    COL -->|Yes| SHOWC["Expose collapsed containers and visible capabilities"]
    COL -->|No| SHOWD["Expose capabilities directly"]
    SHOWC --> IT["Model iteration"]
    SHOWD --> IT
    IT --> SEL{"Selected operation?"}
    SEL -->|Expand harness| GATED["Activate expansion-gated middleware"]
    GATED --> INSTR["Inject harness SystemPrompt"]
    INSTR --> MEMB["Expose member capabilities"]
    MEMB --> IT
    SEL -->|Expand function| FULL["Expose full function schema"]
    FULL --> IT
    SEL -->|Execute function| EXEC["Execute selected capability"]
    EXEC --> IT
    SEL -->|Complete turn| ENDT["End message turn"]
    ENDT --> CLR["Clear expansion state and injected instructions"]
    CLR --> DONE{"Accepted input complete?"}
    DONE -->|No| TURN
    DONE -->|Yes| DEACT["Deactivate and dispose input-local middleware"]
    DEACT --> NEXT["Next accepted input starts fresh"]

    N1["Authorization must not depend on expansion"]
    N2["Expansion-gated middleware never activates when collapsing is disabled"]
    EAG -.- N1
    SHOWD -.- N2

    classDef security fill:#b91c1c,color:#fff
    classDef active fill:#2563eb,color:#fff
    classDef cleanup fill:#059669,color:#fff
    class N1,N2 security
    class EAG,GATED,INSTR,MEMB,FULL,EXEC active
    class CLR,DEACT cleanup
```

| Lifecycle boundary | Cleanup |
|---|---|
| Function invocation | Invocation-local state and owned resources |
| End of message turn | Collapse expansions and injected instructions |
| End of accepted input | Input-local middleware and service scope |
| Built agent disposal | Harness instances and HPD-owned agent resources |

## 15. Evolution and compatibility contracts

```mermaid
flowchart LR
    EC["Evolution and Compatibility"]

    EC --> MC["Model-facing contracts"]
    MC --> MC1["Tool names"]
    MC --> MC2["Descriptions and semantics"]
    MC --> MC3["Argument schemas"]
    MC --> MC4["Action discriminators"]
    MC --> MC5["Result schemas"]

    EC --> RC["Runtime contracts"]
    RC --> RC1["Activation identity: Assembly:Namespace:Name"]
    RC --> RC2["Settings schemas"]
    RC --> RC3["Stored agent definitions"]

    EC --> EVC["Event contracts"]
    EVC --> EV1["EventType discriminators"]
    EVC --> EV2["Event family identities"]
    EVC --> EV3["Durable event shapes"]

    EC --> SC["Security contracts"]
    SC --> SC1["Permission authorities"]
    SC --> SC2["Policy identities"]
    SC --> SC3["Policy SemanticVersion"]

    MC1 & MC3 & RC1 & EV1 & EV3 & SC1 --> CE["Compatible evolution"]

    classDef root fill:#059669,color:#fff
    class EC root
```

## 16. Host integration contract

Every production-ready harness communicates its integration requirements.

```mermaid
flowchart LR
    HIC["Host Integration Contract"]

    HIC --> K1["1. Security prerequisites"]
    K1 --> K1a["Required builder calls"]
    K1 --> K1b["Permission authorities and policies"]
    K1 --> K1c["Security assumptions"]

    HIC --> K2["2. Environment prerequisites"]
    K2 --> K2a["Sandbox requirements"]
    K2 --> K2b["Filesystem and process capabilities"]
    K2 --> K2c["Network and terminal capabilities"]

    HIC --> K3["3. Registration and composition"]
    K3 --> K3a["Harness registration"]
    K3 --> K3b["Source generation"]
    K3 --> K3c["Generated event modules"]
    K3 --> K3d["Explicit composition selection (only with multiple applications)"]

    HIC --> K4["4. Dependencies"]
    K4 --> K4a["Required and optional services"]
    K4 --> K4b["Default implementations"]
    K4 --> K4c["Ownership"]

    HIC --> K5["5. Secrets"]
    K5 --> K5a["Secret names"]
    K5 --> K5b["Resolution requirements"]

    HIC --> K6["6. Configuration"]
    K6 --> K6a["Settings and defaults"]
    K6 --> K6b["Validation"]
    K6 --> K6c["Programmatic configuration"]
    K6 --> K6d["YAML / JSON agent definitions"]
    K6 --> K6e["Activation identity: Assembly:Namespace:Name"]
    K6 --> K6f["Permitted per-run overrides"]
    K6 --> K6g["Configuration precedence"]

    HIC --> K7["7. Resources and storage"]
    K7 --> K7a["Resource lifetimes"]
    K7 --> K7b["Content stores"]
    K7 --> K7c["Persistence"]

    HIC --> K8["8. Execution policies"]
    K8 --> K8a["Retry recommendations"]
    K8 --> K8b["Timeout recommendations"]
    K8 --> K8c["Operation requirements"]

    HIC --> K9["9. Events and communication"]
    K9 --> K9a["Event subscriptions"]
    K9 --> K9b["Requests and responses"]

    HIC --> K10["10. Model context"]
    K10 --> K10a["Collapsing recommendations"]
    K10 --> K10b["NeverCollapse"]
    K10 --> K10c["NeverCollapseFunctions"]

    HIC --> K11["11. Compatibility"]
    K11 --> K11a["Public identities"]
    K11 --> K11b["Schema commitments"]
    K11 --> K11c["Version commitments"]

    classDef root fill:#2563eb,color:#fff
    class HIC root
```

### Integration requirement classification

```mermaid
flowchart TD
    IR["Integration requirement"] --> Q1{"Necessary for safe or correct operation?"}
    Q1 -->|Yes, universally| REQ["Required"]
    Q1 -->|Only in specific scenarios| CON["Conditional"]
    Q1 -->|No| Q2{"Improves effectiveness or efficiency?"}
    Q2 -->|Yes| REC["Recommended"]
    Q2 -->|No, enables additional behavior| OPT["Optional"]

    classDef required fill:#b91c1c,color:#fff
    classDef conditional fill:#7c3aed,color:#fff
    classDef recommended fill:#2563eb,color:#fff
    class REQ required
    class CON conditional
    class REC recommended
```

---

# VI. Teaching and validation

## 17. Teaching priorities

```mermaid
flowchart LR
    K["Tool Harness Engineering Knowledge"]

    K --> INT["Internalize"]
    INT --> t1["1. Three engineering pillars"]
    INT --> t2["2. Engineering doctrine"]

    K --> MAS["Master"]
    MAS --> t3["3. Domain and capability analysis"]
    MAS --> t4["4. Operation semantics and risk"]
    MAS --> t5["5. Contract and feedback design"]
    MAS --> t6["6. Security and execution boundaries"]
    MAS --> t7["7. Responsibility ownership"]
    MAS --> t8["8. State, concurrency and lifetimes"]
    MAS --> t9["9. Foundational HPD infrastructure"]
    MAS --> t10["10. Requirement-driven mechanism selection"]
    MAS --> t11["11. Context and interaction optimization"]
    MAS --> t12["12. Production-readiness validation"]

    K --> APL["Understand and apply"]
    APL --> t13["13. Versioning and compatibility"]

    K --> REC["Recognize when applicable"]
    REC --> t14["14. Conditional HPD mechanisms"]
    REC --> t15["15. Framework recovery mechanisms and limitations"]

    K --> CON["Consult when needed"]
    CON --> t16["16. Detailed APIs and implementation rules"]
    CON --> t17["17. Compiler diagnostics"]
    CON --> t18["18. Specialized implementation patterns"]

    classDef internal fill:#1d4ed8,color:#fff
    classDef master fill:#2563eb,color:#fff
    classDef apply fill:#7c3aed,color:#fff
    classDef recognize fill:#059669,color:#fff
    classDef reference fill:#64748b,color:#fff
    class INT internal
    class MAS master
    class APL apply
    class REC recognize
    class CON reference
```

## 18. Production-readiness validation

Compilation and source-generation validation are prerequisites to testing.

```mermaid
flowchart TD
    PRV["Production-readiness Validation"]

    PRV --> GATE["Compilation prerequisites"]
    GATE --> g1["Successful compilation and source generation"]
    GATE --> g2["No HPDHIN* errors — construction and dependencies"]
    GATE --> g3["No HPD070 errors — action contracts"]
    GATE --> g4["No HPD071 errors — permission contracts"]
    GATE --> g5["No HPDCFG* errors — configuration"]
    GATE --> g6["No HPDAEVT* errors — event contracts"]
    GATE --> g7["No HPDAG0214 errors — duplicate middleware"]
    GATE --> g8["No other generator errors; relevant warnings reviewed"]

    GATE --> TP["Testing priorities"]
    TP --> T1["1. Security tests"] --> T2["2. Domain tests"] --> T3["3. Contract and binding tests"]
    T3 --> T4["4. Model evaluations"] --> T5["5. Host and runtime integration tests"]
    T5 --> T6["6. Execution tests"] --> T7["7. Concurrency tests"] --> T8["8. Resource tests"]
    T8 --> T9["9. Failure and recovery tests"] --> T10["10. Configuration tests"]
    T10 --> T11["11. Composition tests"] --> T12["12. Event tests"]
    T12 --> T13["13. Compatibility tests"] --> T14["14. Efficiency evaluations"]

    classDef gate fill:#b91c1c,color:#fff
    classDef root fill:#2563eb,color:#fff
    class GATE gate
    class PRV root
```

## 19. Host and runtime integration testing

No public scripted chat client ships with HPD; the harness provides its own
scripted `IChatClient`.

```mermaid
flowchart TD
    C["Host integration contract"] --> B1["Construct a real AgentRuntimeBuilder"]
    B1 --> B2["Register harness and generated composition"]
    B2 --> B3["Configure required dependencies and settings"]
    B3 --> Q1{"Governed operations?"}
    Q1 -->|Yes| P["Enable WithPermissions"]
    Q1 -->|No| Q2
    P --> Q2{"Sandbox-governed operations?"}
    Q2 -->|Yes| S["Configure WithSandbox"]
    Q2 -->|No| B4
    S --> B4["Configure remaining required infrastructure"]
    B4 --> B5["Build runtime and agent"]
    B5 --> B6["Drive with a scripted chat client"]
    B6 --> V1["Validate generated schemas and binding"]
    V1 --> V2["Validate execution and permissions"]
    V2 --> V3["Validate events and operations"]
    V3 --> V4["Validate middleware and resource lifecycle"]
    V4 --> V5["Validate configuration and isolation"]
    V5 --> Q3{"Integration contract satisfied?"}
    Q3 -->|Yes| OK["Runtime integration validated"]
    Q3 -->|No| FIX["Correct implementation or integration contract"]
    FIX --> B1

    classDef result fill:#059669,color:#fff
    class OK result
```

## 20. Model evaluation priorities

Model evaluations can use `HPD-Agent.Evaluations`.

```mermaid
flowchart LR
    ME["Model Effectiveness"]
    ME --> m1["1. Task success rate"] --> q1["Capability usefulness"]
    ME --> m2["2. Correct capability selection"] --> q2["Discoverability and comprehension"]
    ME --> m3["3. Valid invocation rate"] --> q3["Contract quality"]
    ME --> m4["4. Recovery success rate"] --> q4["Feedback quality"]
    ME --> m5["5. Unnecessary tool calls"] --> q5["Interaction efficiency"]
    ME --> m6["6. Context and token consumption"] --> q6["Context efficiency"]
    ME --> m7["7. Task completion latency"] --> q7["Overall efficiency"]

    classDef root fill:#7c3aed,color:#fff
    class ME root
```

---

# VII. Applying the methodology

## 21. Engineering decision methodology

```mermaid
flowchart TD
    S1["1. Engineering requirement: what problem needs solving?"]
    S1 --> S2["2. Engineering decision: what behavior or guarantee is necessary?"]
    S2 --> S3["3. HPD mechanism selection: what infrastructure supports it?"]
    S3 --> S4["4. Responsibility ownership: who declares, configures, implements, enforces?"]
    S4 --> S5["5. Validation: how do we verify it works?"]
    S5 --> Q{"Requirement satisfied?"}
    Q -->|Yes| OK["Validated engineering decision"]
    Q -->|No| S2

    classDef stage fill:#2563eb,color:#fff
    classDef ownership fill:#7c3aed,color:#fff
    classDef result fill:#059669,color:#fff
    class S1,S2,S3,S5 stage
    class S4 ownership
    class OK result
```

## 22. Relationship between the three pillars

```mermaid
flowchart LR
    subgraph D["Domain Engineering"]
        d1["Capability identification"]
        d2["Operation semantics and risk"]
        d3["Domain state"]
        d4["Success and failure criteria"]
    end

    subgraph M["Model-facing Engineering"]
        m1["Capability representation and contract design"]
        m2["Context representation"]
        m3["Feedback and recovery guidance"]
    end

    subgraph R["Runtime-facing Engineering"]
        r1["Permission policies"]
        r2["Replay and retry policies"]
        r3["Invocation modes"]
        r4["State and resource ownership"]
        r5["Concurrency and isolation"]
        r6["Reliability, recovery and observability"]
    end

    d1 --> m1
    d2 --> r1
    d2 --> r2
    d2 --> r3
    d3 --> r4
    d3 --> r5
    d4 --> m3
    d4 --> r6
    m1 --> m2

    D --> SEL["Requirement-driven HPD mechanism selection"]
    M --> SEL
    R --> SEL
    SEL --> OWN["Responsibility ownership"]
    OWN --> o1["Harness declares and implements"]
    OWN --> o2["Agent and host configure"]
    OWN --> o3["Runtime and providers enforce"]
    o1 --> OUT["Integrated Tool Harness"]
    o2 --> OUT
    o3 --> OUT

    classDef domain fill:#2563eb,color:#fff
    classDef model fill:#7c3aed,color:#fff
    classDef runtime fill:#059669,color:#fff
    class d1,d2,d3,d4 domain
    class m1,m2,m3 model
    class r1,r2,r3,r4,r5,r6 runtime
```

## 23. Production-ready harness deliverables

Engineering outcomes, not necessarily seven documents; depth is proportional to
the harness's complexity.

```mermaid
flowchart LR
    PD["Production-ready Harness Deliverables"]
    PD --> d1["1. Domain and capability design — purpose, scope, capabilities"]
    PD --> d2["2. Operation semantics and risk analysis — consequences and execution requirements"]
    PD --> d3["3. Model-facing contracts — functions, schemas, instructions, results"]
    PD --> d4["4. Harness implementation — domain logic and HPD integration"]
    PD --> d5["5. Host integration contract — application and runtime requirements"]
    PD --> d6["6. Validation suite — domain, model and runtime validation"]
    PD --> d7["7. Compatibility documentation — public contracts and evolution commitments"]

    classDef root fill:#2563eb,color:#fff
    class PD root
```

---

# VIII. Complete engineering methodology

## 24. Master diagram

```mermaid
flowchart TD
    REQ["Harness requirements"] --> DE["1. Domain engineering: problems, capabilities, semantics and risk, constraints, boundaries"]
    DE --> MF["2. Model-facing engineering"]
    DE --> RF["3. Runtime-facing engineering"]

    subgraph MFD["Model-facing design"]
        mf1["Capability representation"]
        mf2["Contract engineering"]
        mf3["Feedback engineering"]
        mf4["Context engineering"]
        mf5["Interaction engineering"]
    end

    subgraph RFD["Runtime-facing design"]
        rf1["Security"]
        rf2["Execution"]
        rf3["State, concurrency and resources"]
        rf4["Construction, integration and ownership"]
        rf5["Reliability"]
        rf6["Configuration"]
        rf7["Observability"]
        rf8["Evolution and compatibility"]
        rf9["Pipeline"]
        rf10["Communication"]
    end

    MF --> MFD
    RF --> RFD
    MFD --> SEL["Requirement-driven mechanism selection"]
    RFD --> SEL
    SEL --> FND["Foundational HPD infrastructure"]
    SEL --> RDP["Requirement-dependent HPD infrastructure"]
    FND --> OWN["Responsibility ownership"]
    RDP --> OWN
    OWN --> o1["Harness declarations and domain implementation"]
    OWN --> o2["Agent-specific configuration"]
    OWN --> o3["Runtime infrastructure and enforcement"]
    OWN --> o4["Application and environment requirements"]
    o1 --> IMP["Implementation"]
    o2 --> HIC["Host integration contract"]
    o3 --> IMP
    o4 --> HIC
    GUA["Cross-cutting guarantees"] -.-> IMP
    GUA -.-> HIC
    IMP --> VAL["Production-readiness validation"]
    HIC --> VAL
    VAL --> v0["Compilation and source-generation validation"]
    v0 --> v1["Domain correctness"]
    v0 --> v2["Model effectiveness"]
    v0 --> v3["Runtime dependability"]
    v0 --> v4["Host integration correctness"]
    v0 --> v5["Contract compatibility"]
    v1 & v2 & v3 & v4 & v5 --> Q{"Safety, correctness and requirements satisfied?"}
    Q -->|Yes| PR["Production-ready Tool Harness"]
    Q -->|No| DEF["Identify engineering deficiencies"]
    DEF --> REQ

    classDef domain fill:#2563eb,color:#fff
    classDef model fill:#7c3aed,color:#fff
    classDef runtime fill:#059669,color:#fff
    classDef guarantees fill:#b91c1c,color:#fff
    classDef integration fill:#0369a1,color:#fff
    classDef result fill:#166534,color:#fff
    class DE domain
    class MF model
    class RF runtime
    class GUA guarantees
    class HIC integration
    class PR result
```

## 25. Final conceptual foundation

```mermaid
flowchart TD
    DOC["Engineering doctrine"] --> PIL["Three engineering pillars"]
    PIL --> p1["Domain — Usefulness"]
    PIL --> p2["Model-facing — Usability"]
    PIL --> p3["Runtime-facing — Dependability"]
    p1 & p2 & p3 --> REQ["Engineering requirements"]
    REQ --> SEL["Requirement-driven HPD mechanism selection"]
    SEL --> OWN["Responsibility ownership"]
    OWN --> IMP["Harness implementation"]
    OWN --> HIC["Host integration contract"]
    IMP --> VAL["Production-readiness validation"]
    HIC --> VAL
    GUA["Cross-cutting guarantees"] -.-> IMP
    GUA -.-> HIC
    GUA -.-> VAL
    VAL --> Q{"Validated?"}
    Q -->|Yes| PR["Production-ready Tool Harness"]
    Q -->|No| REQ

    classDef doctrine fill:#1e293b,color:#fff
    classDef domain fill:#2563eb,color:#fff
    classDef model fill:#7c3aed,color:#fff
    classDef runtime fill:#059669,color:#fff
    classDef guarantee fill:#b91c1c,color:#fff
    classDef result fill:#166534,color:#fff
    class DOC doctrine
    class p1 domain
    class p2 model
    class p3 runtime
    class GUA guarantee
    class PR result
```

## 26. Framework knowledge status

```mermaid
flowchart LR
    FK["HPD framework knowledge"]

    FK --> RES["Resolved"]
    RES --> r1["Description sources: AIDescription > Description > AIFunction.Description; record properties read only Description; XML docs never read"]
    RES --> r2["ToolBody handling: worked example, one operation per call, replay of committed outcome"]
    RES --> r3["WithEventApplicationIdentity: only needed with multiple application compositions"]
    RES --> r4["Model evaluation infrastructure: HPD-Agent.Evaluations"]

    FK --> GAP["Confirmed framework gaps"]
    GAP --> g1["Sandbox escalation helper is internal: build the request manually"]
    GAP --> g2["No shipped scripted chat client: harness tests provide their own"]

    FK --> OPEN["Open research"]
    OPEN --> o1["Client tools: capability representation, communication and execution"]
    OPEN --> o2["Native AOT and the complete generator diagnostics list"]

    classDef resolved fill:#059669,color:#fff
    classDef gap fill:#b91c1c,color:#fff
    classDef open fill:#64748b,color:#fff
    class RES,r1,r2,r3,r4 resolved
    class GAP,g1,g2 gap
    class OPEN,o1,o2 open
```
