namespace AccountSystem.Application.Features.Transfers;

public class TransferDto
{
    public Guid Id { get; set; }
    public Guid SourceAccountId { get; set; }
    public Guid DestinationAccountId { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset Date { get; set; }
    public decimal SourceBalanceAfter { get; set; }
    public decimal DestinationBalanceAfter { get; set; }
}
