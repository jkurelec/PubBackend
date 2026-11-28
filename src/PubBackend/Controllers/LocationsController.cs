using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Services;

namespace PubBackend.Controllers;

// Picking a location: search the saved ones; when it is not there, search the map or drop a pin,
// check the saved places next to it, and save. Map lookups and adding are for members of an
// organization in the organizer app, editing saved places for the admin app.
[ApiController]
[Route("locations")]
public sealed class LocationsController(LocationService locations, OrganizationAccess access) : ControllerBase
{
    // ?search=&nearLat=&nearLon=&page=&pageSize= ; with a point the list is sorted by distance
    [AllowAnonymous]
    [HttpGet]
    public Task<PagedResult<LocationDto>> Search(
        [FromQuery] LocationSearchRequest request, [FromQuery] PageRequest paging, CancellationToken ct) =>
        locations.SearchAsync(request, paging, ct);

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public Task<LocationDto> Get(int id, CancellationToken ct) => locations.GetAsync(id, ct);

    [RequireApp(ClientApp.Organizer)]
    [HttpGet("geocode")]
    public async Task<IReadOnlyList<PlaceCandidateDto>> Geocode([FromQuery] GeocodeRequest request, CancellationToken ct)
    {
        await access.RequireOrganizerAsync(User.GetUserId(), ct);
        return await locations.GeocodeAsync(request, ct);
    }

    [RequireApp(ClientApp.Organizer)]
    [HttpGet("pin")]
    public async Task<PinLookupDto> Pin([FromQuery] PinRequest request, CancellationToken ct)
    {
        await access.RequireOrganizerAsync(User.GetUserId(), ct);
        return await locations.LookupPinAsync(request, ct);
    }

    // 201 for a new place, 200 when this OpenStreetMap place was already saved
    [RequireApp(ClientApp.Organizer)]
    [HttpPost]
    public async Task<ActionResult<LocationDto>> Create(CreateLocationRequest request, CancellationToken ct)
    {
        await access.RequireOrganizerAsync(User.GetUserId(), ct);
        var saved = await locations.CreateAsync(User.GetUserId(), request, ct);
        return saved.Created
            ? CreatedAtAction(nameof(Get), new { id = saved.Location.Id }, saved.Location)
            : Ok(saved.Location);
    }

    [RequireApp(ClientApp.Admin)]
    [HttpPut("{id:int}")]
    public Task<LocationDto> Update(int id, UpdateLocationRequest request, CancellationToken ct) =>
        locations.UpdateAsync(id, request, ct);

    [RequireApp(ClientApp.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await locations.DeleteAsync(id, ct);
        return NoContent();
    }
}
