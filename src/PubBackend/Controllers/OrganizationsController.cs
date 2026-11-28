using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Services;

namespace PubBackend.Controllers;

// Organizations, their members and invitations. Anyone may look; changes are made in the organizer app,
// and what a member may change depends on their role (owner, admin, host).
[ApiController]
[Route("organizations")]
[RequireApp(ClientApp.Organizer)]
public sealed class OrganizationsController(OrganizationService organizations) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public Task<PagedResult<OrganizationDto>> Search([FromQuery] string? search, [FromQuery] PageRequest paging, CancellationToken ct) =>
        organizations.SearchAsync(search, paging, ct);

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public Task<OrganizationDto> Get(int id, CancellationToken ct) => organizations.GetAsync(id, ct);

    // the organizations the logged in user belongs to, with their role in each
    [HttpGet("mine")]
    public Task<List<MyOrganizationDto>> Mine(CancellationToken ct) => organizations.MineAsync(User.GetUserId(), ct);

    [HttpPost]
    public async Task<CreatedAtActionResult> Create(OrganizationNameRequest request, CancellationToken ct)
    {
        var created = await organizations.CreateAsync(User.GetUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<OrganizationDto> Rename(int id, OrganizationNameRequest request, CancellationToken ct) =>
        organizations.RenameAsync(id, User.GetUserId(), request, ct);

    [HttpDelete("{id:int}")]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await organizations.DeleteAsync(id, User.GetUserId(), ct);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/members")]
    public Task<PagedResult<MemberDto>> Members(int id, [FromQuery] PageRequest paging, CancellationToken ct) =>
        organizations.MembersAsync(id, paging, ct);

    [HttpPut("{id:int}/members/{userId:int}")]
    public async Task<NoContentResult> ChangeRole(int id, int userId, ChangeRoleRequest request, CancellationToken ct)
    {
        await organizations.ChangeRoleAsync(id, User.GetUserId(), userId, request, ct);
        return NoContent();
    }

    // removes a member; with your own id it is leaving
    [HttpDelete("{id:int}/members/{userId:int}")]
    public async Task<NoContentResult> RemoveMember(int id, int userId, CancellationToken ct)
    {
        await organizations.RemoveMemberAsync(id, User.GetUserId(), userId, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/transfer")]
    public async Task<NoContentResult> Transfer(int id, TransferOwnershipRequest request, CancellationToken ct)
    {
        await organizations.TransferOwnershipAsync(id, User.GetUserId(), request, ct);
        return NoContent();
    }

    [HttpGet("{id:int}/invitations")]
    public Task<List<InvitationDto>> Invitations(int id, CancellationToken ct) =>
        organizations.OpenInvitationsAsync(id, User.GetUserId(), ct);

    [HttpPost("{id:int}/invitations")]
    public async Task<CreatedResult> Invite(int id, InviteMemberRequest request, CancellationToken ct)
    {
        var invitation = await organizations.InviteAsync(id, User.GetUserId(), request, ct);
        return Created($"/organizations/{id}/invitations/{invitation.Id}", invitation);
    }

    [HttpDelete("{id:int}/invitations/{invitationId:int}")]
    public async Task<NoContentResult> CancelInvitation(int id, int invitationId, CancellationToken ct)
    {
        await organizations.CancelInvitationAsync(id, User.GetUserId(), invitationId, ct);
        return NoContent();
    }
}

// the logged in user's own invitations
[ApiController]
[Route("invitations")]
[RequireApp(ClientApp.Organizer)]
public sealed class InvitationsController(OrganizationService organizations) : ControllerBase
{
    [HttpGet]
    public Task<List<InvitationDto>> Mine(CancellationToken ct) => organizations.MyInvitationsAsync(User.GetUserId(), ct);

    [HttpPost("{id:int}/accept")]
    public async Task<NoContentResult> Accept(int id, CancellationToken ct)
    {
        await organizations.RespondAsync(User.GetUserId(), id, accept: true, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/decline")]
    public async Task<NoContentResult> Decline(int id, CancellationToken ct)
    {
        await organizations.RespondAsync(User.GetUserId(), id, accept: false, ct);
        return NoContent();
    }
}
