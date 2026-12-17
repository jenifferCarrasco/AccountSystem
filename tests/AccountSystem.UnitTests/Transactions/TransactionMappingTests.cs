using AccountSystem.Application.Features.Transactions;
using AccountSystem.Application.Mapping;
using AccountSystem.Domain.Entities;
using AccountSystem.Domain.Enums;
using MapsterMapper;

namespace AccountSystem.UnitTests.Transactions;

public class TransactionMappingTests
{
    [Fact]
    public void MapsCreationDateAndKeepsDebitAmountPositive()
    {
        var mapper = new Mapper(ApplicationMappings.Create());
        var movement = new Transaction
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            TransferId = Guid.NewGuid(),
            CreatedDate = DateTimeOffset.UtcNow,
            Description = "Débito por transferencia",
            Type = TransactionType.Debit,
            Amount = 125.50m,
            BalanceAfter = 75m
        };

        var dto = mapper.Map<TransactionDto>(movement);

        Assert.Equal(movement.Id, dto.Id);
        Assert.Equal(movement.AccountId, dto.AccountId);
        Assert.Equal(movement.TransferId, dto.TransferId);
        Assert.Equal(movement.CreatedDate, dto.Date);
        Assert.Equal(movement.Description, dto.Description);
        Assert.Equal(movement.Type, dto.Type);
        Assert.Equal(movement.Amount, dto.Amount);
        Assert.Equal(movement.BalanceAfter, dto.BalanceAfter);
    }
}
