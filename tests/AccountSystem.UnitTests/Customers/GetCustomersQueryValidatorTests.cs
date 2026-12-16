using AccountSystem.Application.Features.Customers.Queries;
using AccountSystem.Application.Features.Customers.Validators;

namespace AccountSystem.UnitTests.Customers;

public class GetCustomersQueryValidatorTests
{
    private readonly GetCustomersQueryValidator _validator = new GetCustomersQueryValidator();

    [Fact]
    public void DefaultsReturnTenItemsFromFirstPage()
    {
        var query = new GetCustomersQuery();
        Assert.Equal(1, query.PageNumber);
        Assert.Equal(10, query.PageSize);
        Assert.Null(query.IsActive);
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
        var query = new GetCustomersQuery { PageNumber = page, PageSize = size };
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(101, 100, false)]
    [InlineData(100, 101, false)]
    public void ChecksTrimmedFilterLengths(int firstLength, int lastLength, bool valid)
    {
        var query = new GetCustomersQuery
        {
            FirstName = " " + new string('1', firstLength),
            LastName = new string('A', lastLength) + " "
        };
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }
}

