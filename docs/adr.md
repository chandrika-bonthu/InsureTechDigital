# ADR: Claims State, Persistence, Concurrency, and Delivery

- **Status:** Accepted for this vertical slice
- **Decision owners:** API maintainers; frontend maintainers are contract consumers

## Context

The slice needs persistent claim state, audit history, conflict detection for concurrent adjusters, and customer notifications that survive API restarts without making a status update depend on vendor availability.

## Decision

- Persist claims, history, notification jobs, leases, and vendor-stub receipts in SQLite. Keep SQL and transaction details behind `IClaimRepository`; the service owns lifecycle validation and customer-safe projection.
- Use an integer version as an optimistic concurrency token. Require the caller's expected version (or `If-Match`) and conditionally update the claim, so stale writes return `409 Conflict` rather than silently overwriting newer state.
- Commit the status change, audit entry, and required notification job in one database transaction.
- Deliver notifications asynchronously from durable jobs. Use leases to recover interrupted work, bounded automatic retries with backoff/`Retry-After`, and a stable notification ID as the stub idempotency key. Keep exhausted jobs visible and manually retryable after contact correction.
- Keep the API authoritative for transition validation. The UI uses server-provided `allowedStatuses` for usability, not enforcement.
- Store actor, from/to statuses, timestamp, and reason in audit history. Development uses explicitly non-secure demo identities; production status changes remain unavailable until trusted authentication exists.
- Return a customer-safe projection rather than the adjuster-facing entity.

## Alternatives considered and rejected

- **Synchronous vendor call in the status request:** rejected because vendor latency or outage could block/fail the adjuster's status change and a crash between status persistence and delivery could lose the notification. A transactional queue decouples the request and preserves pending work.
- **In-memory queue or browser localStorage as the notification/state source:** rejected because process restarts or different clients would lose or diverge from authoritative state. Durable server-side storage is required.
- **Last-write-wins updates without a version check:** rejected because concurrent adjusters could silently overwrite each other's changes. Optimistic concurrency surfaces the conflict for a deliberate refresh/retry.
- **A separately operated database such as PostgreSQL for this slice:** rejected to keep the local vertical slice runnable without provisioning database infrastructure. Revisit this choice if deployment requires multiple API instances, higher write concurrency, or operational database guarantees beyond SQLite.

## Consequences

SQLite keeps local setup simple and survives restarts, while repository abstraction limits database coupling. Version checks and audit history add explicit conflict handling and traceability. The durable worker may deliver after a delay; the UI must show pending and failed states. Stub receipts demonstrate idempotency, but a real vendor must support a compatible idempotency mechanism. Production authentication and multi-instance database behavior remain deployment decisions.

## Contract evolution

The API maintainers own the contract and its compatibility policy; frontend clients consume it. See [api-contract.md](./api-contract.md) for the current unversioned routes, compatible-change rules, and breaking-change/deprecation approach.
