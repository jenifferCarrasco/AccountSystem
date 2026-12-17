using System.Globalization;
using AccountSystem.Application.Features.Transfers;
using AccountSystem.Application.Features.Transfers.Commands;
using AccountSystem.Application.Features.Transfers.Validators;

namespace AccountSystem.UnitTests.Transfers;

public class CreateTransferCommandValidatorTests
{
    private readonly CreateTransferCommandValidator _validator = new CreateTransferCommandValidator();
    private readonly TransferInput _input = new TransferInput
    {
        SourceAccountId = Guid.NewGuid(),
        DestinationAccountId = Guid.NewGuid(),
        Amount = 1m
    };

    [Fact]
    public void RejectsEmptyIdempotencyKey()
    {
        var result = _validator.Validate(new CreateTransferCommand(_input, Guid.Empty));
        Assert.Equal("IdempotencyKey", Assert.Single(result.Errors).PropertyName);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("0.001", false)]
    [InlineData("1.239", false)]
    [InlineData("0.01", true)]
    [InlineData("12.3400", true)]
    [InlineData("9999999999999999.99", true)]
    [InlineData("10000000000000000", false)]
    public void ValidatesAmountWithoutRounding(string value, bool valid)
    {
        _input.Amount = decimal.Parse(value, CultureInfo.InvariantCulture);
        Assert.Equal(valid, _validator.Validate(new CreateTransferCommand(_input, Guid.NewGuid())).IsValid);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void RequiresDistinctNonEmptyAccounts(bool emptySource, bool emptyDestination)
    {
        var id = Guid.NewGuid();
        _input.SourceAccountId = emptySource ? Guid.Empty : id;
        _input.DestinationAccountId = emptyDestination ? Guid.Empty : id;
        Assert.False(_validator.Validate(new CreateTransferCommand(_input, Guid.NewGuid())).IsValid);
    }

    [Theory]
    [InlineData(250, true)]
    [InlineData(251, false)]
    public void LimitsOptionalDescription(int length, bool valid)
    {
        _input.Description = new string('a', length);
        Assert.Equal(valid, _validator.Validate(new CreateTransferCommand(_input, Guid.NewGuid())).IsValid);
    }
}
