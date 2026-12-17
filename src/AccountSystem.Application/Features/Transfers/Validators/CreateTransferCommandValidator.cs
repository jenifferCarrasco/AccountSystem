using AccountSystem.Application.Features.Transfers.Commands;
using FluentValidation;

namespace AccountSystem.Application.Features.Transfers.Validators;

public class CreateTransferCommandValidator : AbstractValidator<CreateTransferCommand>
{
    public CreateTransferCommandValidator()
    {
        RuleFor(x => x.IdempotencyKey).NotEmpty()
            .WithMessage("El encabezado Idempotency-Key es obligatorio y debe contener un GUID distinto de cero.");
        RuleFor(x => x.Input.SourceAccountId).NotEmpty()
            .WithMessage("La cuenta de origen es obligatoria.");
        RuleFor(x => x.Input.DestinationAccountId).NotEmpty()
            .WithMessage("La cuenta de destino es obligatoria.")
            .NotEqual(x => x.Input.SourceAccountId)
            .WithMessage("Las cuentas de origen y destino deben ser diferentes.");
        RuleFor(x => x.Input.Amount).GreaterThan(0m)
            .WithMessage("El monto debe ser mayor que cero.")
            .PrecisionScale(18, 2, true)
            .WithMessage("El monto admite hasta 16 dígitos enteros y dos decimales.");
        RuleFor(x => x.Input.Description).MaximumLength(250)
            .WithMessage("La descripción admite hasta 250 caracteres.");
    }
}
