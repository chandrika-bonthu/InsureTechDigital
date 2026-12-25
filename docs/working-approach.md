# AI Working Approach

For each significant AI interaction:

1. **Prompted outcome:** I stated the feature or change requested.
2. **Accepted scope:** I kept claims lifecycle, persistence, concurrency, notification state, both screens, and contract documentation in scope. I avoided authentication, real vendors, webhooks, and deployment.
3. **Challenges:** The starter was two empty applications; the UI and API contracts did not exist. Angular server prerendering also required parameterized routes to use client rendering.
4. **Overcome:** I built a standalone Angular UI, a SQLite-backed ASP.NET API, and a hosted notification worker. I used existing Angular and .NET tooling and verified builds and API responses.
5. **Assumptions:** Appendix A/B values not supplied as machine-readable files were represented in the seed and lifecycle model. Notification for blank Awaiting Documents transitions was not invented.
6. **Remaining work:** Add production authentication, real vendor integration, webhook reconciliation, automated integration tests, and accessibility review.
