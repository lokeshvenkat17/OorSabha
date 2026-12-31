namespace Villora.Modules.Moderation;

public sealed class TextReport
{
    public Guid Id { get; set; }
    public Guid VillageId { get; set; }
    public Guid TargetId { get; set; }
    public Guid ReporterId { get; set; }
    public Guid RequestId { get; set; }
    public required string Category { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? Decision { get; set; }
    public string? Ticket { get; set; }
}
