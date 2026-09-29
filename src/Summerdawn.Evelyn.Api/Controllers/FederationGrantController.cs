using Microsoft.AspNetCore.Mvc;

using Summerdawn.Evelyn.Api.Models;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Api.Controllers;

/// <summary>
/// Manages federation grants for Evelyn administrators.
/// </summary>
[ApiController]
[Route("api/federation/grants")]
public sealed class FederationGrantController(FederationService federationService) : ControllerBase
{
    private const string GetGrantRouteName = "GetGrant";

    /// <summary>
    /// Gets all federation grants without their API keys.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 200 OK response containing federation grants ordered by name.</returns>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FederationGrantDtoForList>>> GetGrantsAsync(CancellationToken cancellationToken)
    {
        var grants = await federationService.ListGrantsAsync(cancellationToken);
        return Ok(grants.Select(ModelMapper.MapForList).ToList());
    }

    /// <summary>
    /// Creates a federation grant and issues its API key.
    /// </summary>
    /// <param name="request">The grant details to create.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 201 Created response containing the administrator grant details.</returns>
    [HttpPost]
    public async Task<ActionResult<FederationGrantDto>> CreateGrantAsync(FederationGrantDtoForCreate request, CancellationToken cancellationToken)
    {
        try
        {
            var grant = await federationService.CreateGrantAsync(ModelMapper.Map(request), cancellationToken);
            return CreatedAtRoute(GetGrantRouteName, new { id = grant.Id }, ModelMapper.Map(grant));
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
    /// Gets a federation grant, including its administrator API key.
    /// </summary>
    /// <param name="id">The federation-grant identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 200 OK response containing grant details, or a 404 Not Found response.</returns>
    [HttpGet("{id}", Name = GetGrantRouteName)]
    public async Task<ActionResult<FederationGrantDto>> GetGrantAsync(string id, CancellationToken cancellationToken)
    {
        var grant = await federationService.GetGrantAsync(id, cancellationToken);
        return grant is null ? NotFound() : Ok(ModelMapper.Map(grant));
    }

    /// <summary>
    /// Updates a federation grant without rotating its API key.
    /// </summary>
    /// <param name="id">The federation-grant identifier.</param>
    /// <param name="request">The replacement grant details.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 200 OK response containing the updated grant, or a 404 Not Found response.</returns>
    [HttpPut("{id}")]
    public async Task<ActionResult<FederationGrantDtoForList>> UpdateGrantAsync(string id, FederationGrantDtoForUpdate request, CancellationToken cancellationToken)
    {
        try
        {
            var grant = await federationService.UpdateGrantAsync(id, ModelMapper.Map(request), cancellationToken);
            return grant is null ? NotFound() : Ok(ModelMapper.MapForList(grant));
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
    /// Deletes a federation grant.
    /// </summary>
    /// <param name="id">The federation-grant identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A 204 No Content response, or a 404 Not Found response.</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteGrantAsync(string id, CancellationToken cancellationToken) =>
        await federationService.DeleteGrantAsync(id, cancellationToken) ? NoContent() : NotFound();
}
