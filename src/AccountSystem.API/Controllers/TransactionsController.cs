using AccountSystem.API.Security;
using AccountSystem.Application.Features.Transactions;
using AccountSystem.Application.Features.Transactions.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AccountSystem.API.Controllers;

[ApiController]
[Authorize(Policy = SecurityConfiguration.BusinessAccess)]
[Route("api/accounts")]
public class TransactionsController : ControllerBase
{
    private readonly IMediator _mediator;

    public TransactionsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet("{accountId}/transactions")]
    public async Task<IActionResult> GetAll([FromRoute] Guid accountId,
        [FromQuery] TransactionParameters parameters, CancellationToken cancellationToken)
    {
        var query = new GetAccountTransactionsQuery(accountId, parameters);
        var result = await _mediator.Send(query, cancellationToken);
        return Ok(result);
    }
}
