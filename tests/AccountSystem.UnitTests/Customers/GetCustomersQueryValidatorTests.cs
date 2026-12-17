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
        Assert.Null(query.Identification);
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
    [InlineData(0, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void ChecksTrimmedIdentificationLength(int length, bool valid)
    {
        var query = new GetCustomersQuery { Identification = " " + new string('1', length) + " " };
        Assert.Equal(valid, _validator.Validate(query).IsValid);
    }
}

