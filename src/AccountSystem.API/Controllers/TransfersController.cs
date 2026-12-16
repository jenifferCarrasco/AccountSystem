using AccountSystem.API.Security;
using AccountSystem.Application.Features.Transfers;
using AccountSystem.Application.Features.Transfers.Commands;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AccountSystem.API.Controllers;

[ApiController]
[Authorize(Policy = SecurityConfiguration.BusinessAccess)]
[Route("api/transfers")]
public class TransfersController : ControllerBase
{
    private readonly IMediator _mediator;

    public TransfersController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromHeader(Name = "Idempotency-Key"), BindRequired] Guid idempotencyKey,
        [FromBody] TransferInput input, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new CreateTransferCommand(input, idempotencyKey), cancellationToken);
        return Ok(result);
    }
}
