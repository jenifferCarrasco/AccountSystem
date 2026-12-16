using AccountSystem.Application.Features.Accounts;
using AccountSystem.Application.Mapping;
using AccountSystem.Domain.Entities;
using MapsterMapper;

namespace AccountSystem.UnitTests.Accounts;

public class AccountMappingTests
{
    [Fact]
    public void MapsMatchingPropertiesAndBuildsCustomerName()
    {
        var mapper = new Mapper(ApplicationMappings.Create());
        var account = new Account
        {
            Id = Guid.NewGuid(),
            AccountNumber = "0001",
            CustomerId = Guid.NewGuid(),
            Customer = new Customer { FirstName = "Ana", LastName = "Rosario" },
            Balance = 125.50m,
            IsActive = true
        };

        var dto = mapper.Map<AccountDto>(account);

        Assert.Equal(account.Id, dto.Id);
        Assert.Equal(account.AccountNumber, dto.AccountNumber);
        Assert.Equal(account.CustomerId, dto.CustomerId);
        Assert.Equal("Ana Rosario", dto.CustomerName);
        Assert.Equal(account.Balance, dto.Balance);
        Assert.True(dto.IsActive);
    }
}
