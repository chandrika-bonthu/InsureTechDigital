# Appendix C: Peer Design Review

**To:** Senior contractor

**Subject:** Claims status-change and notification proposal

Hi,

The proposal has a useful goal: keep the adjuster flow small and make status changes easy to understand. I would keep that focused experience and the customer-facing progress view, but I would change the consistency and delivery boundaries before implementation.

## Keep

- A straightforward adjuster workflow that shows the current status and its history.
- A separate, plain-language customer progress view.
- A small initial lifecycle slice rather than expanding into unrelated claim workflows.

## Change

- Do not use browser `localStorage` as authoritative claim state, or submit the whole claim with `PUT`. Multiple adjusters or devices can have stale copies and overwrite one another.
- Do not rely on UI-only transition checks. A client can be stale or bypassed; the API must validate every transition and return the valid next statuses for the UI to offer.
- Do not call the notification vendor inline with the status request. A slow or unavailable vendor must not block or undo the adjuster's change.
- Five-second polling adds avoidable load and still does not guarantee fresh state. Prefer refresh on entry, a manual refresh, and modest visible-page polling with clear stale/error feedback.
- The proposal needs explicit conflict handling, an audit record for each change, durable notification work, and idempotent retries; otherwise concurrent edits can be lost and vendor outages can lose or duplicate messages.

## Propose instead

Use a versioned status command with the expected claim version (or `If-Match`). The API validates the transition and atomically writes the new status, actor/from/to audit entry, and any required notification to a durable outbox. A background worker delivers outbox jobs with leases, bounded backoff/`Retry-After`, and a stable idempotency key. Keep queued, retrying, sent, and failed states visible to adjusters; require contact correction before retrying a no-contact failure. Return a conflict for stale versions so the adjuster can refresh and choose again.

This adds a little server-side structure but keeps the screen simple while protecting the claim record and customer notification flow. I would confirm the notification mapping against Appendix A before release, particularly any blank transition cell.

Thanks, Claims vertical-slice review
