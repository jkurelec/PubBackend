using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Services;

namespace PubBackend.Controllers;

// Teams. Anyone may look; changes are made in the attendee app, and only the owner manages a team.
[ApiController]
[Route("teams")]
[RequireApp(ClientApp.Attendee)]
public sealed class TeamsController(TeamService teams) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public Task<PagedResult<TeamBriefDto>> Search([FromQuery] string? search, [FromQuery] PageRequest paging, CancellationToken ct) =>
        teams.SearchAsync(search, paging, ct);

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public Task<TeamDto> Get(int id, CancellationToken ct) => teams.GetAsync(id, ct);

    [HttpGet("mine")]
    public Task<List<MyTeamDto>> Mine(CancellationToken ct) => teams.MineAsync(User.GetUserId(), ct);

    [HttpPost]
    public async Task<CreatedAtActionResult> Create(TeamNameRequest request, CancellationToken ct)
    {
        var created = await teams.CreateAsync(User.GetUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<TeamDto> Rename(int id, TeamNameRequest request, CancellationToken ct) =>
        teams.RenameAsync(id, User.GetUserId(), request, ct);

    [HttpDelete("{id:int}")]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await teams.DeleteAsync(id, User.GetUserId(), ct);
        return NoContent();
    }

    // whether the member may sign the team up for editions
    [HttpPut("{id:int}/members/{userId:int}")]
    public async Task<NoContentResult> ChangeMember(int id, int userId, TeamMemberRequest request, CancellationToken ct)
    {
        await teams.ChangeMemberAsync(id, User.GetUserId(), userId, request, ct);
        return NoContent();
    }

    // removes a member; with your own id it is leaving
    [HttpDelete("{id:int}/members/{userId:int}")]
    public async Task<NoContentResult> RemoveMember(int id, int userId, CancellationToken ct)
    {
        await teams.RemoveMemberAsync(id, User.GetUserId(), userId, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/transfer")]
    public async Task<NoContentResult> Transfer(int id, TeamUserRequest request, CancellationToken ct)
    {
        await teams.TransferAsync(id, User.GetUserId(), request, ct);
        return NoContent();
    }

    // the owner's view of open invitations and applications
    [HttpGet("{id:int}/requests")]
    public Task<List<TeamRequestDto>> Requests(int id, CancellationToken ct) => teams.OpenRequestsAsync(id, User.GetUserId(), ct);

    // 201 with a new invitation, or 200 when the user had applied and so joined right away
    [HttpPost("{id:int}/invitations")]
    public async Task<ActionResult<TeamRequestDto>> Invite(int id, TeamUserRequest request, CancellationToken ct) =>
        Answer(await teams.InviteAsync(id, User.GetUserId(), request, ct));

    // 201 with a new application, or 200 when the team had invited you and so you joined right away
    [HttpPost("{id:int}/applications")]
    public async Task<ActionResult<TeamRequestDto>> Apply(int id, CancellationToken ct) =>
        Answer(await teams.ApplyAsync(id, User.GetUserId(), ct));

    [HttpGet("{id:int}/join-link")]
    public Task<JoinLinkDto> JoinLink(int id, CancellationToken ct) => teams.JoinLinkAsync(id, User.GetUserId(), ct);

    // a new link; the old one stops working
    [HttpPost("{id:int}/join-link")]
    public Task<JoinLinkDto> NewJoinLink(int id, CancellationToken ct) => teams.NewJoinLinkAsync(id, User.GetUserId(), ct);

    [HttpDelete("{id:int}/join-link")]
    public async Task<NoContentResult> DisableJoinLink(int id, CancellationToken ct)
    {
        await teams.DisableJoinLinkAsync(id, User.GetUserId(), ct);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet("join/{code}")]
    public Task<TeamBriefDto> PreviewJoin(string code, CancellationToken ct) => teams.PreviewJoinAsync(code, ct);

    [HttpPost("join/{code}")]
    public Task<TeamDto> Join(string code, CancellationToken ct) => teams.JoinAsync(code, User.GetUserId(), ct);

    private ActionResult<TeamRequestDto> Answer((TeamRequestDto Request, bool Created) result) =>
        result.Created ? Created($"/team-requests/{result.Request.Id}", result.Request) : Ok(result.Request);
}

// invitations the logged in user got and applications they made
[ApiController]
[Route("team-requests")]
[RequireApp(ClientApp.Attendee)]
public sealed class TeamRequestsController(TeamService teams) : ControllerBase
{
    [HttpGet]
    public Task<List<TeamRequestDto>> Mine(CancellationToken ct) => teams.MyRequestsAsync(User.GetUserId(), ct);

    // the user accepts an invitation, the owner an application
    [HttpPost("{id:int}/accept")]
    public async Task<NoContentResult> Accept(int id, CancellationToken ct)
    {
        await teams.RespondAsync(id, User.GetUserId(), accept: true, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/decline")]
    public async Task<NoContentResult> Decline(int id, CancellationToken ct)
    {
        await teams.RespondAsync(id, User.GetUserId(), accept: false, ct);
        return NoContent();
    }

    // the owner takes back an invitation, the user withdraws an application
    [HttpDelete("{id:int}")]
    public async Task<NoContentResult> Cancel(int id, CancellationToken ct)
    {
        await teams.CancelAsync(id, User.GetUserId(), ct);
        return NoContent();
    }
}
