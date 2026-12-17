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
        Assert.Null(query.CustomerIdentification);
        Assert.True(_validator.Validate(query).IsValid);
    }

    [Fact]
    public void BlankCustomerIdentificationIsAllowed()
    {
        var query = new GetAccountsQuery { CustomerIdentification = new string(' ', 21) };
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
    [InlineData(20, 20, true)]
    [InlineData(21, 20, false)]
    [InlineData(20, 21, false)]
    public void ChecksTrimmedFilterLengths(int numberLength, int identificationLength, bool valid)
    {
        var query = new GetAccountsQuery
        {
            AccountNumber = " " + new string('1', numberLength),
            CustomerIdentification = new string('A', identificationLength) + " "
        };
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }
}
