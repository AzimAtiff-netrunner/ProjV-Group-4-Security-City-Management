using CmSecurityService.Forwarding;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CmSecurityService.Controllers;

/// <summary>
/// Forwards road-closure create, update, and resolve operations to Transport.
/// </summary>
[ApiController]
[Authorize(Policy = "SecurityAdministrator")]
[Route("api/security/v1/calls/{callId:guid}/road-closures")]
[Produces("application/json")]
public sealed class RoadClosureForwardingController : ControllerBase
{
    private readonly ITransportForwardingService _forwardingService;

    public RoadClosureForwardingController(ITransportForwardingService forwardingService)
    {
        _forwardingService = forwardingService;
    }

    /// <summary>Create a road closure in Transport for the specified Security call.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> CreateRoadClosure(
        Guid callId,
        [FromBody] RoadClosureForwardingRequest request,
        CancellationToken cancellationToken) =>
        ForwardAsync(
            () => _forwardingService.CreateRoadClosureAsync(callId, request, cancellationToken),
            callId);

    /// <summary>Update an existing Transport road closure (PATCH by the stored Transport id).</summary>
    [HttpPut]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> UpdateRoadClosure(
        Guid callId,
        [FromBody] RoadClosureForwardingRequest request,
        CancellationToken cancellationToken) =>
        ForwardAsync(
            () => _forwardingService.UpdateRoadClosureAsync(callId, request, cancellationToken),
            callId);

    /// <summary>Resolve an existing Transport road closure (PATCH by the stored Transport id).</summary>
    [HttpPost("resolve")]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(TransportRoadClosureResult), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> ResolveRoadClosure(
        Guid callId,
        [FromBody] RoadClosureForwardingRequest request,
        CancellationToken cancellationToken) =>
        ForwardAsync(
            () => _forwardingService.ResolveRoadClosureAsync(callId, request, cancellationToken),
            callId);

    private async Task<IActionResult> ForwardAsync(
        Func<Task<TransportRoadClosureResult?>> operation,
        Guid callId)
    {
        var result = await operation();
        if (result is null)
        {
            return NotFound(new
            {
                message = $"No Security call exists with id {callId}."
            });
        }

        if (!result.Success)
        {
            // 409 = Security-side precondition (duplicate create / update before create),
            // 500 = Transport succeeded but the id mapping could not be saved.
            var passThrough =
                result.HttpStatusCode == StatusCodes.Status504GatewayTimeout ||
                result.HttpStatusCode == StatusCodes.Status409Conflict ||
                result.HttpStatusCode == StatusCodes.Status500InternalServerError;
            var status = passThrough ? result.HttpStatusCode : StatusCodes.Status502BadGateway;
            return StatusCode(status, result);
        }

        return StatusCode(result.HttpStatusCode, result);
    }
}
