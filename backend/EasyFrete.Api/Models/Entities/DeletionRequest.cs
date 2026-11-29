using EasyFrete.Api.Models.Constants;

namespace EasyFrete.Api.Models.Entities;

public class DeletionRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid? TargetUserId { get; set; }
    public string TargetUserName { get; set; } = string.Empty;
    public string TargetUserEmail { get; set; } = string.Empty;
    public Guid? RequestedById { get; set; }
    public string RequestedByName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = DeletionRequestStatuses.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? DecidedById { get; set; }
    public string? DecidedByName { get; set; }
    public string? DecisionNotes { get; set; }
    public DateTime? DecidedAt { get; set; }
}
