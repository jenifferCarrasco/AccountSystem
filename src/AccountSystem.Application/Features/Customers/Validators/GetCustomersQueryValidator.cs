using AccountSystem.Application.Features.Customers.Queries;
using FluentValidation;

namespace AccountSystem.Application.Features.Customers.Validators;

public class GetCustomersQueryValidator : AbstractValidator<GetCustomersQuery>
{
    public GetCustomersQueryValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThan(0)
            .WithMessage("La página debe ser mayor que cero.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithMessage("El tamaño de página debe estar entre 1 y 100.");
        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithMessage("El desplazamiento de la página excede el límite permitido.")
            .When(x => x.PageNumber > 0 && x.PageSize >= 1 && x.PageSize <= 100);
        RuleFor(x => x.FirstName).Must(value => value == null || value.Trim().Length <= 100)
            .WithMessage("El nombre admite hasta 100 caracteres.");
        RuleFor(x => x.LastName).Must(value => value == null || value.Trim().Length <= 100)
            .WithMessage("El apellido admite hasta 100 caracteres.");
    }
}
