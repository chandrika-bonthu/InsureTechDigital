using System.Text.Json.Serialization;

public sealed class Claim
{
    public string Id { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string PolicyNumber { get; set; } = "";
    [JsonIgnore]
    public string? ContactAddress { get; set; }
    public string Status { get; set; } = "Lodged";
    public List<string> AllowedStatuses { get; set; } = [];
    public string? RejectionReason { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<HistoryEntry> History { get; set; } = [];
    public List<NotificationJob> Notifications { get; set; } = [];
}
