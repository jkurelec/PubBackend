using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Services;

namespace PubBackend.Controllers;

// Quizzes and their hosts. Anyone may look; the owner and admins of the organization make changes in the organizer app.
[ApiController]
[Route("quizzes")]
[RequireApp(ClientApp.Organizer)]
public sealed class QuizzesController(QuizService quizzes) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public Task<PagedResult<QuizBriefDto>> Search([FromQuery] QuizSearchRequest filter, [FromQuery] PageRequest paging, CancellationToken ct) =>
        quizzes.SearchAsync(filter, paging, ct);

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public Task<QuizDto> Get(int id, CancellationToken ct) => quizzes.GetAsync(id, ct);

    // the quizzes the logged in user works on, with what they may do in each
    [HttpGet("mine")]
    public Task<List<MyQuizDto>> Mine(CancellationToken ct) => quizzes.MineAsync(User.GetUserId(), ct);

    [HttpPost]
    public async Task<CreatedAtActionResult> Create(CreateQuizRequest request, CancellationToken ct)
    {
        var created = await quizzes.CreateAsync(User.GetUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<QuizDto> Update(int id, QuizRequest request, CancellationToken ct) =>
        quizzes.UpdateAsync(id, User.GetUserId(), request, ct);

    [HttpDelete("{id:int}")]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await quizzes.DeleteAsync(id, User.GetUserId(), ct);
        return NoContent();
    }

    [HttpGet("{id:int}/hosts")]
    public Task<List<QuizHostDto>> Hosts(int id, CancellationToken ct) => quizzes.HostsAsync(id, User.GetUserId(), ct);

    // assigns a host of the organization to the quiz, or changes what they may do in it
    [HttpPut("{id:int}/hosts/{userId:int}")]
    public Task<QuizHostDto> SetHost(int id, int userId, QuizPermissionsDto permissions, CancellationToken ct) =>
        quizzes.SetHostAsync(id, User.GetUserId(), userId, permissions, ct);

    // a host left without any quiz leaves the organization
    [HttpDelete("{id:int}/hosts/{userId:int}")]
    public async Task<NoContentResult> RemoveHost(int id, int userId, CancellationToken ct)
    {
        await quizzes.RemoveHostAsync(id, User.GetUserId(), userId, ct);
        return NoContent();
    }
}

// quiz categories: everyone reads them, admins manage them in the admin app
[ApiController]
[Route("categories")]
[RequireApp(ClientApp.Admin)]
public sealed class CategoriesController(CategoryService categories) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public Task<List<CategoryDto>> All(CancellationToken ct) => categories.AllAsync(ct);

    [HttpPost]
    public async Task<CreatedResult> Create(CategoryRequest request, CancellationToken ct)
    {
        var created = await categories.CreateAsync(request, ct);
        return Created($"/categories/{created.Id}", created);
    }

    [HttpPut("{id:int}")]
    public Task<CategoryDto> Update(int id, CategoryRequest request, CancellationToken ct) =>
        categories.UpdateAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    public async Task<NoContentResult> Delete(int id, CancellationToken ct)
    {
        await categories.DeleteAsync(id, ct);
        return NoContent();
    }
}
