# Claims Vertical Slice: Scope and Assumptions

## Scope

Build a persisted claims API, an adjuster screen for claim status/history, and a customer-safe progress tracker. Enforce Appendix A's transitions on the server: Lodged to Under Assessment or Rejected; Under Assessment to Awaiting Documents, Approved, or Rejected; Awaiting Documents to Under Assessment; Approved to Repair in Progress or Settled; Repair in Progress to Settled. Settled and Rejected are terminal; rejection requires a reason. Every successful change gets an audit record and queues any required notification. Seed CLM-1001, CLM-1002, and CLM-1003 as specified in Appendix B.

## Assumptions and design

Appendices A-C are authoritative. Notify on the transitions marked Yes in A; confirm the blank Awaiting Documents notification cell rather than silently inventing a rule. The API, not the UI, validates transitions. Use a command-style status endpoint with a version/ETag check so simultaneous adjuster updates conflict instead of overwriting. Persist the status change, audit entry, and notification job together; deliver asynchronously through a vendor interface with retries and idempotency keys. A vendor outage must not fail the status change. Make CLM-1003's undeliverable notification visible to the adjuster. Do not rely on browser localStorage or five-second polling as the source of truth.

The local vendor stub models accepted responses, durable idempotency receipts, intermittent 503s,
200 ms–3 s latency, and 429 responses with `Retry-After`. Webhook delivery outcomes are a stretch
goal; the core slice records queued, processing, retrying, sent, and failed states. Transient errors
retry with backoff up to five times, after which an adjuster can manually retry. Missing/invalid
contact details fail without attempting delivery; for CLM-1003, the adjuster adds a valid contact
address before manually retrying. Customer responses omit internal details.

## Deliberate exclusions and priorities

This is not a complete claims platform. Defer real vendor integration, unrelated claim workflows, webhook outcomes, and deployment polish. Prioritize lifecycle correctness, persistence, audit/concurrency, reliable notifications, then both accessible screens. If time is short, defer visual refinement, not server validation or visible failure states.

## With more time

Add production authentication/authorization, monitoring, webhook reconciliation, and broader integration/accessibility testing.

## Implementation note

The implementation uses SQLite at `api/data/claims.db`, with status updates, history, and notification jobs in one transaction. The API exposes command and ETag concurrency, and the Angular app provides adjuster and customer routes.
