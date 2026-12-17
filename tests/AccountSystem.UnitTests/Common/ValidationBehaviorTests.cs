using AccountSystem.Application.Common;
using FluentValidation;

namespace AccountSystem.UnitTests.Common;

public class ValidationBehaviorTests
{
    private class TestRequest
    {
        public string Name { get; set; } = string.Empty;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ValidRequestsReachHandlerOnce(int count)
    {
        using var source = new CancellationTokenSource();
        var validators = new List<IValidator<TestRequest>>();
        var validations = 0;
        for (var i = 0; i < count; i++)
        {
            var validator = new InlineValidator<TestRequest>();
            validator.RuleFor(x => x.Name).MustAsync((name, token) =>
            {
                Assert.Equal(source.Token, token);
                validations++;
                return Task.FromResult(name.Length > 0);
            });
            validators.Add(validator);
        }

        var behavior = new ValidationBehavior<TestRequest, int>(validators);
        var calls = 0;
        var result = await behavior.Handle(new TestRequest { Name = "Ana" }, token =>
        {
            Assert.Equal(source.Token, token);
            return Task.FromResult(++calls);
        }, source.Token);

        Assert.Equal(count, validations);
        Assert.Equal(1, calls);
        Assert.Equal(1, result);
    }

    [Fact]
    public async Task AllFailuresAreCollectedBeforeCallingHandler()
    {
        var first = new InlineValidator<TestRequest>();
        first.RuleFor(x => x.Name).NotEmpty().WithMessage("El nombre es obligatorio.");
        var second = new InlineValidator<TestRequest>();
        second.RuleFor(x => x.Name).MinimumLength(3).WithMessage("Se requieren tres caracteres.");
        var behavior = new ValidationBehavior<TestRequest, int>(new[] { first, second });
        var called = false;

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            behavior.Handle(new TestRequest(), token =>
            {
                called = true;
                return Task.FromResult(1);
            }, CancellationToken.None));

        Assert.False(called);
        Assert.Equal(2, error.Errors.Count());
        Assert.All(error.Errors, failure => Assert.Equal("Name", failure.PropertyName));
    }

    [Fact]
    public async Task CancelledRequestDoesNotReachHandlerEvenWithoutValidators()
    {
        var behavior = new ValidationBehavior<TestRequest, int>(Array.Empty<IValidator<TestRequest>>());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            behavior.Handle(new TestRequest(), token => throw new InvalidOperationException(),
                new CancellationToken(true)));
    }
}
