using AccountSystem.Application.Features.Accounts.Queries;
using FluentValidation;

namespace AccountSystem.Application.Features.Accounts.Validators;

public class GetAccountsQueryValidator : AbstractValidator<GetAccountsQuery>
{
    public GetAccountsQueryValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThan(0)
            .WithMessage("La página debe ser mayor que cero.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithMessage("El tamaño de página debe estar entre 1 y 100.");
        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithMessage("El desplazamiento de la página excede el límite permitido.")
            .When(x => x.PageNumber > 0 && x.PageSize >= 1 && x.PageSize <= 100);
        RuleFor(x => x.CustomerId).NotEqual(Guid.Empty)
            .WithMessage("El identificador del cliente no puede estar vacío.");
        RuleFor(x => x.AccountNumber).Must(value => value == null || value.Trim().Length <= 20)
            .WithMessage("El número de cuenta admite hasta 20 caracteres.");
        RuleFor(x => x.CustomerName).Must(value => value == null || value.Trim().Length <= 201)
            .WithMessage("El nombre completo admite hasta 201 caracteres.");
    }
}
