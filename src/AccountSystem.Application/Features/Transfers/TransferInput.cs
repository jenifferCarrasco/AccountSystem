namespace AccountSystem.Application.Features.Transfers;

public class TransferInput
{
    public Guid SourceAccountId { get; set; }
    public Guid DestinationAccountId { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
}
