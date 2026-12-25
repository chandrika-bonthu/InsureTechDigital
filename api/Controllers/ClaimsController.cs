using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/claims")]
public sealed class ClaimsController(
    IClaimsService claims,
    IConfiguration configuration,
    IHostEnvironment environment) : ControllerBase
{
    [HttpGet]
    public ActionResult<IReadOnlyList<Claim>> List()
    {
        return Ok(claims.List());
    }

    [HttpGet("{id}", Name = "GetClaim")]
    public ActionResult<Claim> Get(string id)
    {
        var claim = claims.Get(id);
        return claim is null ? NotFound(new ApiError("Claim not found")) : Ok(claim);
    }

    [HttpGet("{id}/customer")]
    public IActionResult GetCustomerView(string id)
    {
        var claim = claims.GetCustomerView(id);
        return claim is null ? NotFound(new ApiError("Claim not found")) : Ok(claim);
    }

    [HttpPatch("{id}/status")]
    [HttpPost("{id}/status")]
    public IActionResult ChangeStatus(string id, [FromBody] StatusChangeRequest request)
    {
        if (!TryGetDemoAdjuster(out var adjusterId))
            return Unauthorized(new ApiError("A valid demo adjuster identity is required"));

        if (claims.Get(id) is null)
            return NotFound(new ApiError("Claim not found"));

        var status = request.Status?.Trim() ?? "";
        var version = request.Version;
        if (Request.Headers.TryGetValue("If-Match", out var etagValues))
        {
            var raw = etagValues.ToString().Trim().Trim('"');
            if (int.TryParse(raw, out var etagVersion)) version = etagVersion;
        }

        if (version is not int expectedVersion)
            return BadRequest(new ApiError("Version is required"));

        var result = claims.ChangeStatus(id, status, expectedVersion, request.RejectionReason, adjusterId);
        if (!result.Success)
        {
            if (result.Reason == "conflict")
            {
                var current = claims.Get(id);
                if (current is not null)
                    Response.Headers.ETag = $"\"{current.Version}\"";
                return Conflict(new ApiError("The claim changed. Refresh and try again", current));
            }

            var message = result.Reason switch
            {
                "terminal" => "Terminal claims cannot change",
                "rejection-reason" => "A rejection reason is required",
                "actor-required" => "An adjuster identity is required",
                "transition" => "This status transition is not allowed",
                "unknown-status" => "Unknown claim status",
                "not-found" => "Claim not found",
                _ => "Status change failed"
            };
            if (result.Reason == "not-found") return NotFound(new ApiError(message));
            return BadRequest(new ApiError(message));
        }

        var updated = claims.Get(id)!;
        Response.Headers.ETag = $"\"{updated.Version}\"";
        return Ok(updated);
    }

    [HttpPatch("{id}/contact")]
    public IActionResult UpdateContactAddress(string id, [FromBody] ContactUpdateRequest request)
    {
        if (!TryGetDemoAdjuster(out _))
            return Unauthorized(new ApiError("A valid demo adjuster identity is required"));

        var result = claims.UpdateContactAddress(id, request.ContactAddress);
        if (!result.Success)
        {
            if (result.Reason == "not-found") return NotFound(new ApiError("Claim not found"));
            return BadRequest(new ApiError("A valid email address is required"));
        }

        return Ok(claims.Get(id));
    }

    [HttpGet("{id}/contact")]
    public IActionResult GetContactAddress(string id)
    {
        if (!TryGetDemoAdjuster(out _))
            return Unauthorized(new ApiError("A valid demo adjuster identity is required"));

        var claim = claims.Get(id);
        if (claim is null)
            return NotFound(new ApiError("Claim not found"));

        Response.Headers.CacheControl = "no-store";
        return Ok(new ContactDetailsResponse(claim.ContactAddress));
    }

    [HttpPost("{id}/notifications/{notificationId}/retry")]
    public IActionResult RetryNotification(string id, string notificationId)
    {
        if (!TryGetDemoAdjuster(out _))
            return Unauthorized(new ApiError("A valid demo adjuster identity is required"));

        var result = claims.RetryNotification(id, notificationId);
        if (!result.Success)
        {
            return result.Reason switch
            {
                "not-found" or "notification-not-found" =>
                    NotFound(new ApiError("Claim or notification not found")),
                "contact-required" =>
                    Conflict(new ApiError("Add a valid contact address before retrying")),
                _ => Conflict(new ApiError("Only failed notifications can be retried"))
            };
        }

        return Ok(claims.Get(id));
    }

    private bool TryGetDemoAdjuster(out string adjusterId)
    {
        adjusterId = Request.Headers["X-Demo-Adjuster"].ToString().Trim();
        if (!environment.IsDevelopment()) return false;

        var allowedAdjusters = configuration.GetSection("DemoAdjusters").Get<string[]>() ?? [];
        return !string.IsNullOrWhiteSpace(adjusterId)
            && allowedAdjusters.Contains(adjusterId, StringComparer.OrdinalIgnoreCase);
    }
}
