# Changelog

## 2.14.2 — 2026-12-22

### Added

- A benchmark you can run from this repository: `dotnet run -c Release --project benchmarks/Featureflip.Client.Benchmarks`. It times in-process flag evaluation on five flags, from a plain boolean to one gated on prerequisites, and prints the median and p99 for each. Results are at https://featureflip.io/docs/sdks/benchmarks/. The library itself has no functional changes.

## 2.14.1 — 2026-11-16

### Security

- The SDK key is now redacted from every log line the SDK emits, including error messages from the HTTP stack and the logger you pass in. A key quoted in a logged message, structured value or exception text comes out as `[redacted]`. (#5167)

## 2.14.0 — 2026-11-07

### Added

- Opt-in snapshot store: with `SnapshotStore` set, the SDK saves the flag configuration as it receives it, and a later start that can't reach the Evaluation API loads the saved copy instead of serving defaults. A built-in `FileSnapshotStore` writes it to a local file, and you can implement the store interface to share one snapshot through something like Redis. A snapshot older than `MaxSnapshotAge` (24 hours by default) is ignored. `client.StartupInfo` reports whether the client started from the live API, a snapshot, or neither. Off unless you set it. (#4652)

### Fixed

- Snapshot options are validated on every `Get()`, so an invalid `MaxSnapshotAge` (or `InitTimeout <= 0` with a `SnapshotStore`) on a call that reuses an existing core throws `FeatureFlagInitializationException` like the first call, instead of logging 'options ignored'. (#5150)
- With a snapshot store configured and nothing stored yet, a failed or timed-out initial fetch now logs a warning naming the cause (HTTP status, timeout or error), never the SDK key. It used to log nothing. (#5153)

## 2.13.0 — 2026-10-30

### Fixed

- A rollout whose Bucket by value is a collection (an array, list or dictionary, or a JSON array or object, empty or not) can't be bucketed, so the rule is skipped like one with no value. It used to hash `ToString()`, which put the context in a different bucket than the evaluation engine and the other SDKs. (#4572)

### Changed

- Built-in attribute names are now matched exactly, like the evaluation engine and every other SDK. `GetAttribute`, targeting rules and a rollout's Bucket by read `UserId` only as `userId` or `user_id`, `Email` only as `email` and `Country` only as `country`. Any other casing, such as `UserId`, `USER_ID` or `Email`, is now an ordinary custom attribute, so it is missing unless set under that exact key: a condition on it no longer matches the built-in value, and a rollout bucketed by it skips the rule. Rules that used such a spelling served differently in this SDK than server-side evaluation and the other SDKs; rename the attribute in the rule to `user_id`, `email` or `country` to keep reading the built-in. (#4609)
- A rollout with no Bucket by now defaults to `user_id`, the canonical user-identifier spelling, instead of `userId`. The built-in `UserId` still resolves for both spellings. A context with no typed user id whose attribute bag carries the identifier under `userId` is no longer bucketed by a rollout that names no Bucket by; set the typed user id or use `user_id`. (#4518)

## 2.12.1 — 2026-10-28

### Fixed

- A boolean context attribute (a `bool` or a JSON `true`/`false` element) is now matched as `"true"`/`"false"` by string operators, not .NET's `"True"`/`"False"`, so `MatchesRegex` agrees with server-side evaluation and every other SDK. Only a case-sensitive pattern on a boolean attribute changes: `^true$` now matches `true`, and `^True$` no longer does. (#1501)

## 2.12.0 — 2026-10-26

### Added

- Evaluation analytics events now carry the evaluation `reason` (`rule-match`, `fallthrough`, `flag-disabled`, `prerequisite-failed`, `error` or `flag-not-found`) and, for a rule match, the matched `ruleId`, so the dashboard can show where flag traffic came from. A prerequisite failure also carries `prerequisiteKey`. Absent fields are omitted from the event instead of being sent as null. The public `EvaluationDetail` API is unchanged. (#4268)

### Fixed

- An integral `decimal` rollout bucket value of 1e21 or more now hashes in the canonical number spelling (for example `1e+21`) instead of its full integer digits, matching the other SDKs, which need the cap because their decimals have no upper bound. A context bucketed on such a value may get a different variant. (#4246)
- The SDK now works in apps where reflection-based `System.Text.Json` is disabled: NativeAOT, trimmed apps, and .NET 10 file-based apps (`dotnet run app.cs`). Previously every flag fetch and event post failed there, so every flag served its default, every event was dropped, and `WaitForInitializationAsync()` never completed. The SDK now uses source-generated serialization and is marked AOT-compatible and trimmable for `net8.0` and `net10.0`. In such an app, `Variation<T>`/`JsonVariation<T>` can read `bool`, `string`, `int`, `long`, `float`, `double`, `decimal`, `JsonElement`, `JsonDocument` and `JsonNode`. Asking for your own class there returns your default with reason `Error`, so read the flag as `JsonElement` and convert it with your own source-generated context. Separately, if the background initial load fails with an error that retrying can't fix, `WaitForInitializationAsync()` now throws `FeatureFlagInitializationException` instead of waiting forever, or completes as offline when `StartOffline` is set. Network errors and server errors still retry as before. (#4301)

## 2.11.0 — 2026-10-22

### Changed

- A percentage rollout that can't bucket the context (no `user_id`, or no value for its bucket-by attribute) now skips the rule and evaluation continues with the next rule or the fallthrough. Previously the SDK served the rollout's first variation, which is the variation being rolled out. A warning is logged once per flag and rule. (#4236)
- Boolean values used as a rollout bucket value now hash as `true`/`false` (previously `True`/`False`), matching the Evaluation API, so the same context gets the same variant in every SDK. Only a context whose user id is a boolean is affected. This also applies to JSON-element attribute values. (#4236)
- Decimal numbers used as a rollout bucket value now hash in one canonical spelling shared with the Evaluation API (for example `1.0` hashes as `1`), so the same context gets the same variant in every SDK. Integer values are unchanged. A context whose user id is a non-integer number may get a different variant. A `decimal` with no fractional part hashes as its exact integer digits; any other `decimal` is converted to a double first. (#4236)
- Malformed variation references now evaluate to reason `Error` the way the Evaluation API does. A rule or fallthrough that serves a key the flag doesn't define (the detail already reported `Error` and the default) no longer reports the rule id, and a served empty-string key with no empty-string variation is now an `Error` too. A flag whose prerequisite serves an undefined variation, or whose own off variation is undefined, now reports `Error` (still serving its off variation) instead of `PrerequisiteFailed` or `FlagDisabled`. (#4236)

## 2.10.0 — 2026-10-20

### Added

- Every request now sends `User-Agent: featureflip-csharp/<version>`, on the flag fetch, event post and SSE stream alike. The SDK previously sent no User-Agent at all, so .NET usage could not be told apart from anything else reaching the Evaluation API. The version comes from the assembly's informational version, which the release tag sets, so it cannot go stale between releases. (#4139)
- `FeatureFlagOptions.WrapperName` and `WrapperVersion`, for libraries that wrap this SDK (an OpenFeature provider, an internal platform client). When set, the wrapper's token follows the SDK's in the User-Agent, e.g. `featureflip-csharp/<version> my-wrapper/1.0.0`. A name that is not a valid HTTP product token is ignored with a warning rather than failing construction. (#4139)

## 2.9.0 — 2026-08-26

### Changed

- A `Before`/`After` date operand must now be ISO-8601 or a Unix timestamp in seconds. This SDK made the same `DateTimeOffset.TryParse` call the evaluation engine makes, and so inherited its leniency about the date **format** rather than merely about ISO-8601: `05/15/2023`, `5/15/2023`, `2024/01/01`, `Jan 1 2024`, `January 1, 2024`, `2024.01.01`, `2024-1-1` and `Mon, 15 May 2023 00:00:00 GMT` all resolved here and matched nothing in the go, java, python, ruby, php and js SDKs. A C# customer therefore got a different targeting result than a Go one from the same saved flag config. All seven SDKs now share one grammar. (#2480)
- Date operands are now case-sensitive: `2024-01-31t09:30:00z` matches nothing where `2024-01-31T09:30:00Z` matches. The shared grammar is case-sensitive in every SDK. (#2480)
- A decimal on the minutes position (`2024-01-31T09:30.5`) is now read as a fraction of seconds and matches, where `DateTimeOffset.TryParse` rejected it outright. This is the one shape where the SDKs agree with each other *against* the engine. (#2480)

The **evaluation engine deliberately keeps** its leniency, because narrowing it would stop an operand that evaluates today from evaluating at all, for rules customers may already have saved. The Management API now rejects a non-ISO date operand on write, so a rule saved from this release onward cannot carry one. If you have an existing rule using one of these formats, rewrite the operand as ISO-8601 (`2023-05-15`, `2023-05-15T09:30:00Z`, `2023-05-15T09:30:00+05:00`) or as a Unix timestamp in seconds.

- A long-lived SSE stream severed mid-frame is now logged at `Debug` instead of `Warning`. Such a sever is routine behind a CDN or reverse proxy: the client reconnects and the server replays a full `sync` snapshot, so no configuration is missed and nothing is degraded — but reporting it at `Warning` turned ordinary operation into a recurring alarm. A stream that ends *without* ever delivering a snapshot carries no configuration, and is now reported by the core at `Warning`, so a genuinely broken stream stays visible. (#2457)

### Fixed

- An explicit `FlushAsync` no longer opens a second drain loop while one is already running. The in-flight latch added for #2456 guarded only the batch-size trigger, so the periodic flush, an explicit `FlushAsync` and a size-triggered flush could enter the loop together — two request streams against an endpoint the backoff gate exists to protect, and worse, a success in one cleared the gate a failure in the other had just armed, re-opening the one-request-per-evaluation behaviour outright. A caller arriving while a drain is running now waits for it and returns, matching the js and node SDKs. Shutdown still bypasses coalescing, because it is the last drain there will ever be. (#2477)

- The first SSE reconnect after a healthy stream drops is now jittered to `[d/2, d]`, like every other backoff level. The drops this absorbs are fleet-wide — a single edge event severs every stream at once — so every client re-entered the backoff together and waited an identical delay, republishing the drop's own synchronisation as a reconnect spike one backoff later. Measured in production: a drop spread across 2.5–3.0 ms produced a reconnect spread of 26–46 ms. The delay never exceeds the previous one and stays strictly positive, so a stream that fails immediately still cannot busy-loop. (#2508)

## 2.8.1 — 2026-08-24

### Fixed

- A date operand is now trimmed of exactly the whitespace the evaluation engine trims (tab, newline, vertical tab, form feed, carriage return and space), and is rejected outright if it still carries a NUL, another control character, or a non-ASCII whitespace character. Each SDK had been relying on its own language's `trim`, and no two of those cover the same set, so the same operand could match on one SDK and match nothing on another. (#2468)

## 2.8.0 — 2026-08-24

### Fixed

- Analytics events now survive a transient failure of the events endpoint. The queue is drained before the batch is sent, so until now any non-2xx or network error discarded that batch outright — the public edge answers this endpoint with a 503 at a low but constant rate, so evaluation analytics were being lost steadily. A retryable failure (5xx, 429, transport fault, timeout) returns the batch to the front of the queue for the next flush; a permanent one (401/403/400) still drops it, because retrying a rejected SDK key forever would starve every later event. (#2456)

### Changed

- The event queue is now bounded at 10,000 events. It is only reachable during a sustained outage of the events endpoint, where the oldest events are shed first so memory stays bounded and the freshest analytics are kept.
- A flush sends one request per batch instead of one for the whole queue. Re-queuing is what lets the queue reach its bound during an outage, and posting a backlog of that size in a single request risks a body the server rejects with a 413 — which is non-retryable, so the path meant to preserve the backlog would be the one that discarded it.
- A batch-size-triggered flush now backs off while the endpoint is failing. A re-queued batch leaves the queue at or above the batch size, so the size trigger would otherwise fire on every recorded event and turn a failing endpoint into one request per evaluation. The periodic flush is the retry vehicle instead.

## 2.7.1 — 2026-08-23

### Fixed

- An unrecognised `FlagType` no longer fails the entire config fetch. One unknown value in one flag discarded the whole payload, so a single new server-side type could blank out every flag the SDK served. (#2401)
- An unrecognised condition operator now fails closed instead of matching every user. The default arm returned `false`, which a negated condition then inverted to `true` — so a config naming an operator the SDK did not know could silently target everyone. (#2262)
- An unrecognised condition operator is tolerated at deserialization instead of discarding the whole config, matching the string-typed SDKs. (#2372)
- Integer values are rejected where an enum is expected, instead of being coerced into a variant the wire format never named. (#2315)

## 2.7.0 — 2026-08-20

### Changed

- A type-mismatched read returns the caller's default and reports `EvaluationReason.Error`, instead of returning it under the evaluator's *success* reason, which left callers no signal at all. Reading a String flag through a number accessor, say, is now detectable rather than silent. Matching reads and the generic/JSON accessors are unchanged. (#2281)
### Fixed

- A closed handle serves the caller's default from every accessor and reports not-initialized. `Dispose()` releases the shared core — stopping streaming and polling, shutting down the event processor — but the in-memory store stayed readable, so a closed client kept evaluating against a frozen snapshot that could never update again while still reporting itself initialized. (#2309)

- A null `EvaluationContext` no longer throws an unguarded `NullReferenceException` out of an evaluation that had already succeeded. `Evaluate<T>` tolerates a null context — it is wrapped so nothing escapes, and the inspector payload substitutes an empty context — but `TrackEvaluation` runs after it, outside that protection, and dereferenced the context. Because tracking is called unconditionally, *every* `Variation`/`VariationDetail` call with a null context threw, missing flags included. A null context is now an anonymous evaluation: the event is still recorded, with the user id left null. (#2311)

## 2.6.1 — 2026-08-05

### Fixed

- `LICENSE` is now the verbatim Apache-2.0 text. Three phrases in the operative sections had been reworded and the appendix dropped, which left automated license scanners unable to identify it. The license itself is unchanged; the file now says what it always claimed to.
- The README's License section said MIT. `LICENSE`, the `.csproj` and the NuGet listing have always said Apache-2.0, which is the actual license.
- The XML documentation on `FlagsChangedEventArgs.ChangedKeys` described a coalescing gap that no longer exists. Change detection compares configuration content, not the second-granular wire `Version`, so two edits inside one second are distinguished; what remains is ordinary snapshot coalescing, which is not time-bounded. The behaviour was already correct — only the remark shipped in IntelliSense was stale.

## 2.6.0 — 2026-07-29

### Added

- **`FlagsChanged` event.** `IFeatureflipClient` now raises `FlagsChanged` with the keys of flags whose configuration changed, so consumers can react to updates without polling. Batched (one raise per update), never raised for the initial flag load, and silent for unchanged poll ticks — `FlagStore` diffs each snapshot and resolves changed segments back to the flags whose rules reference them (#2080).
- **Prerequisites resolve back to their dependents.** Toggling a flag that another lists as a prerequisite changes what the dependent evaluates to, but bumps only the prerequisite's own version — so dependents were silently absent from `ChangedKeys` and a consumer caching per key served them stale. Every notification path now fans out transitively through prerequisites: full snapshots (poll/`sync`) and the SSE deltas (`flag.created`/`flag.updated`/`flag.deleted`) alike. Cycle-safe (#2087).

- **A variation carrying no usable value no longer breaks snapshot updates.** `Variation.Value` is a non-nullable `JsonElement`, which System.Text.Json leaves at `ValueKind.Undefined` for both an absent `value` property and an explicit `"value": null` — and a variation holding JSON null is supported config. Re-serializing such an element throws, so the content comparison below would have failed every full snapshot and frozen the store on its last good config. The comparison writes `Undefined` as null instead (#2088).
- **Full-snapshot change detection compares configuration, not `version`.** The wire version is deliberately second-granular — eval-api divides its internal epoch-millisecond version by 1000 to keep the public contract 32-bit safe for published SDKs — so it cannot distinguish two edits to one flag inside the same wall-clock second. On a poll, SSE `sync`, or `segment.updated` refetch there is no per-edit signal to fall back on, so if a snapshot boundary fell between those two edits the newer config landed in the store while the diff reported nothing changed. `FlagStore` now compares each flag's and segment's serialized configuration, which also covers any field added to a config model without the comparison having to be extended by hand. Unchanged poll ticks stay silent as before (#2088).
- **An SSE flag delta always raises `FlagsChanged`, with no version comparison.** The wire version is second-granular, so two edits to one flag inside the same wall-clock second carry an identical version — and the store applied the second edit's config while suppressing its notification, leaving a consumer that caches per key on the pre-edit value. Only `flag.created`/`flag.updated` reach this path and the server emits those only for a real change, so the event is the signal. Matches `@featureflip/js` (#2090).

### Changed

- **`IFeatureflipClient` gained a member.** Adding `FlagsChanged` is source-breaking for external implementors of the interface; netstandard2.0 support rules out a default interface method.

## 2.5.0 — 2026-07-29

### Added

- **`onEvaluation` inspector callback.** `Inspectors` config option registering in-process observers fired on every evaluation (#1914).

### Fixed

- An explicit `"flags": null` in a response payload no longer hangs initialization. `GetFlagsResponse` normalizes in the `init` accessor, so the throw can no longer land after the store update but before the initialization signal — which left the client stuck in `WaitForInitializationAsync` and re-failing every poll (#1934).
- The inspector event's `VariationKey`/`RuleId`/`PrerequisiteKey` are nulled when the served variation key is undefined on the flag (#1987).

## 2.4.0 — 2026-07-14

### Added

- `WaitForInitializationAsync` for OpenFeature init parity (#1924).

## 2.3.0 — 2026-07-13

### Fixed

- Outage-recovery hardening: SSE `sync` applied as a full store replace, plus clean-EOF backoff (#1876, #1896).

## 2.2.1 — 2026-06-23

### Fixed

- The SSE stream gets its own `HttpClient` with an infinite timeout. The shared client's 10s `Timeout` applied to the long-lived stream, killing it every 10 seconds (#1526).

## 2.2.0 — 2026-06-19

### Added

- **Semantic-version condition operators** (`SemverEquals`, `SemverGreaterThan`, `SemverGreaterThanOrEqual`, `SemverLessThan`, `SemverLessThanOrEqual`) for local rule evaluation. Versions are compared per [semver.org](https://semver.org) precedence rather than as decimals, so multi-segment versions like `2.10.1` target correctly (the numeric operators silently mis-targeted them). Mirrors the evaluation engine and the JS SDK (#1409 follow-up, #1430).

### Fixed

- Per-flag rollout salt aligns bucketing with the engine and every other SDK; the previous `flagKey` fallback re-bucketed users (#1452).
- Semver prerelease comparison is case-sensitive in ASCII order per semver §11 (#1447).
- `MatchesRegex` is case-sensitive — the pattern is no longer compiled with `RegexOptions.IgnoreCase` (#1453).
- Numeric operators return no-match on non-numeric operands instead of a lexical `string.Compare` fallback (#1456).
- `Before`/`After` date operators aligned with the engine (#1455).
- Type-aware numeric coercion for `Equals`/`In` (#1458).
- Keyless rollouts serve the control variation deterministically (#1457).
- Environment-level percentage rollouts with no variations no longer throw (#1469).

## 2.1.0 — 2026-05-27

### Added

- **Prerequisite flag support** (#1107).

## 2.0.0 — 2026-04-06

### BREAKING

- **Public `FeatureflipClient` constructor removed.** The only way to obtain a client is now the static factory `FeatureflipClient.Get(sdkKey, options, logger)`. The factory dedupes by SDK key: repeated calls with the same key return handles pointing at a single shared underlying client, making scoped/transient DI misregistration harmless instead of leaking SSE connections and background tasks.

  **Migration:**

  Before:
  ``csharp
  var client = new FeatureflipClient("your-sdk-key");
  ``

  After:
  ``csharp
  var client = FeatureflipClient.Get("your-sdk-key");
  ``

  Users of the `Featureflip.Client.Extensions.DependencyInjection` package need no code changes — `AddFeatureflip` now routes through the factory internally and continues to work unchanged.

- **Disposal is now refcounted.** When multiple handles share one cached core, disposing one handle does not shut down the core — the underlying background tasks and SSE connection stay alive until the last handle is disposed. This is a behavior change from the previous `Dispose()` semantics, which immediately released resources.

### Added

- `FeatureflipClient.Get(sdkKey, options, logger)` — static factory, the new primary entry point.
- Internal `SharedFeatureflipCore` class separating expensive resources from the public handle.

### Changed

- `FeatureflipClient` is now a thin handle over `SharedFeatureflipCore`. All evaluation, flush, and dispose operations delegate to the core.
- `Featureflip.Client.Extensions.DependencyInjection.AddFeatureflip` overloads now route through `FeatureflipClient.Get()` internally. No public API changes.

## 1.0.1

Previous release.

## 1.0.0

Initial stable release.

## 0.1.0

Initial release.
