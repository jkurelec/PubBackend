using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Services;

namespace PubBackend.Controllers;

[ApiController]
[Route("users")]
public sealed class UsersController(UserService users) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    // ?username=&sort=&page=&pageSize= ; the paging argument must not be called "page",
    // or the binder takes the page query value as its prefix and ignores pageSize
    public Task<PagedResult<UserBriefDto>> Search(
        [FromQuery] PageRequest paging, [FromQuery] string? username, [FromQuery] UserSort sort, CancellationToken ct) =>
        users.SearchAsync(username, sort, paging, ct);

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public Task<UserBriefDto> Get(int id, CancellationToken ct) => users.GetBriefAsync(id, ct);

    [HttpGet("me")]
    public Task<CurrentUserDto> GetMe(CancellationToken ct) => users.GetCurrentAsync(User.GetUserId(), ct);

    [HttpPut("me")]
    public Task<CurrentUserDto> UpdateMe(UpdateProfileRequest request, CancellationToken ct) =>
        users.UpdateProfileAsync(User.GetUserId(), request, ct);

    // POST, because the request carries the password and DELETE bodies are not reliably passed on
    [HttpPost("me/delete")]
    public async Task<NoContentResult> DeleteMe(DeleteAccountRequest request, CancellationToken ct)
    {
        await users.DeleteAccountAsync(User.GetUserId(), request, ct);
        return NoContent();
    }
}
