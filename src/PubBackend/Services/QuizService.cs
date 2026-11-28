using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

// Quizzes and their hosts. Anyone may look; the owner and admins of the organization manage them.
public sealed class QuizService(PubDbContext db, OrganizationAccess access, CategoryService categories)
{
    // ---------- quizzes

    public async Task<PagedResult<QuizBriefDto>> SearchAsync(QuizSearchRequest filter, PageRequest page, CancellationToken ct)
    {
        var query = db.Quizzes.AsQueryable();

        foreach (var word in LikePattern.Words(filter.Search))
        {
            var pattern = LikePattern.Contains(word);
            query = query.Where(x =>
                EF.Functions.ILike(EF.Functions.Unaccent(x.Name), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter));
        }

        if (filter.OrganizationId is { } organizationId)
            query = query.Where(x => x.OrganizationId == organizationId);

        if (filter.CategoryId is { } categoryId)
        {
            var ids = await categories.WithDescendantsAsync(categoryId, ct);
            query = query.Where(x => x.Categories.Any(c => ids.Contains(c.CategoryId)));
        }

        return await query
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new QuizBriefDto(x.Id, x.Name, x.ProfileImage, x.Rating,
                new OrganizationBriefDto(x.Organization.Id, x.Organization.Name, x.Organization.ProfileImage)))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<QuizDto> GetAsync(int id, CancellationToken ct) =>
        await db.Quizzes
            .Where(x => x.Id == id)
            .Select(x => new QuizDto(
                x.Id,
                x.Name,
                x.ProfileImage,
                x.Rating,
                new OrganizationBriefDto(x.Organization.Id, x.Organization.Name, x.Organization.ProfileImage),
                x.Categories
                    .OrderBy(c => c.Category.Name)
                    .Select(c => new CategoryDto(c.Category.Id, c.Category.Name, c.Category.ParentId))
                    .ToList(),
                x.Locations
                    .OrderBy(l => l.Location.Name)
                    .Select(l => new LocationDto(
                        l.Location.Id, l.Location.Name, l.Location.Address, l.Location.PostalCode,
                        l.Location.City.Name, l.Location.City.Country.Name, l.Location.City.Country.Code,
                        l.Location.Lat, l.Location.Lon, l.Location.ProfileImage, null))
                    .ToList(),
                x.CreatedAt,
                x.UpdatedAt,
                db.Users
                    .Where(u => u.Id == x.UpdatedById)
                    .Select(u => new UserBriefDto(u.Id, u.Username, u.Rating, u.ProfileImage))
                    .FirstOrDefault()))
            .SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("Quiz not found.");

    // every quiz the user works on, with what they may do in it
    public async Task<List<MyQuizDto>> MineAsync(int userId, CancellationToken ct)
    {
        var rows = await db.Quizzes
            .Where(q => q.Organization.Members.Any(m => m.UserId == userId
                && (m.Role != OrganizationRole.Host || q.Hosts.Any(h => h.Member.UserId == userId))))
            .OrderBy(q => q.Organization.Name).ThenBy(q => q.Name)
            .Select(q => new
            {
                Quiz = new QuizBriefDto(q.Id, q.Name, q.ProfileImage, q.Rating,
                    new OrganizationBriefDto(q.Organization.Id, q.Organization.Name, q.Organization.ProfileImage)),
                Role = q.Organization.Members.Where(m => m.UserId == userId).Select(m => m.Role).First(),
                Hosting = new QuizPermissionsDto(
                    q.Hosts.Any(h => h.Member.UserId == userId && h.ManageEditions),
                    q.Hosts.Any(h => h.Member.UserId == userId && h.ManageQuestions),
                    q.Hosts.Any(h => h.Member.UserId == userId && h.ManageApplications))
            })
            .ToListAsync(ct);

        return rows
            .Select(x => new MyQuizDto(x.Quiz, x.Role, x.Role == OrganizationRole.Host ? x.Hosting : QuizPermissionsDto.All))
            .ToList();
    }

    public async Task<QuizDto> CreateAsync(int userId, CreateQuizRequest request, CancellationToken ct)
    {
        var organizationId = request.OrganizationId!.Value;
        await access.RequireRoleAsync(organizationId, userId, OrganizationAccess.OwnerOrAdmin, ct);

        var quiz = new Quiz { OrganizationId = organizationId };
        await ApplyAsync(quiz, request, ct);

        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync(ct);

        return await GetAsync(quiz.Id, ct);
    }

    public async Task<QuizDto> UpdateAsync(int id, int userId, QuizRequest request, CancellationToken ct)
    {
        var quiz = await ManagedAsync(db.Quizzes.Include(x => x.Categories).Include(x => x.Locations), id, userId, ct);
        await ApplyAsync(quiz, request, ct);
        await db.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    // the quiz's hosts lose it, and a host left without any quiz leaves the organization
    public async Task DeleteAsync(int id, int userId, CancellationToken ct)
    {
        var quiz = await ManagedAsync(db.Quizzes, id, userId, ct);

        await Memberships.RemoveHostsAsync(db, await db.QuizHosts.Where(x => x.QuizId == id).ToListAsync(ct), ct);
        db.Quizzes.Remove(quiz);
        await db.SaveChangesAsync(ct);
    }

    // ---------- hosts

    // members of the organization see who hosts its quizzes and what they may do
    public async Task<List<QuizHostDto>> HostsAsync(int id, int userId, CancellationToken ct)
    {
        var organizationId = await db.Quizzes.Where(x => x.Id == id).Select(x => (int?)x.OrganizationId).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Quiz not found.");
        await access.RequireRoleAsync(organizationId, userId, OrganizationAccess.AnyRole, ct);

        return await HostDtos(db.QuizHosts.Where(x => x.QuizId == id)).ToListAsync(ct);
    }

    // assigns a host of the organization to the quiz, or changes what they may do in it
    public async Task<QuizHostDto> SetHostAsync(int id, int userId, int hostUserId, QuizPermissionsDto permissions, CancellationToken ct)
    {
        var quiz = await ManagedAsync(db.Quizzes, id, userId, ct);

        var member = await db.OrganizationMembers
            .SingleOrDefaultAsync(x => x.OrganizationId == quiz.OrganizationId && x.UserId == hostUserId, ct)
            ?? throw new NotFoundException("Member not found.");
        if (member.Role != OrganizationRole.Host)
            throw new BadRequestException("Owners and admins may already do everything with every quiz.", "not_a_host");

        var host = await db.QuizHosts.SingleOrDefaultAsync(x => x.QuizId == id && x.MemberId == member.Id, ct);
        if (host is null)
        {
            host = new QuizHost { OrganizationId = quiz.OrganizationId, QuizId = id, MemberId = member.Id };
            db.QuizHosts.Add(host);
        }

        host.ManageEditions = permissions.ManageEditions;
        host.ManageQuestions = permissions.ManageQuestions;
        host.ManageApplications = permissions.ManageApplications;
        await db.SaveChangesAsync(ct);

        return await HostDtos(db.QuizHosts.Where(x => x.Id == host.Id)).SingleAsync(ct);
    }

    // takes a host off the quiz; without any other quiz they leave the organization
    public async Task RemoveHostAsync(int id, int userId, int hostUserId, CancellationToken ct)
    {
        await ManagedAsync(db.Quizzes, id, userId, ct);

        var host = await db.QuizHosts.SingleOrDefaultAsync(x => x.QuizId == id && x.Member.UserId == hostUserId, ct)
            ?? throw new NotFoundException("Host not found.");

        await Memberships.RemoveHostsAsync(db, [host], ct);
        await db.SaveChangesAsync(ct);
    }

    // ---------- helpers

    // the quiz, if the user is the owner or an admin of its organization
    private async Task<Quiz> ManagedAsync(IQueryable<Quiz> quizzes, int id, int userId, CancellationToken ct)
    {
        var quiz = await quizzes.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Quiz not found.");
        await access.RequireRoleAsync(quiz.OrganizationId, userId, OrganizationAccess.OwnerOrAdmin, ct);
        return quiz;
    }

    // name, categories and locations; links that are no longer wanted end, new ones are added
    private async Task ApplyAsync(Quiz quiz, QuizRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Quizzes.AnyAsync(x => x.OrganizationId == quiz.OrganizationId && x.Name == name && x.Id != quiz.Id, ct))
            throw new ConflictException("The organization already has a quiz with that name.", "name_taken");

        var categoryIds = request.CategoryIds.Distinct().ToList();
        if (await db.QuizCategories.CountAsync(x => categoryIds.Contains(x.Id), ct) != categoryIds.Count)
            throw new BadRequestException("A category does not exist.", "unknown_category");

        var locationIds = request.LocationIds.Distinct().ToList();
        if (await db.Locations.CountAsync(x => locationIds.Contains(x.Id), ct) != locationIds.Count)
            throw new BadRequestException("A location does not exist.", "unknown_location");

        quiz.Name = name;

        db.QuizCategoryLinks.RemoveRange(quiz.Categories.Where(x => !categoryIds.Contains(x.CategoryId)).ToList());
        quiz.Categories.AddRange(categoryIds
            .Where(c => quiz.Categories.All(x => x.CategoryId != c))
            .Select(c => new QuizCategoryLink { CategoryId = c })
            .ToList());

        db.QuizLocations.RemoveRange(quiz.Locations.Where(x => !locationIds.Contains(x.LocationId)).ToList());
        quiz.Locations.AddRange(locationIds
            .Where(l => quiz.Locations.All(x => x.LocationId != l))
            .Select(l => new QuizLocation { LocationId = l })
            .ToList());
    }

    private static IQueryable<QuizHostDto> HostDtos(IQueryable<QuizHost> hosts) =>
        hosts
            .OrderBy(x => x.Member.User.Username)
            .Select(x => new QuizHostDto(
                new UserBriefDto(x.Member.User.Id, x.Member.User.Username, x.Member.User.Rating, x.Member.User.ProfileImage),
                new QuizPermissionsDto(x.ManageEditions, x.ManageQuestions, x.ManageApplications),
                x.CreatedAt));
}
