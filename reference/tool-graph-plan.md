# ToolGraph Plan Reference

This page describes the plan the model sends to `execute_tool_graph`, the result it gets back, and the errors a plan check can return. Read it when you debug a plan from a log, or when you write a host function. To turn ToolGraph on and set its limits, see [ToolGraph](../guides/tools/tool-graph.md).

## Plan

A plan is a JSON object:

| Field | Type | Meaning |
| --- | --- | --- |
| `steps` | list of steps | Required. The steps of the plan. |
| `maxConcurrency` | integer | Optional. The most steps that run at once. It can only lower the agent's `MaxConcurrency`. |
| `timeout` | duration | Optional. A time limit for the whole plan. It can only lower the agent's `Timeout`. Without it a plan gets 5 minutes, or the agent's `Timeout` if that is lower. |

A duration is a positive number and a unit: `500ms`, `90s`, `2m` or `1h`.

With `AllowBackground` on, the model wraps the plan: `{ "arguments": <plan>, "invocation": { "mode": "background" } }`. A bare plan without `arguments` is refused with `invalid_invocation_envelope`. The envelope is not part of the plan. See [Background Plans](../guides/tools/tool-graph.md#background-plans).

## Steps

Each step has exactly one key that says what kind of step it is.

| Kind | Key | What it does |
| --- | --- | --- |
| Call | `call` | Calls one tool. |
| Data | `from` | Filters, sorts, reshapes or aggregates a list from earlier results. No tool runs. |
| Value | `value` | Computes one value from an expression. |
| Group | `steps` | Treats several steps as one unit. |
| Choose | `choose` | Runs the steps of the first branch whose condition holds. |

### Fields Of Every Step

| Field | Meaning |
| --- | --- |
| `id` | A name for the step, used by references, `after` and the result. Letters, digits and underscore. It may not be `item`, `upstream`, `value` or `literal`. It must be unique in the plan. Required only if something refers to the step. |
| `after` | Step ids that must finish first, without passing data. |
| `when` | A condition. The step is skipped unless it is true. |
| `show` | `true` for the whole result of the step, or a list of paths into it. Without `show` the result lists the step's status only. On a list result, paths select fields of each item. |

### Call Step

```json
{ "id": "open", "call": "SearchIssues", "args": { "query": "login" } }
```

`call` is the exact name of an available tool. `args` are the tool's own arguments. A string that is exactly one reference passes the value with its type. A reference inside other text is inserted as text. See [References And Templates](#references-and-templates).

A tool that takes one object needs that object in `args`: `{"request": {"action": "move"}}`. If its fields are written directly in `args`, the plan is refused with a corrected plan attached.

Literal values in `args` are checked against the tool's schema before anything runs. References are checked against the shape the tool declares for its result.

An object in `args` with a single key that is an operator name is evaluated as that operator. To pass an object as data, write `{"literal": { ... }}`.

### Data Step

```json
{ "id": "top", "from": "${open.items}", "filter": { "equals": ["${item.severity}", "high"] }, "sort": "-title", "take": 5 }
```

`from` is one reference to a list, or a list of references whose lists are joined into one. The other keys apply in this fixed order, whatever order they are written in:

| Order | Key | Meaning |
| --- | --- | --- |
| 1 | `filter` | A condition on `${item}`. Keeps items where it is true. |
| 2 | `distinct` | `true` for whole items, or a field name. Removes duplicates, keeping the first. |
| 3 | `sort` | A field name, `"-field"` for descending, a list of keys, or `{"desc": key}`. |
| 4 | `skip` | Drops the first N items. Not negative. |
| 5 | `take` | Keeps the first N items. Not negative. |
| 6 | `pick` | A list of paths keeps only those fields of each item. A single path gives the list of that field's values. An object renames fields (`{"x": "a"}`) or computes them (`{"total": {"mul": ["${item.price}", "${item.qty}"]}}`). Field names are relative to the item. |
| 7 | `flatten` | `true` to flatten nested lists, or a field name to flatten the list found at that field. |
| 8 | One aggregate | At most one of `group`, `count`, `sum`, `avg`, `min`, `max`. |

The aggregates:

| Key | Result |
| --- | --- |
| `group` | A field name. A list of `{key, items}`, in order of first appearance. |
| `count` | `true`. The number of items. |
| `sum`, `avg`, `min`, `max` | A field name or an expression over `${item}`. A number. `min` and `max` also take dates and text. |

Because of the fixed order, a `count` in the same step as a `take` counts at most N items. Put the count in a separate step.

### Value Step

```json
{ "id": "next", "value": { "add": ["${open.total}", 1] } }
```

`value` is a literal, a reference, or an expression.

### Group Step

```json
{ "id": "checks", "steps": [ { "call": "RunLint" }, { "call": "RunTests" } ] }
```

A group runs its steps as one unit. It can take `id`, `when`, `after`, `show`, `each`, `repeat`, `onError`, `timeout` and `maxConcurrency`. Its result is the result of its last step. Steps inside a group appear in the flat `steps` list of the result.

`"parallel": true` runs the group's steps at the same time, including steps that change state. `maxConcurrency` on a parallel group caps how many.

### Choose Step

```json
{
  "choose": [
    { "when": { "gte": ["${n}", 3] }, "steps": [ { "call": "NotifyTeam", "args": { "message": "Many" } } ] },
    { "otherwise": true, "steps": [] }
  ]
}
```

Branches are checked in order and the first whose `when` is true runs. A branch has either `when` or `otherwise: true`. At most one branch is `otherwise`. A branch's `steps` may be empty. The result of the `choose` step reports `branch`, the position of the branch that ran, counting from 0. It has no result value of its own: put `id` and `show` on the steps inside a branch.

A step that reads a step in a branch that did not run is skipped with the reason `dependency_skipped`.

### Fields Of Call And Group Steps

| Field | Meaning |
| --- | --- |
| `each` | A reference to a list, or a list of plain values written in the plan: `[3, 17]`. A written list holds no references. The step runs once per item. Its result is the list of the items' results. |
| `as` | The name of the current item inside `each`, used as the first segment of a path: `${issue.id}`. Default `item`. Same naming rules as `id`, except that `item` is allowed. It may not equal a step id. |
| `maxConcurrency` | For `each` and parallel groups, how many items or steps run at once. Not above the agent's `MaxConcurrency`. |
| `repeat` | `{ "until": condition, "max": n, "delay": duration }`. Runs the step again until the condition holds. `max` is required and at least 1. `delay` is optional. Inside `until`, the step's own id reads its latest result. Later steps read the last run's result. |
| `onError` | What a failure does. See [What A Failure Does](#what-a-failure-does). |
| `timeout` | A time limit for this step. Not above the agent's `Timeout`. |

Items of an `each` step that calls a read-only tool run together, up to the concurrency limit. Items of a tool that changes state run one at a time, in item order, unless the step sets `maxConcurrency`.

A repeat `delay` of 30 seconds or more cannot be waited out inside a turn. A foreground plan ends there with the reason `suspended`. A background plan waits and carries on.

## How Steps Are Ordered

A step waits for the steps it refers to and for the steps in its `after` list. Beyond that:

- Steps that call tools declared `ReadOnly` run together when nothing links them.
- Steps that change state, which includes any tool not declared read-only, run one at a time in list order. A group, choose or fallback that holds one counts as changing state too.
- A group with `parallel: true` lifts the ordering for its own steps.

Steps that depend on each other in a loop fail the check with `dependency_cycle`.

## References And Templates

A reference is `${path}`. The first segment is a step id, the `as` name of an enclosing `each`, or `item` inside a data step or an operator that works per item.

| Path | Reads |
| --- | --- |
| `${open}` | The whole result of the step `open`. |
| `${open.items.0.title}` or `${open.items[0].title}` | A field, by name and list index. |
| `${build["content-type"]}` | A field with an unusual name. |
| `${issue.id}` | A field of the current item of an `each` step with `"as": "issue"`. |
| `${item.severity}` | A field of the current item in a data step, `filter` or per-item operator. |

How a string is read:

- A string that is exactly one `${...}` passes the value with its type.
- A string with references among other text is a template. Each reference is inserted as text. A list or object cannot be inserted into text.
- A string without `${` is plain text, even if it looks like a path.
- `$${` is a literal `${`.

The result of an `each` step is a list of per-item results, so select an item first: `${noted[0].id}`.

References are checked before the plan runs, against the shapes the tools declare. A tool with no declared result shape can be passed whole, but its fields cannot be read.

The operators `now` and `today` read the time the plan started. They give the same value everywhere in the plan, including after a resume.

## Expressions

An expression is an operator applied to arguments:

```json
{ "gte": [ { "length": ["${urgent}"] }, 2 ] }
```

- The key is the operator name. The value is the list of arguments. An argument is a literal, a `${path}` reference, another expression, or a list.
- A JSON array in argument position is a list. To pass one list to an operator, wrap it: `{"sum": [[1, 2, 3]]}`.
- To use an object as data, write `{"literal": { ... }}`.
- Options go in an object that is the last argument: `{"equals": ["${a}", "X", {"ignoreCase": true}]}`.
- There are no implicit conversions. Compare like with like. JSON date strings are text: wrap them in `date` or `dateTime`.
- A missing value or a null is a `missing_value` error, except as the argument of `exists`, `notExists`, `isNull` and `coalesce`.
- An operator name that does not exist, or a math operator that is not enabled, is `unknown_operator`.

A condition is an expression that returns true or false. Conditions are used in `when`, in `choose` branches, in `repeat.until`, in `filter`, and in the operators `find`, `findIndex`, `some`, `every`, `none` and `count`.

`{"upstream": "oneSuccess" | "allDone" | "allDoneOneSuccess"}` is a condition about the steps this step waits for, not about data. By default a step runs only if everything it waits for succeeded. `oneSuccess` runs it when at least one succeeded. `allDone` runs it when all finished, whatever the outcome. `allDoneOneSuccess` needs all finished and at least one succeeded. `upstream` may only stand in a step's `when`, alone or inside a top-level `all`.

### Operators

There are 146 built-in operators. 114 are on by default. The 32 math extras are on when the agent sets `IncludeMathOperators`. Arguments do not count an options object.

#### Comparison And Tests

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `equals` | 2 | boolean | Whether two values are equal; lists and objects compare deeply. |
| `notEquals` | 2 | boolean | Whether two values differ; the negation of equals. |
| `gt` | 2 | boolean | Whether the first value is greater than the second. |
| `gte` | 2 | boolean | Whether the first value is greater than or equal to the second. |
| `lt` | 2 | boolean | Whether the first value is less than the second. |
| `lte` | 2 | boolean | Whether the first value is less than or equal to the second. |
| `between` | 3 | boolean | Whether a value lies between a low and a high value, both included. |
| `exists` | 1 | boolean | Whether the value exists and is not null. |
| `notExists` | 1 | boolean | Whether the value is missing or null. |
| `isNull` | 1 | boolean | Whether the value is null or missing. |
| `isEmpty` | 1 | boolean | Whether text is blank, or a list or object has nothing in it. |
| `isNotEmpty` | 1 | boolean | Whether text has a character that is not white space, or a list or object has something in it. |
| `isTrue` | 1 | boolean | Whether a boolean is true. |
| `isFalse` | 1 | boolean | Whether a boolean is false. |
| `in` | 2 | boolean | Whether a value equals one of the items of a list. |
| `notIn` | 2 | boolean | Whether a value equals none of the items of a list. |
| `contains` | 2 | boolean | Whether text contains other text, or a list has an item equal to a value. |
| `containsAny` | 2 | boolean | Whether text or a list contains at least one of the items of a list. |
| `containsAll` | 2 | boolean | Whether text or a list contains every item of a list. |
| `startsWith` | 2 | boolean | Whether text starts with other text. |
| `endsWith` | 2 | boolean | Whether text ends with other text. |
| `matches` | 2 | boolean | Whether text matches a .NET regular expression. |

#### Logic

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `all` | 1 or more | boolean | Whether every condition holds. |
| `any` | 1 or more | boolean | Whether at least one condition holds. |
| `not` | 1 | boolean | The negation of a condition. |

#### Text

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `concat` | 1 or more | text or list | Texts joined end to end, or lists joined into one; the operands are all texts or all lists. |
| `lower` | 1 | text | Text in lower case (invariant). |
| `upper` | 1 | text | Text in upper case (invariant). |
| `trim` | 1 | text | Text without leading and trailing white space. |
| `substring` | 2 to 3 | text | Part of text: from a start index, of a length or to the end. |
| `split` | 2 | list | Text split at each occurrence of a separator. |
| `join` | 2 | text | A list of texts joined with a separator. |
| `replace` | 3 | text | Text with every occurrence of a text replaced by another. |
| `padStart` | 2 to 3 | text | Text padded at the start to a length, with spaces or the given text. |
| `padEnd` | 2 to 3 | text | Text padded at the end to a length, with spaces or the given text. |
| `indexOf` | 2 | number | The index of the first occurrence of a text in another, or -1. |

#### Arithmetic

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `add` | 1 or more | number or date-time or date or duration | The sum of numbers, exact; also a date or date-time plus durations, and durations added. |
| `sub` | 2 | number or date-time or date or duration | The difference of two numbers, exact; also a date or date-time minus a duration, the duration between two dates or date-times, and the difference of durations. |
| `mul` | 1 or more | number or duration | The product of numbers, exact; also a duration times numbers. |
| `div` | 2 | number or duration | The quotient: exact when it terminates, otherwise rounded half even to 34 significant digits; also a duration divided by a number, or by a duration. |
| `intDiv` | 2 | number | The floored integer quotient: the largest integer at most the quotient. |
| `mod` | 2 | number | The floored modulo, with the sign of the divisor: mod(-7, 3) = 2. |
| `rem` | 2 | number | The truncated remainder, with the sign of the dividend: rem(-7, 3) = -1. |
| `neg` | 1 | number | The number negated. |
| `abs` | 1 | number | The absolute value. |
| `sign` | 1 | number | -1, 0 or 1, by the number's sign. |

#### Rounding

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `round` | 1 to 3 | number | A number rounded to a number of decimal places (default 0; negative rounds to tens, hundreds). The third argument is a mode: halfAwayFromZero (default), halfEven, halfUp, halfDown, up, down, ceiling or floor. |
| `floor` | 1 to 2 | number | A number rounded toward negative infinity, to a number of decimal places (default 0). |
| `ceil` | 1 to 2 | number | A number rounded toward positive infinity, to a number of decimal places (default 0). |
| `truncate` | 1 to 2 | number | A number rounded toward zero, to a number of decimal places (default 0). |
| `clamp` | 3 | number | A number limited to a minimum and a maximum. |

#### Integer Tests

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `isEven` | 1 | boolean | Whether a whole number is even. |
| `isOdd` | 1 | boolean | Whether a whole number is odd. |

#### Dates And Durations

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `now` | none | date-time | The execution's start time, recorded in its journal: the same value on every evaluation and after a resume. |
| `today` | 0 to 1 | date | The date of `now`, in UTC or in an IANA time zone such as Europe/Paris. |
| `date` | 1 | date | A date from ISO 8601 text (2026-12-13), or the date of a date-time (in its zone, or at its offset). |
| `dateTime` | 1 | date-time | A date-time from ISO 8601 text (2026-12-13T09:00:00Z; UTC without an offset), or midnight UTC of a date. |
| `duration` | 1 | duration | A duration from ISO 8601 text: P7D, PT30M, P1Y2M, P1W. |
| `dateAdd` | 2 | date-time or date | A date or date-time plus a duration (or ISO 8601 duration text): months clamp to the month end, days follow the wall clock of a zoned date-time. |
| `dateSub` | 2 | date-time or date | A date or date-time minus a duration (or ISO 8601 duration text). |
| `dateDiff` | 3 | number | Whole units from the first date to the second, truncated (negative when the second is earlier). Units: years, quarters, months, weeks, days, hours, minutes, seconds or milliseconds. |
| `datePart` | 2 to 3 | number | A part of a date or date-time: year, quarter, month, day, hour, minute, second, millisecond, weekday (1 Monday to 7 Sunday), dayOfYear or isoWeek. Optionally in an IANA time zone. |
| `startOf` | 2 to 3 | date-time or date | The start of the day, week (Monday), month, quarter or year that a date or date-time is in. Optionally in an IANA time zone. |
| `endOf` | 2 to 3 | date-time or date | The last date, or last instant, of the day, week, month, quarter or year that a date or date-time is in. Optionally in an IANA time zone. |
| `toUnix` | 1 to 2 | number | Seconds (default) or milliseconds since 1970-01-01T00:00:00Z, exact. |
| `fromUnix` | 1 to 2 | date-time | The UTC date-time a number of seconds (default) or milliseconds after 1970-01-01T00:00:00Z. |
| `inZone` | 2 | date-time | The same instant in an IANA time zone such as Europe/Paris. Later calendar arithmetic follows that zone's wall clock. |

#### Conversion

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `parseDate` | 2 | date-time or date | A date-time or date from text in a .NET custom format (culture-invariant); a format without a time gives a date, and a date-time without an offset is UTC. |
| `toNumber` | 1 | number | A number, or text that is a JSON number (no hex, no Infinity, no leading +), as a number. |
| `toInteger` | 1 to 2 | number | A whole number from a number or number text. A fraction is `invalid_argument` unless a rounding mode is given (the modes of `round`). |
| `toText` | 1 | text | A value as canonical text: numbers without exponent noise, ISO 8601 for dates and durations, true/false, empty text for null, and compact JSON for lists and objects. |
| `toBoolean` | 1 | boolean | A boolean, or the text "true" or "false", as a boolean. |
| `formatNumber` | 1 to 2 | text | A number as text with a fixed number of decimal places (rounded half away from zero), culture-invariant. |

#### Choosing Values

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `if` | 3 | any | The second operand when the condition holds, otherwise the third. |
| `coalesce` | 1 or more | any | The first operand that is neither missing nor null, or null. |
| `switch` | 3 | any | The result of the first case whose match equals the value, or the default. |

#### Lists

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `list` | any number | list | A list of the values of its operands, which may be null. |
| `filter` | 2 | list | The items for which a condition over `${item}` holds. |
| `map` | 2 | list | One value per item: an expression over `${item}`. |
| `pick` | 2 | list or object | Fields of each item (or of an object): a list of field names keeps those fields, one field name gives that field's values, an object renames fields or computes them. |
| `sort` | 2 | list | The items in order of a key or a list of keys. A key is a field name of the item or an expression over `${item}`; `{"desc": key}` sorts descending. Stable. |
| `desc` | 1 | any | Marks a sort key as descending; meaningful only as a key of sort. |
| `distinct` | 1 to 2 | list | The items without repeats, the first kept. By the whole item, or by a key (a field name or an expression over `${item}`). |
| `take` | 2 | list | The first n items. |
| `skip` | 2 | list | The items after the first n. |
| `first` | 1 | any | The first item, or null for an empty list. |
| `last` | 1 | any | The last item, or null for an empty list. |
| `at` | 2 | any | The item at an index from 0 (negative counts from the end), or null beyond the list. |
| `flatten` | 1 to 2 | list | Lists inside the list spliced into it, to a depth (default 1). |
| `group` | 2 to 3 | list | The items grouped by a key, in order of first appearance: a list of `{key, items}`, or of `{key, value}` when a third argument aggregates each group. |
| `reverse` | 1 | list | The items in reverse order. |
| `zip` | 2 or more | list | Lists paired item by item: a list of lists, as long as the shortest. |
| `range` | 2 to 3 | list | Numbers from a start up to an end (not included), by a step (default 1; not 0). |
| `find` | 2 | any | The first item for which a condition over `${item}` holds, or null. |
| `findIndex` | 2 | number | The index of the first item for which a condition over `${item}` holds, or -1. |
| `some` | 2 | boolean | Whether a condition over `${item}` holds for at least one item. |
| `every` | 2 | boolean | Whether a condition over `${item}` holds for every item (true for an empty list). |
| `none` | 2 | boolean | Whether a condition over `${item}` holds for no item. |
| `length` | 1 | number | The number of items of a list, or characters of text. |

#### Aggregates

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `sum` | 1 or more | number | The sum, exact; 0 for an empty list. |
| `product` | 1 or more | number | The product, exact; 1 for an empty list. |
| `avg` | 1 or more | number | The mean. |
| `median` | 1 or more | number | The median: the middle value, or the mean of the two middle values. |
| `min` | 1 or more | same as operands | The least value of one type: numbers, text, date-times, dates or durations. |
| `max` | 1 or more | same as operands | The greatest value of one type: numbers, text, date-times, dates or durations. |
| `count` | 1 to 2 | number | The number of items, or of those for which a condition over `${item}` holds. |
| `variance` | 1 or more | number | The variance, of the population or with the sample option of a sample. |
| `stddev` | 1 or more | number | The standard deviation, of the population or with the sample option of a sample. |
| `percentile` | 2 to 3 | number | The p-th percentile (0 to 100) of a list, interpolated linearly between the closest ranks. An optional third argument is a field name or an expression over `${item}`. |

#### Objects

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `get` | 2 | any | The value at a path inside an object or list (items.0.id, items[0].id, meta["content-type"]), or missing. |
| `keys` | 1 | list | The field names of an object. |
| `values` | 1 | list | The field values of an object. |
| `merge` | 1 or more | object | Objects merged into one, shallowly; a later object's field replaces an earlier one's. |
| `object` | any number | object | An object built from key and value pairs: object(key1, value1, key2, value2, ...). |

#### Math Extras (Opt In)

| Operator | Arguments | Result | What it does |
| --- | --- | --- | --- |
| `pow` | 2 | number | A number to a power: exact for a whole exponent within range, otherwise approximate. |
| `sqrt` | 1 | number | The square root: exact when it is exact, otherwise approximate. |
| `cbrt` | 1 | number | The cube root: exact when it is exact, otherwise approximate. |
| `exp` | 1 | number | e to a power. |
| `ln` | 1 | number | The natural logarithm of a positive number. |
| `log10` | 1 | number | The base-10 logarithm of a positive number. |
| `log2` | 1 | number | The base-2 logarithm of a positive number. |
| `log` | 2 | number | The logarithm of a positive number to a positive base other than 1. |
| `hypot` | 2 | number | The square root of the sum of two squares. |
| `sin` | 1 | number | The sine of an angle in radians. |
| `cos` | 1 | number | The cosine of an angle in radians. |
| `tan` | 1 | number | The tangent of an angle in radians. |
| `asin` | 1 | number | The arcsine, in radians, of a number from -1 to 1. |
| `acos` | 1 | number | The arccosine, in radians, of a number from -1 to 1. |
| `atan` | 1 | number | The arctangent, in radians. |
| `sinh` | 1 | number | The hyperbolic sine. |
| `cosh` | 1 | number | The hyperbolic cosine. |
| `tanh` | 1 | number | The hyperbolic tangent. |
| `degrees` | 1 | number | Radians in degrees. |
| `radians` | 1 | number | Degrees in radians. |
| `atan2` | 2 | number | The angle, in radians, of the point (x, y), given y then x. |
| `pi` | none | number | The constant pi. |
| `e` | none | number | The constant e. |
| `bitAnd` | 2 or more | number | The bitwise and of whole numbers (two's complement). |
| `bitOr` | 2 or more | number | The bitwise or of whole numbers (two's complement). |
| `bitXor` | 2 or more | number | The bitwise exclusive or of whole numbers (two's complement). |
| `bitNot` | 1 | number | The bitwise complement of a whole number: -n - 1. |
| `shiftLeft` | 2 | number | A whole number shifted left by a number of bits: n × 2^bits. |
| `shiftRight` | 2 | number | A whole number shifted right by a number of bits, rounding toward negative infinity. |
| `gcd` | 2 or more | number | The greatest common divisor of whole numbers (non-negative). |
| `lcm` | 2 or more | number | The least common multiple of whole numbers (non-negative). |
| `factorial` | 1 | number | n! of a whole number from 0; beyond the range is number_out_of_range. |

### Operator Options

| Option | On | Meaning |
| --- | --- | --- |
| `ignoreCase` (boolean) | `equals`, `notEquals`, `gt`, `gte`, `lt`, `lte`, `between`, `in`, `notIn`, `contains`, `containsAny`, `containsAll`, `startsWith`, `endsWith`, `indexOf` | Compare text ignoring case. |
| `options` (text) | `matches` | Regular expression options, comma separated: `ignoreCase`, `multiline`, `singleline`, `explicitCapture`, `ignorePatternWhitespace`. |
| `grouping` (boolean) | `formatNumber` | Group digits in thousands. |
| `sample` (boolean) | `variance`, `stddev` | Divide by n - 1, for a sample. |

### Host Functions

A function registered with `WithToolGraphFunction` is called like an operator, by its name. It is listed in the tool description and, with `FullSchema`, in the schema. Host functions are always available. `IncludeMathOperators` does not affect them.

## What A Failure Does

`onError` says what happens when a call, group, repeat or `each` step fails.

| `onError` | Effect |
| --- | --- |
| `"skipDependents"` (default) | Steps that read the failed step, or that wait for it, are skipped with the reason `dependency_failed`. This includes later steps that change state, because they run in list order. Independent read-only steps still run. |
| `"stop"` | The plan stops. Calls that are running are cancelled, steps that have not started are `not_run`, and the result carries the reason `stopped`. |
| `"continue"` | The step is reported `failed`, but its dependents run. They read the failure as the step's result: `${w1.error.code}` and `${w1.error.message}`. |
| `{"fallback": [steps]}` | The fallback steps run in place of the failed step. The result of the last one replaces the failed result. The step is reported `succeeded` with the reason `fallback` and its `error` holds the original failure. If the fallback fails too, the step fails with both messages. A step that ended `effect_unknown` does not run its fallback. |

Inside an `each` step, `onError` applies per item: a failed item is `null` in the result list and is listed in `iterations.failed`.

A step that waits for a step that was skipped is skipped too, with the reason `dependency_skipped`, and its condition is not evaluated.

## The Result

A plan that passes the check returns:

```json
{
  "status": "partial",
  "reason": "timeout",
  "steps": [ ... ],
  "schedule": { "waves": [ ... ] }
}
```

| Field | Meaning |
| --- | --- |
| `status` | `completed`, `partial`, `failed` or `cancelled`. See below. |
| `reason` | Present when the plan ended before every step had its turn. See below. |
| `steps` | One flat list, in plan order. Steps inside groups, branches and fallbacks are in it. |
| `schedule` | How the plan was laid out: `waves`, each with a `wave` number and its `steps`. A step entry has `step` (its id, or its path) and `waits` (the steps it waits for). `inside` holds the same for each group, by the group's id or path. |
| `notices` | A list of notes. This version never writes it. |

### Overall Status

| `status` | When |
| --- | --- |
| `completed` | Nothing failed, was left unrun, or was `effect_unknown`, and no step was skipped because a step it depended on failed or was skipped. Steps skipped by a false `when` do not count against it. |
| `partial` | Something went wrong and at least one step succeeded. |
| `failed` | Something went wrong and no step succeeded. |
| `cancelled` | The caller cancelled the run, or an inner call interrupted the turn (`reason` `interrupted`). |

### Reasons The Plan Ended Early

| `reason` | Meaning |
| --- | --- |
| `timeout` | The plan's time ran out. Running calls were cancelled and fail with the code `timeout`. |
| `cancelled` | The run was cancelled. |
| `stopped` | A step with `onError: "stop"` failed. |
| `suspended` | A foreground plan reached a repeat `delay` of 30 seconds or more. |
| `interrupted` | An inner call ended the whole turn, for example a rejected permission or error tracking. |

### Steps

Each entry of `steps` looks like this:

```json
{ "id": "noted", "status": "failed", "reason": "permission_denied", "error": { "code": "permission_denied", "message": "The user refused." }, "iterations": { "count": 3, "succeeded": 2, "failed": [1] } }
```

| Field | Meaning |
| --- | --- |
| `id`, `index`, `path` | How the step is named: its `id` if it has one. Otherwise `index`, its position, for a step at the top of the plan. Otherwise `path`, such as `steps[3].choose[0].steps[0]` or `steps[1].onError.fallback[0]`. |
| `status` | `succeeded`, `failed`, `skipped`, `not_run` or `effect_unknown`. |
| `reason` | Why, for a step that did not succeed. See below. |
| `error` | `{ "code", "message" }` for a failed step, and for a step recovered by a fallback (the original failure). |
| `branch` | On a `choose` step, the position of the branch that ran, from 0. |
| `iterations` | On `each` and `repeat` steps: `count` runs, how many `succeeded`, and `failed`, the indexes of the runs or items that did not succeed. |
| `output` | What `show` selected. Only on a step that succeeded. |

| `status` | Meaning |
| --- | --- |
| `succeeded` | The step ran and finished. |
| `failed` | The step ran and failed, or was cut off by a timeout or a cancellation. |
| `skipped` | The step did not run, because of its condition or because of a step it depended on. |
| `not_run` | The plan ended before the step started. |
| `effect_unknown` | After a restart: the step was running, its tool is not marked safe to repeat, so HPD did not run it again. It may have taken effect. |

| `reason` | On | Meaning |
| --- | --- | --- |
| `condition_false` | skipped | The step's `when`, or a branch condition, was false. |
| `dependency_failed` | skipped | A step it waits for failed. |
| `dependency_skipped` | skipped | A step it reads was skipped. |
| `skipped` | skipped | Skipped for another reason. |
| `not_run` | not_run | The plan ended first. |
| The error code | failed, effect_unknown | The same as `error.code`. |
| `fallback` | succeeded | A fallback produced the result. |
| `until_held` | succeeded | A repeat stopped because `until` held. |
| `max_reached` | succeeded | A repeat ran `max` times without `until` holding. This is not a failure. |
| `loop_ended` | succeeded | A repeat ended for another reason. |
| `suspended` | succeeded | A repeat is waiting out a long delay. |

### Step Error Codes

A step's `error.code` is one of these:

| Code | Meaning |
| --- | --- |
| `denied`, or the denial's own code such as `permission_denied` | A permission was refused. |
| `invalid_input`, `invalid_arguments` | The arguments did not match the tool's schema. `invalid_arguments` is found when the arguments are bound, before the call. |
| `unknown_tool` | The tool was not available when the step started. |
| `error` | The tool failed. The message is the tool's. |
| `timeout` | The step's own time, the tool's per-call timeout, or the plan's time ran out. |
| `cancelled` | The step was cancelled while it ran. |
| `interrupted` | The call ended the whole turn. |
| `short_circuited`, `output_tool` | The call ended in one of these other ways instead of returning a result. |
| `effect_unknown` | See the table above. |
| `item_failed` | An `each` step had failed items and no single error to report. |
| `type_mismatch` | A value had the wrong type, for example an `each` over something that is not a list. |
| `missing_value`, `division_by_zero`, `invalid_argument`, `number_out_of_range`, `limit_exceeded` | An expression failed while it ran. |
| `submit_failed` | The call could not be submitted. |

## Plan Check Errors

A plan is checked before any step runs. If the check finds problems nothing runs, and the model gets:

```json
{
  "errors": [
    { "code": "unknown_tool", "path": "steps[0].call", "message": "'SearchIssue' is not an available tool.", "hint": "Use the exact name of an available tool." }
  ]
}
```

Each error has `code`, `path` (where in the plan, such as `steps[2].args.id`) and `message`. It may also have `hint`, `corrected`, `affectedSteps` and `activations`.

| Code | Meaning |
| --- | --- |
| `invalid_plan` | The plan does not follow the plan language: a wrong shape, an unknown key, a bad or duplicate `id`, a reserved name, a bad `onError`, a branch with neither or both of `when` and `otherwise`, `repeat.max` below 1, a duration that is not a duration, or a data step with more than one aggregate. |
| `unknown_tool` | `call` names no available tool. |
| `unknown_step` | A reference or `after` names an id that is not a step of the plan. |
| `invalid_path` | A path is badly written, or names a field the tool's result does not have. |
| `invalid_reference` | A `${` has no closing `}`, or the reference is empty. |
| `unknown_shape` | A path goes into a result whose shape the tool does not declare. |
| `dependency_cycle` | Steps wait for each other in a loop. |
| `type_mismatch` | A value has the wrong type where it is used: a condition that does not return true or false, an argument that does not fit the tool's schema, a list where text is needed. |
| `excluded_tool` | The step calls `execute_tool_graph`, `Parent`, or a tool in `ExcludedTools`. Call it outside the plan. |
| `limit_exceeded` | The plan has more steps than `MaxSteps`, a `maxConcurrency` or a duration above the agent's limit, or an expression is over its limits. |
| `unknown_operator` | No operator or host function has that name, or it is a math operator that is not enabled. The `hint` may suggest close names. |
| `arity` | An operator has the wrong number of arguments, or its options object is malformed. |
| `replan_required` | The plan calls tools that are hidden behind a collapsed container. HPD opened the containers. `affectedSteps` lists the steps and `activations` how each container ended (`activated`, `already_active` or `failed`, with a `reason`). The model must write the plan again. |

### Corrections

When a plan has errors that are only common mistakes, HPD repairs it and checks the repaired plan. If that passes, the model gets one error:

```json
{
  "errors": [
    {
      "code": "invalid_plan",
      "path": "steps",
      "message": "The plan is not valid as written. A corrected plan is attached; nothing ran.",
      "hint": "Send the corrected plan. Changes: steps[0].tool: ...",
      "corrected": { "steps": [ ... ] }
    }
  ]
}
```

The repairs are: key synonyms (for example `tool` and `arguments` for `call` and `args`), other spellings of a reference, bare paths, a condition written with the path as the key, operator names in the wrong case or with extra spaces, `"show": false`, ids and `as` names that are reserved, and a bare field name where `${item.field}` is meant. A plan that is valid as written is never changed. A corrected plan does not run. The model has to send it again.

## See Also

- [ToolGraph](../guides/tools/tool-graph.md): turn it on, set limits, approvals, background plans and resume.
- [Show Result Shapes](../guides/tools/show-result-shapes.md)
- [Collapsing And Containers](../guides/tools/collapsing-and-containers.md)
