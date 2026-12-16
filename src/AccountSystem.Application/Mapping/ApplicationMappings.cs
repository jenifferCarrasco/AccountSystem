using AccountSystem.Application.Features.Accounts;
using AccountSystem.Application.Features.Transactions;
using AccountSystem.Domain.Entities;
using Mapster;

namespace AccountSystem.Application.Mapping;

internal static class ApplicationMappings
{
    internal static TypeAdapterConfig Create()
    {
        var configuration = new TypeAdapterConfig();

        configuration.NewConfig<Account, AccountDto>()
            .Map(dto => dto.CustomerName,
                account => account.Customer.FirstName + " " + account.Customer.LastName);

        configuration.NewConfig<Transaction, TransactionDto>()
            .Map(dto => dto.Date, transaction => transaction.CreatedDate);

        return configuration;
    }
}
