# Observability

Covers PLAYBOOK sections 9.4 and the Phase 0 "logs, metrics, error tracking" item.

## Application observability (wired into the product template)

Wired in [`templates/product-template/backend/src/Infrastructure/Observability.cs`](../../templates/product-template/backend/src/Infrastructure/Observability.cs)
— two lines in `Program.cs`: `AddObservability()`, `UseObservability()`. **No new dependency:**
Serilog.AspNetCore was already referenced and the exception handler is .NET 8's own
`IExceptionHandler`. All of it runs with no cloud account.

| | State | What exists |
|---|---|---|
| **Structured logging** | **done** 2026-12-02 | JSON to stdout (`CompactJsonFormatter`), so the container runtime collects it and a shipper needs no parser. |
| **Correlation ids** | **done** 2026-12-02 | Middleware pushes `TraceId` into the log context, so every line of a request carries it and one user report maps to one request. |
| **Error tracking** | **done** 2026-12-02 | `UnhandledExceptionHandler` logs the exception with method, path and trace id, then returns `false` so the standard ProblemDetails 500 is written — the exception message never reaches the client, where it could carry a schema name or a path. |
| **Metrics** | **partial** | `UseSerilogRequestLogging` emits one line per request with method, path, status and elapsed ms, so request rate, latency and error rate are all **derivable from the logs**. They are **not exported** to anything scrapable. |

**Why metrics stop there.** An exporter needs a backend to export to. A `/metrics` endpoint
pointing at nothing would look like coverage and be decoration — the same defect as the three
`dependabot.yml` files that never ran. Logs are the honest local answer; the exporter lands with
Azure Monitor (`GO-LIVE.md` §2). Marked with a `shortcut:` comment naming the upgrade.

**Scope.** This is wired into the **template**, which is what the Phase 0 item asks for. The three
existing products (`waitlist`, `songs`, `shortener`) each have their own `Program.cs` and do **not**
have it yet; retrofitting them is a per-product change, not something the template can do for them.

Verified by mutation: unregister the handler and `Exception_handler_is_registered` fails; make it
claim it handled the exception and the deferral assertion fails. 4/4 template tests pass.

## Agent observability (section 9.4)

Trace **every agent run**:

- trigger, inputs, tools called, outputs, tokens, cost, duration, result.
- Keep audit logs for every write action (PRs, comments, deployments, config changes).
- Dashboard shows **failures and anomalies**, not just averages.

## Dashboard (Phase 2 deliverable)

Flow, quality, and cost metrics — see PLAYBOOK section 11. Not built in Phase 0.

## Owner action

- [ ] Choose sinks (Azure Monitor / Application Insights assumed).
- [ ] Set alert thresholds for error rate and latency.
