using AccountSystem.Application.Features.Accounts.Queries;
using AccountSystem.Application.Features.Accounts.Validators;

namespace AccountSystem.UnitTests.Accounts;

public class GetAccountsQueryValidatorTests
{
    private readonly GetAccountsQueryValidator _validator = new GetAccountsQueryValidator();

    [Fact]
    public void DefaultsReturnTenItemsFromFirstPage()
    {
        var query = new GetAccountsQuery();
        Assert.Equal(1, query.PageNumber);
        Assert.Equal(10, query.PageSize);
        Assert.Null(query.IsActive);
        Assert.True(_validator.Validate(query).IsValid);
    }

    [Fact]
    public void CustomerIdIsOptionalButCannotBeEmpty()
    {
        var query = new GetAccountsQuery { CustomerId = Guid.Empty };
        Assert.Equal("CustomerId", Assert.Single(_validator.Validate(query).Errors).PropertyName);
        query.CustomerId = Guid.NewGuid();
        Assert.True(_validator.Validate(query).IsValid);
    }

    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 101, false)]
    [InlineData(int.MaxValue, 1, true)]
    [InlineData(21474837, 100, true)]
    [InlineData(21474838, 100, false)]
    [InlineData(int.MinValue, int.MinValue, false)]
    public void ChecksPaginationBounds(int page, int size, bool valid)
    {
        var query = new GetAccountsQuery { PageNumber = page, PageSize = size };
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }

    [Theory]
    [InlineData(20, 201, true)]
    [InlineData(21, 201, false)]
    [InlineData(20, 202, false)]
    public void ChecksTrimmedFilterLengths(int numberLength, int nameLength, bool valid)
    {
        var query = new GetAccountsQuery
        {
            AccountNumber = " " + new string('1', numberLength),
            CustomerName = new string('A', nameLength) + " "
        };
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }
}
