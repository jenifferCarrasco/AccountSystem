using FluentValidation;

namespace AccountSystem.IntegrationTests.Api;

public class TestRequestValidator : AbstractValidator<TestRequest>
{
    public TestRequestValidator()
    {
        RuleFor(x => x.Scenario).MinimumLength(2).WithMessage("El escenario es demasiado corto.");
        RuleFor(x => x.Scenario).NotEqual("x").WithMessage("El escenario no está permitido.");
    }
}
