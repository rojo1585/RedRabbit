# RedRabbit — Action Plan

Plan derived from the technical review of 2026-12-12 (baseline: `main` @ `90a1a76`, clean build, 191 unit tests green).
Every task has a stable ID used in branches, commits, PRs and issues (`fix/RR-B01-batch-dlq`), and a GitHub issue with labels `phase-N`, type and `effort:S/M/L`, plus a release milestone.

**Legend**
- **Effort:** S (≤ ½ day) · M (1–2 days) · L (3+ days)
- **Release:** the version a task can ship in under SemVer (`1.0.x` patch, `1.x` minor, `2.0` breaking)
- **∥** = can run in parallel with other tasks of the same phase (touches different files)
- Every task must meet the *Definition of done* at the end.

---

## Phases at a glance

| Phase | Goal | Tasks | Release |
|---|---|---|---|
| 0 | Quality baseline (safety net before touching code) | RR-Q01 … RR-Q04 | — |
| 1 | Correctness bugs | RR-B01 … RR-B11 | 1.0.2 / 1.1.0 |
| 2 | Performance, async and parallelism | RR-P00 … RR-P10 | 1.1.0 |
| 3 | Design refactor (SOLID / DRY) | RR-D01 … RR-D05 | 1.2.0 |
| 4 | Features for a complete product | RR-F01 … RR-F09 | 1.2.0 / 1.3.0 |
| 5 | Breaking changes (collected for 2.0) | RR-X01 … RR-X05 | 2.0.0 |

```
Phase 0 ──► Phase 1 ──► Phase 2 ──► Phase 3 ──► Phase 4
               │                      ▲
               └── B01 is fixed at ───┘ the root by D03 (partial batch results)
Phase 5: collected on a `next` branch and shipped as 2.0.0-preview.N
```

---

## Phase 0 — Quality baseline

Done first so that the changes in later phases are protected by CI.

| ID | Issue | Task | Files | Effort | ∥ |
|---|---|---|---|---|---|
| RR-Q01 | [#32](https://github.com/rojo1585/RedRabbit/issues/32) | `Directory.Build.props` + `.editorconfig` with `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, CA1310/CA2007/CA2016 as errors | root, `src/`, `tests/` | S | ∥ |
| RR-Q02 | [#33](https://github.com/rojo1585/RedRabbit/issues/33) | `Microsoft.CodeAnalysis.PublicApiAnalyzers` with `PublicAPI.Shipped.txt` generated from 1.0.1 | `src/RedRabbit.csproj` | S | ∥ |
| RR-Q03 | [#34](https://github.com/rojo1585/RedRabbit/issues/34) | CI: test matrix net8/net9/net10 × RabbitMQ 3.13/4.x; coverage report (coverlet + summary) | `.github/workflows/dotnet-test.yml`, `tests/*.csproj`, `RabbitMqFixture.cs` | M | ∥ |
| RR-Q04 | [#35](https://github.com/rojo1585/RedRabbit/issues/35) | Update dependencies: `Microsoft.Extensions.*` to latest 8.0.x; xunit, Test.Sdk, coverlet; remove leftover `<Folder Include>` and rename `Unit/Zerialization` → `Unit/Serialization` | `src/RedRabbit.csproj`, `tests/` | S | ∥ |

**Exit criteria:** CI green across the whole matrix; any public API change fails the build unless recorded.

---

## Phase 1 — Correctness bugs

Each bug is fixed **with a test that reproduces it first** (red → green).

| ID | Issue | Bug | Location | Fix | Test | Effort | Release |
|---|---|---|---|---|---|---|---|
| RR-B01 | [#36](https://github.com/rojo1585/RedRabbit/issues/36) | The batch consumer decides retry/DLQ with the batch's `Max(RetryCount)`: fresh messages are dead-lettered together with an exhausted one | `NamedBatchRabbitConsumer.cs:411` | Decide per message: messages with attempts left → retry queue with their own delay; exhausted ones → NACK without requeue + `IDeadLetterHandler` | Integration: batch with 1 message on its last attempt + 2 fresh → only 1 in the DLQ | M | 1.0.2 |
| RR-B02 | [#37](https://github.com/rojo1585/RedRabbit/issues/37) | If the batch dispatch loop fails, the consumer hangs and the health check stays Healthy | `NamedBatchRabbitConsumer.cs:157-164` | Include `dispatchTask` in the `WhenAny`; on failure, close the channel and reconnect | Fault the loop → the consumer recovers | S | 1.0.2 |
| RR-B03 | [#38](https://github.com/rojo1585/RedRabbit/issues/38) | `PublishedAt` is parsed with the current culture and converted to local time | `NamedRabbitConsumer.cs:921` (and its batch copy) | `DateTimeOffset.TryParse(s, InvariantCulture, RoundtripKind)` → `UtcDateTime` | Unit with `CultureInfo.CurrentCulture = "es-MX"` and a non-UTC time zone | S | 1.0.2 |
| RR-B04 | [#39](https://github.com/rojo1585/RedRabbit/issues/39) | The consumer declares the exchange without arguments; it clashes (406) with a producer that has them | `TopologyDeclarator.cs:53` | Add `ExchangeArguments` to `RabbitConsumerOptions`; validate that producer and consumer of the same exchange agree on type and arguments | Validation unit + integration with `alternate-exchange` | S | 1.1.0 |
| RR-B05 | [#40](https://github.com/rojo1585/RedRabbit/issues/40) | Synchronous scopes (`CreateScope`) for upgraders and the DLQ handler fail with `IAsyncDisposable`-only services | `NamedRabbitConsumer.cs:427, 798` + batch | `await using var scope = _scopeFactory.CreateAsyncScope()` | Unit with an async-only scoped service | S | 1.0.2 |
| RR-B06 | [#41](https://github.com/rojo1585/RedRabbit/issues/41) | Redundant concurrency semaphore; its cancellation counts a spurious retry and the drain miscounts in-flight handlers | `NamedRabbitConsumer.cs:120-124, 326-332, 453-475` | Remove `_concurrencyLimiter`; concurrency comes from `consumerDispatchConcurrency`; drain always uses `_inFlightCount` | Existing `GracefulShutdownTests` + `MaxConcurrentHandlers_*` | S | 1.0.2 |
| RR-B07 | [#42](https://github.com/rojo1585/RedRabbit/issues/42) | Event name comes from `typeof(TEvent)`: publishing through `object`/an interface sends the wrong name | `NamedRabbitPublisher.cs:665` | Resolve with `@event.GetType()` (cache per runtime type); per element in batches | Unit: `PublishAsync<object>(new OrderCreated())` → header `order-created` | S | 1.0.2 |
| RR-B08 | [#43](https://github.com/rojo1585/RedRabbit/issues/43) | Retry-queue publish failure → immediate NACK with requeue (hot loop) | `NamedRabbitConsumer.cs:676-679`, batch `:515-518` | Back off before the NACK, or short-circuit: if the retry queue is missing (return), log once + metric | Integration with the retry queue deleted | S | 1.1.0 |
| RR-B09 | [#44](https://github.com/rojo1585/RedRabbit/issues/44) | `AddRabbitHandler<T>("key")` does not validate the key: a typo sends everything to the DLQ | `HandlerRegistration.cs`, `ValidateRabbitMqSettings.cs` | Startup validation: every `HandlerRegistration.ConsumerKey` must exist and its mode (batch vs single) must match | Unit in `ServiceCollectionExtensionsTests` | S | 1.1.0 * |
| RR-B10 | [#45](https://github.com/rojo1585/RedRabbit/issues/45) | Retry queue name collisions (sub-second delays or delays that round to the same second) → 406 | `ValidateRabbitMqSettings.cs` | Validate that the resulting retry queue names are unique; reject non-whole-second delays with a clear message | Validation unit | S | 1.1.0 |
| RR-B11 | [#46](https://github.com/rojo1585/RedRabbit/issues/46) | Minor fixes (one PR): `StartsWith("x-", StringComparison.Ordinal)` and no empty dictionary allocation in `ExtractCustomHeaders`; observe the exception of `_ = connToClose.CloseAsync()` (`ManagedConnection.cs:333`); copy `OriginalBody` in `DeadLetterMessage` (`.ToArray()`); pass a `CancellationToken` to `IDeadLetterHandler` | several | — | Unit reading `OriginalBody` after delivery | S | 1.0.2 |

\* RR-B09 makes startup fail where there used to be only warnings: record it in the CHANGELOG as a behaviour fix.

**Exit criteria:** release `1.0.2` with B01, B02, B03, B05, B06, B07 and B11; the rest ships in `1.1.0`.

---

## Phase 2 — Performance, async and parallelism

Measure before optimizing: **RR-P00** creates the benchmarks project and records the baseline in its PR.

| ID | Issue | Improvement | Location | Approach | Expected gain | Effort | ∥ |
|---|---|---|---|---|---|---|---|
| RR-P00 | [#47](https://github.com/rojo1585/RedRabbit/issues/47) | Benchmarks project + baseline | `benchmarks/` | BenchmarkDotNet + Testcontainers, real broker | Reference numbers | M | — |
| RR-P01 | [#48](https://github.com/rojo1585/RedRabbit/issues/48) | Topology declared on **every** publish | `NamedRabbitPublisher.cs:612` | Declare once per channel (`ConditionalWeakTable<IChannel, object>` or a `PooledChannel` wrapper with a flag); re-declared when a new channel is created after reconnection | −1 round trip per message | S | ∥ |
| RR-P02 | [#49](https://github.com/rojo1585/RedRabbit/issues/49) | Sequential batch publish, waits for every confirm | `NamedRabbitPublisher.cs:293-327, 433-456` | v7 pipelining: start `BasicPublishAsync` calls and await the `ValueTask`s in windows (e.g. 256 outstanding confirms) | Batch throughput with confirms ×5–10 | M | ∥ |
| RR-P03 | [#50](https://github.com/rojo1585/RedRabbit/issues/50) | Reconnection detected by polling every 200 ms | `ManagedConnection.cs:143-163` | "Connected" TCS completed and replaced under `_lock` on every (re)connection; `CreateChannelAsync` awaits it with a timeout | Lower latency and CPU during reconnection | S | ∥ |
| RR-P04 | [#51](https://github.com/rojo1585/RedRabbit/issues/51) | Drain polling every 100 ms with `DateTime.UtcNow` | `NamedRabbitConsumer.cs:287-297, 1045-1052` | TCS completed when `_inFlightCount` drops to 0 + injected `TimeProvider` | Exact shutdown, tests without real waits | S | ∥ |
| RR-P05 | [#52](https://github.com/rojo1585/RedRabbit/issues/52) | Headers decoded several times per message | both consumers | `readonly struct DeliveryHeaders` parsed once per delivery | Fewer allocations per message | S | — (used by D02) |
| RR-P06 | [#53](https://github.com/rojo1585/RedRabbit/issues/53) | Double JSON parsing (envelope → cloned `JsonElement` → type) | `SystemTextJsonSerializer.cs` | Generic `MessageEnvelope<T>` or `Utf8JsonReader` up to `payload` | −1 parse and −1 `JsonDocument` per message | M | ∥ |
| RR-P07 | [#54](https://github.com/rojo1585/RedRabbit/issues/54) | Consumer reconnection with a fixed 2 s and endless retries on fatal errors | `RunAsync` in both consumers | Exponential backoff with jitter; 403/404/406 → `Faulted` state visible in the health check (RR-F03) | No log spam; config errors visible | S | ∥ |
| RR-P08 | [#55](https://github.com/rojo1585/RedRabbit/issues/55) | Batch retries and DLQ handled one by one with a 1-channel pool | `NamedBatchRabbitConsumer.cs:101, 510-541` | Pool sized to the batch (max 8) + pipelined publishing (reuses P02) | Parallel batch retry | S | after P02 |
| RR-P09 | [#56](https://github.com/rojo1585/RedRabbit/issues/56) | Logging without source generation; retries at `Information` | all of `Infrastructure/` | `[LoggerMessage]` in `static partial class Log` classes; per-message logs → `Debug` | Fewer allocations and less noise | M | ∥ |
| RR-P10 | [#57](https://github.com/rojo1585/RedRabbit/issues/57) | Micro-optimizations (one PR) | `NamedRabbitPublisher.cs` | Reuse `CancellationTokenSource` with `TryReset` for confirms; `Guid.CreateVersion7()` on net9+ (`#if NET9_0_OR_GREATER`) | Fewer allocations | S | ∥ |

**Exit criteria:** before/after benchmarks in the `1.1.0` release PR; no regressions in `GracefulShutdownTests`.

---

## Phase 3 — Design refactor (SOLID / DRY)

No public API changes (enforced by RR-Q02).

| ID | Issue | Refactor | Detail | Effort |
|---|---|---|---|---|
| RR-D01 | [#58](https://github.com/rojo1585/RedRabbit/issues/58) | **`IChannelLease`** in the publisher | "Rent from pool" / "create and close" strategy behind an `IAsyncDisposable` interface; the 4 publish methods become 2 (single and batch) | M |
| RR-D02 | [#59](https://github.com/rojo1585/RedRabbit/issues/59) | **Shared `DeliveryProcessor`** | Header parsing (P05) → handler resolution → deserialization + upgrade → retry/DLQ decision → ACK/NACK. Used by both consumers | L |
| RR-D03 | [#60](https://github.com/rojo1585/RedRabbit/issues/60) | **Partial batch results** | `IBatchRabbitHandler` can flag per-item failures (`BatchResult` or `context.MarkFailed(i)`); only those are retried. Fixes RR-B01 at the root. New optional interface so the current one keeps working | M |
| RR-D04 | [#61](https://github.com/rojo1585/RedRabbit/issues/61) | **`ConsumerSupervisor`** | One place for the channel loop, reconnection with backoff (P07), drain (P04) and health state | M |
| RR-D05 | [#62](https://github.com/rojo1585/RedRabbit/issues/62) | **Dead code cleanup** | Remove `HandlerTypeRegistry.Freeze()` and the impossible duplicate-connection validation; mark unused public API `[Obsolete]` (`IIntegrationEvent`, empty `MessageEnvelope` fields) for removal in 2.0 | S |

Order: D05 → D01 ∥ D04 → D02 → D03. When done, update `CONCURRENCY.md` (invariants and component table) and remove "Duplicated consumer code" from `STATUS.md`.

---

## Phase 4 — Features for a complete product

| ID | Issue | Feature | Detail | Effort | Release |
|---|---|---|---|---|---|
| RR-F01 | [#63](https://github.com/rojo1585/RedRabbit/issues/63) | Custom headers and caller-supplied `MessageId` on publish | `PublishOptions.Headers`, `PublishOptions.MessageId`; `CorrelationId` applied to batches too | S | 1.2.0 |
| RR-F02 | [#64](https://github.com/rojo1585/RedRabbit/issues/64) | Consume middleware / filters | Chained `IConsumeFilter` (logging, validation, user idempotency/inbox) | M | 1.2.0 |
| RR-F03 | [#65](https://github.com/rojo1585/RedRabbit/issues/65) | Per-consumer health check + readiness | Channel state and last error per consumer; `WaitForConnectionOnStartup` option | M | 1.2.0 |
| RR-F04 | [#66](https://github.com/rojo1585/RedRabbit/issues/66) | Connection improvements | `ClientProvidedName`; `amqp(s)://` URI; endpoint list for cluster failover; backoff jitter | M | 1.2.0 |
| RR-F05 | [#67](https://github.com/rojo1585/RedRabbit/issues/67) | Metrics through `IMeterFactory` + gauges | Connection state, in-flight handlers, pooled channels | S | 1.2.0 |
| RR-F06 | [#68](https://github.com/rojo1585/RedRabbit/issues/68) | Keyed services for `IDeadLetterHandler` | Resolve only the consumer's handler instead of instantiating all of them | S | 1.2.0 |
| RR-F07 | [#69](https://github.com/rojo1585/RedRabbit/issues/69) | Safe logging | Remove `TryAddSingleton<ILoggerFactory, NullLoggerFactory>` (`RabbitMqBuilder.cs:143`) | S | 1.2.0 |
| RR-F08 | [#70](https://github.com/rojo1585/RedRabbit/issues/70) | Docs and samples | `samples/` (Web API + Worker), `CHANGELOG.md`, tuning section in the README with benchmark figures | M | 1.3.0 |
| RR-F09 | [#71](https://github.com/rojo1585/RedRabbit/issues/71) | Missing concurrency tests (`CONCURRENCY.md`) | Broker outage under load and channel-pool exhaustion, with Testcontainers (pause/restart the container) | M | 1.2.0 |

---

## Phase 5 — Breaking changes (2.0)

Collected on the `next` branch and published as `2.0.0-preview.N` (a channel `publish.yml` already supports).

| ID | Issue | Change | Reason |
|---|---|---|---|
| RR-X01 | [#72](https://github.com/rojo1585/RedRabbit/issues/72) | Rename `MaxRetries` → `MaxAttempts` (or change its meaning to "retries") and stop declaring unused retry queues | Today `MaxRetries=3` makes 2 retries and declares a `retry.30s` queue that is never used |
| RR-X02 | [#73](https://github.com/rojo1585/RedRabbit/issues/73) | Metric durations in seconds (`s`) | OpenTelemetry convention; breaks existing dashboards |
| RR-X03 | [#74](https://github.com/rojo1585/RedRabbit/issues/74) | Remove `IIntegrationEvent` and the empty `MessageEnvelope` fields | Dead code marked `[Obsolete]` in RR-D05 |
| RR-X04 | [#75](https://github.com/rojo1585/RedRabbit/issues/75) | Generic invokers (`HandlerInvoker<TEvent>`) instead of `Expression.Compile`; `HostOptions` without reflection | Enables `IsAotCompatible` / trimming and is faster |
| RR-X05 | [#76](https://github.com/rojo1585/RedRabbit/issues/76) | Per-instance `ActivitySource` instead of a static one | Removes the "one tracing name per process" limitation |

---

## Definition of done (applies to every task)

1. A new test that fails without the change and passes with it (bugs), or covers the new behaviour (features).
2. Build with zero warnings and CI green across the whole matrix (RR-Q03).
3. `PublicAPI.Unshipped.txt` updated if the public API changes.
4. `README.md`, `STATUS.md` and `CONCURRENCY.md` updated if behaviour, a limitation or an invariant changes.
5. `CHANGELOG.md` entry with the task ID.
6. One branch and PR per task (or per group of related S tasks), named `type/RR-XNN-description`.

## Tracking

| Phase | Status |
|---|---|
| 0 — Quality baseline | ☐ in progress |
| 1 — Bugs | ☐ pending |
| 2 — Performance | ☐ pending |
| 3 — Design | ☐ pending |
| 4 — Features | ☐ pending |
| 5 — 2.0 | ☐ pending |
