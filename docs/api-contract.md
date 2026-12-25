# Claims API Contract

## Contract ownership and evolution

The backend/API maintainers own this contract and must update it with any API or data-model change. The Angular adjuster and customer applications consume it; they must not implement lifecycle rules as the authority. Changes to routes, payloads, errors, or status behavior should update this document and relevant API/frontend contract tests in the same change.

The current API uses `/api` without an explicit version prefix. Compatible additions may add optional response fields or new endpoints while preserving existing meanings. Do not remove or rename fields, make optional fields required, change existing status meanings, or change error semantics without a migration plan. New status values can break exhaustive consumers, so coordinate them with all clients. For a breaking change, introduce a versioned contract (for example `/api/v2`), support the previous version during a communicated deprecation period, and then remove it only after consumers have migrated.

JSON property names below use camelCase. The complete logical entities and persistence relationships are in [data-model.md](./data-model.md).

## Authentication and authorization

Production authentication is not configured. In Development, adjuster-only status updates, contact reads/updates, and notification retries require `X-Demo-Adjuster: adjuster-1` or `X-Demo-Adjuster: adjuster-2`. These demo identities are not secure authentication. Those operations return `401` outside Development until a trusted authentication provider is integrated. Claim list/detail and customer-safe reads are not gated by this demo identity.

## Endpoints

| Method and path | Purpose | Success |
|---|---|---|
| `GET /api/health` | Service health | `200` |
| `GET /api/claims` | Adjuster-facing claim list | `200 Claim[]` |
| `GET /api/claims/{id}` | Adjuster-facing claim detail, including history, notifications, and `allowedStatuses` | `200 Claim`; `404` if absent |
| `GET /api/claims/{id}/customer` | Customer-safe progress view | `200 CustomerClaim`; `404` if absent |
| `GET /api/claims/{id}/contact` | Read contact address; response uses `Cache-Control: no-store` | `200 ContactDetailsResponse`; `401` or `404` |
| `PATCH /api/claims/{id}/status` or `POST /api/claims/{id}/status` | Change status using the command below | `200 Claim`; `400`, `401`, `404`, or `409` |
| `PATCH /api/claims/{id}/contact` | Update or clear contact address | `200 Claim`; `400`, `401`, or `404` |
| `POST /api/claims/{id}/notifications/{notificationId}/retry` | Requeue a failed notification | `200 Claim`; `401`, `404`, or `409` |

### Status command

Send the requested status and the version last read:

```json
{
  "status": "Approved",
  "version": 3,
  "rejectionReason": null
}
```

`version` is required unless a valid integer version is supplied in `If-Match` (for example `If-Match: "3"`). If both are supplied, a valid `If-Match` value is used. A successful response contains the updated `Claim` and `ETag` with the new version. The version check and status write are atomic; stale updates return `409 Conflict` and include the current claim in the error response when it still exists.

`status` must be a known lifecycle status and a valid next status for the claim's current state. A rejection requires a non-empty `rejectionReason`. Other status changes clear any existing rejection reason. The server returns `allowedStatuses` on adjuster list/detail claims; clients should offer those choices and still handle server validation errors.

### Lifecycle and notification behavior

| Current status | Allowed next statuses | Notification queued |
|---|---|---|
| Lodged | Under Assessment, Rejected | Yes |
| Under Assessment | Awaiting Documents, Approved, Rejected | For Approved and Rejected |
| Awaiting Documents | Under Assessment | Yes |
| Approved | Repair in Progress, Settled | Yes |
| Repair in Progress | Settled | Yes |
| Settled | None (terminal) | No |
| Rejected | None (terminal) | No |

The implementation does not queue a notification for the transition to Awaiting Documents; confirm that this matches Appendix A if its notification cell is unspecified.

### Contact update and notification retry

Contact update body:

```json
{ "contactAddress": "customer@example.test" }
```

The address must be a valid email address. A `null` or blank value clears it. Contact address is excluded from claim JSON; use the protected contact endpoint to read it.

Retry requeues only a `Failed` notification and requires a valid contact address. A missing address returns `409`; a missing claim/notification returns `404`; a notification in any other state returns `409`. A successful retry returns the adjuster-facing claim. The retry starts a new delivery cycle for the same notification ID.

## Response shapes

`Claim` is the adjuster-facing entity: `id`, `customerName`, `policyNumber`, `status`, `allowedStatuses`, `rejectionReason`, `version`, `updatedAt`, `history`, and `notifications`. `contactAddress` is never included in this object.

An adjuster history item contains `fromStatus`, `toStatus`, `changedAt`, `changedBy`, and nullable `reason`. The initial seeded status has a null `fromStatus`. Migrated legacy rows use `changedBy: "legacy"` because their original actor was not recorded. New status changes record the validated Development adjuster ID.

The customer-safe response contains only:

```json
{
  "id": "CLM-1001",
  "status": "Lodged",
  "rejectionReason": null,
  "updatedAt": "2026-01-01T12:00:00+00:00",
  "history": [
    { "status": "Lodged", "changedAt": "2026-01-01T12:00:00+00:00" }
  ]
}
```

Customer history entries expose only `status` and `changedAt`; customer responses omit customer/policy/contact details, version, actor identity, and notifications.

Each notification item contains `id`, `claimId`, `transition`, `status` (the transition's target status), `queuedAt`, `state`, `attemptCount`, nullable `deliveredAt`, nullable `nextAttemptAt`, and nullable `error`. `contactAddress` is excluded. States are `Queued`, `Processing`, `Retrying`, `Sent`, and `Failed`.

## Errors

Errors use `{"message":"..."}`. A version conflict may also include `claim` with the current adjuster-facing claim. Relevant status-command errors are:

- `400` — unknown status, invalid transition, missing version, or missing rejection reason.
- `401` — missing/invalid Development demo identity, or no production authentication configured.
- `404` — claim or notification not found.
- `409` — stale version, retry without valid contact details, or retry of a notification that is not failed.

## Persistence and notifications

Claims, history, and notification jobs are stored in SQLite (`api/data/claims.db`). A status update, audit history entry, and any notification job are committed in one transaction. Delivery runs asynchronously, so the status request does not wait for the vendor and a delivery outage does not undo the status change.

The worker uses persisted jobs and processing leases, honors `Retry-After` when supplied, and otherwise applies backoff for up to five automatic attempts. Failed jobs remain visible and can be manually retried after contact correction. Missing/invalid contact details fail without a vendor attempt and do not increase the attempt count (zero for the seeded no-contact notification). The vendor stub persists acceptance receipts keyed by notification ID so retries and restarts do not duplicate accepted stub notifications. Real vendor integration must preserve idempotency at the vendor boundary; the system does not claim universal exactly-once delivery.
