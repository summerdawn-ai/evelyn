using Microsoft.AspNetCore.Mvc;

using Summerdawn.Evelyn.Api.Models;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Api.Controllers;

/// <summary>
/// Manages federation peers for Evelyn administrators.
/// </summary>
[ApiController]
[Route("api/federation/peers")]
public sealed class FederationPeerController(FederationService federationService) : ControllerBase
{
    private const string GetPeerRouteName = "GetPeer";

    /// <summary>
    /// Gets all federation peers without their API keys.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 200 OK response containing federation peers ordered by name.</returns>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FederationPeerDtoForList>>> GetPeersAsync(CancellationToken cancellationToken)
    {
        var peers = await federationService.ListPeersAsync(cancellationToken);
        return Ok(peers.Select(ModelMapper.MapForList).ToList());
    }

    /// <summary>
    /// Creates a federation peer after validating its policy endpoint.
    /// </summary>
    /// <param name="request">The peer details to create.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 201 Created response containing the administrator peer details.</returns>
    [HttpPost]
    public async Task<ActionResult<FederationPeerDto>> CreatePeerAsync(FederationPeerDtoForCreate request, CancellationToken cancellationToken)
    {
        try
        {
            var peer = await federationService.CreatePeerAsync(ModelMapper.Map(request), cancellationToken);
            return CreatedAtRoute(GetPeerRouteName, new { id = peer.Id }, ModelMapper.Map(peer));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    /// <summary>
    /// Gets a federation peer, including its administrator API key.
    /// </summary>
    /// <param name="id">The federation-peer identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 200 OK response containing peer details, or a 404 Not Found response.</returns>
    [HttpGet("{id}", Name = GetPeerRouteName)]
    public async Task<ActionResult<FederationPeerDto>> GetPeerAsync(string id, CancellationToken cancellationToken)
    {
        var peer = await federationService.GetPeerAsync(id, cancellationToken);
        return peer is null ? NotFound() : Ok(ModelMapper.Map(peer));
    }

    /// <summary>
    /// Updates a federation peer after validating its policy endpoint.
    /// </summary>
    /// <param name="id">The federation-peer identifier.</param>
    /// <param name="request">The replacement peer details.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 200 OK response containing peer details, or a 404 Not Found response.</returns>
    [HttpPut("{id}")]
    public async Task<ActionResult<FederationPeerDto>> UpdatePeerAsync(string id, FederationPeerDtoForUpdate request, CancellationToken cancellationToken)
    {
        try
        {
            var peer = await federationService.UpdatePeerAsync(id, ModelMapper.Map(request), cancellationToken);
            return peer is null ? NotFound() : Ok(ModelMapper.Map(peer));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    /// <summary>
    /// Deletes a federation peer.
    /// </summary>
    /// <param name="id">The federation-peer identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 204 No Content response, or a 404 Not Found response.</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeletePeerAsync(string id, CancellationToken cancellationToken) =>
        await federationService.DeletePeerAsync(id, cancellationToken) ? NoContent() : NotFound();
}
