using AccountSystem.Application.Features.Transactions.Queries;
using FluentValidation;

namespace AccountSystem.Application.Features.Transactions.Validators;

public class GetAccountTransactionsQueryValidator : AbstractValidator<GetAccountTransactionsQuery>
{
    public GetAccountTransactionsQueryValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty()
            .WithMessage("El identificador de la cuenta es obligatorio.");
        RuleFor(x => x.Parameters.PageNumber).GreaterThan(0)
            .WithMessage("La página debe ser mayor que cero.");
        RuleFor(x => x.Parameters.PageSize).InclusiveBetween(1, 100)
            .WithMessage("El tamaño de página debe estar entre 1 y 100.");
        RuleFor(x => x.Parameters.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.Parameters.PageSize <= int.MaxValue)
            .WithMessage("El desplazamiento de la página excede el límite permitido.")
            .When(x => x.Parameters.PageNumber > 0 && x.Parameters.PageSize is >= 1 and <= 100);
        RuleFor(x => x.Parameters.StartDate).LessThanOrEqualTo(x => x.Parameters.EndDate)
            .WithMessage("La fecha inicial debe ser anterior o igual a la fecha final.")
            .When(x => x.Parameters.StartDate.HasValue && x.Parameters.EndDate.HasValue);
        RuleFor(x => x.Parameters.Type).IsInEnum()
            .WithMessage("El tipo de movimiento debe ser débito o crédito.");
    }
}
