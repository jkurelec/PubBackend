using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

// The rules shared by organizations, quizzes and account deletion:
// a host hosts at least one quiz of the organization, and leaving ends all of it.
// Nothing here saves; the caller does, so it all lands at once.
internal static class Memberships
{
    // the quizzes a new host gets: at least one, each a quiz of the organization, none twice;
    // admins get none, they may do everything anyway
    public static async Task<List<QuizAssignmentRequest>> CheckAssignmentsAsync(
        PubDbContext db, int organizationId, OrganizationRole role, List<QuizAssignmentRequest> quizzes, CancellationToken ct)
    {
        if (role == OrganizationRole.Admin)
            return quizzes.Count == 0
                ? quizzes
                : throw new BadRequestException("Admins may do everything with every quiz, so they get no quizzes.", "quizzes_for_hosts_only");

        if (quizzes.Count == 0)
            throw new BadRequestException("A host hosts at least one quiz.", "quizzes_required");

        var ids = quizzes.Select(x => x.QuizId!.Value).ToList();
        if (ids.Distinct().Count() != ids.Count)
            throw new BadRequestException("A quiz is listed twice.", "duplicate_quiz");

        var found = await db.Quizzes.CountAsync(x => x.OrganizationId == organizationId && ids.Contains(x.Id), ct);
        return found == ids.Count
            ? quizzes
            : throw new BadRequestException("A quiz is not one of this organization's.", "unknown_quiz");
    }

    public static void AddHosts(PubDbContext db, OrganizationMember member, IEnumerable<QuizAssignmentRequest> quizzes) =>
        db.QuizHosts.AddRange(quizzes.Select(x => new QuizHost
        {
            OrganizationId = member.OrganizationId,
            QuizId = x.QuizId!.Value,
            Member = member,
            ManageEditions = x.ManageEditions,
            ManageQuestions = x.ManageQuestions,
            ManageApplications = x.ManageApplications
        }));

    // leaving or being removed: the memberships end together with their quiz assignments
    public static async Task EndAsync(PubDbContext db, IQueryable<OrganizationMember> members, CancellationToken ct)
    {
        var ending = await members.ToListAsync(ct);
        var ids = ending.Select(x => x.Id).ToList();

        db.QuizHosts.RemoveRange(await db.QuizHosts.Where(x => ids.Contains(x.MemberId)).ToListAsync(ct));
        db.OrganizationMembers.RemoveRange(ending);
    }

    // takes hosts off quizzes; a host left without any quiz leaves the organization
    public static async Task RemoveHostsAsync(PubDbContext db, IReadOnlyCollection<QuizHost> hosts, CancellationToken ct)
    {
        db.QuizHosts.RemoveRange(hosts);

        var removed = hosts.Select(x => x.Id).ToList();
        var memberIds = hosts.Select(x => x.MemberId).Distinct().ToList();

        var leaving = await db.OrganizationMembers
            .Where(m => memberIds.Contains(m.Id)
                && m.Role == OrganizationRole.Host
                && !db.QuizHosts.Any(h => h.MemberId == m.Id && !removed.Contains(h.Id)))
            .ToListAsync(ct);

        db.OrganizationMembers.RemoveRange(leaving);
    }
}
