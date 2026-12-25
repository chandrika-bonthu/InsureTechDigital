# Claims Data Model

This document describes the logical model persisted by the API and exposed through its contracts. SQLite stores claims, audit history, notification jobs, and vendor-stub idempotency receipts. A claim has many history entries and notification jobs. Status, history, and any resulting notification job are written atomically.

## Claim

| Field | Type | Meaning |
|---|---|---|
| `id` | string | Stable claim identifier (for example `CLM-1001`). |
| `customerName` | string | Customer display name; adjuster-facing only. |
| `policyNumber` | string | Policy identifier; adjuster-facing only. |
| `contactAddress` | nullable string | Stored customer email; never serialized in a Claim response. Read separately through the adjuster contact endpoint. |
| `status` | string | Current lifecycle state. |
| `allowedStatuses` | string array | Server-calculated valid next states; empty for terminal states. |
| `rejectionReason` | nullable string | Required when entering `Rejected`; otherwise null. |
| `version` | integer | Optimistic concurrency token, incremented on each successful status change. |
| `updatedAt` | date-time | UTC time of the latest status update. |
| `history` | HistoryEntry array | Audit history, including initial status. |
| `notifications` | NotificationJob array | Notification records associated with the claim. |

The status values are `Lodged`, `Under Assessment`, `Awaiting Documents`, `Approved`, `Repair in Progress`, `Settled`, and `Rejected`. `Settled` and `Rejected` are terminal. The API is authoritative for allowed transitions.

## HistoryEntry (audit record)

| Field | Type | Meaning |
|---|---|---|
| `fromStatus` | nullable string | Previous state; null for the initial claim status. |
| `toStatus` | string | State recorded by this entry. |
| `changedAt` | date-time | UTC time of the change. |
| `changedBy` | string | Actor identifier; new changes use the validated adjuster identity. |
| `reason` | nullable string | Rejection reason when applicable. |

Legacy history without an actor is represented as `changedBy: "legacy"` rather than inventing an identity. Seeded initial history uses `system-seed`.

## NotificationJob

| Field | Type | Meaning |
|---|---|---|
| `id` | string | Stable notification identifier, also used as the vendor-stub idempotency key. |
| `claimId` | string | Parent claim identifier. |
| `transition` | string | Transition that caused the notification, formatted as `from -> to`. |
| `status` | string | Target claim status for that transition. |
| `queuedAt` | date-time | UTC time the job was created. |
| `state` | string | `Queued`, `Processing`, `Retrying`, `Sent`, or `Failed`. |
| `attemptCount` | integer | Automatic delivery attempts; missing/invalid contact does not increment the count (the seeded no-contact job remains at zero). |
| `deliveredAt` | nullable date-time | UTC acceptance time when sent. |
| `nextAttemptAt` | nullable date-time | Scheduled retry time when retrying. |
| `contactAddress` | nullable string | Internal delivery destination; excluded from serialized notification responses. |
| `error` | nullable string | Latest failure reason, if any. |

Manual retry is allowed only from `Failed`, after a valid contact address is available; it resets the delivery cycle for that job. The worker's lease fields and the vendor receipt table are persistence/processing details, not public API fields.

## Customer-safe projection

`CustomerClaim` is a deliberate projection rather than a serialized `Claim`. It contains `id`, `status`, nullable `rejectionReason`, `updatedAt`, and a history array of `{ status, changedAt }`. It excludes contact details, customer and policy data, version, adjuster identity, and notification data.
