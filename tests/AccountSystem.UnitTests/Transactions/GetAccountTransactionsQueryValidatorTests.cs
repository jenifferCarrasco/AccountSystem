using AccountSystem.Application.Features.Transactions;
using AccountSystem.Application.Features.Transactions.Queries;
using AccountSystem.Application.Features.Transactions.Validators;
using AccountSystem.Domain.Enums;

namespace AccountSystem.UnitTests.Transactions;

public class GetAccountTransactionsQueryValidatorTests
{
    private readonly GetAccountTransactionsQueryValidator _validator = new GetAccountTransactionsQueryValidator();

    [Theory]
    [InlineData(1, 10, true)]
    [InlineData(2, 100, true)]
    [InlineData(0, 10, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 101, false)]
    [InlineData(int.MaxValue, 2, false)]
    public void ValidatesPagination(int page, int size, bool valid)
    {
        var filters = new TransactionParameters { PageNumber = page, PageSize = size };
        var query = new GetAccountTransactionsQuery(Guid.NewGuid(), filters);
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }

    [Fact]
    public void RejectsEmptyAccountAndUndefinedType()
    {
        var filters = new TransactionParameters { Type = (TransactionType)9 };
        var result = _validator.Validate(new GetAccountTransactionsQuery(Guid.Empty, filters));
        Assert.Contains(result.Errors, error => error.PropertyName == "AccountId");
        Assert.Contains(result.Errors, error => error.PropertyName == "Parameters.Type");
    }

    [Fact]
    public void ComparesInstantsIncludingBothBoundaries()
    {
        var start = DateTimeOffset.UtcNow;
        var filters = new TransactionParameters { StartDate = start, EndDate = start.ToOffset(TimeSpan.FromHours(-4)) };
        var query = new GetAccountTransactionsQuery(Guid.NewGuid(), filters);
        Assert.True(_validator.Validate(query).IsValid);
        filters.EndDate = start.AddTicks(-1);
        Assert.False(_validator.Validate(query).IsValid);
    }
}
