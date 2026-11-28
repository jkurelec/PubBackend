using System.ComponentModel.DataAnnotations;
using PubBackend.Data.Entities;

namespace PubBackend.Dtos;

// create and edit editions, write questions, handle team applications
public sealed record QuizPermissionsDto(bool ManageEditions, bool ManageQuestions, bool ManageApplications)
{
    public static readonly QuizPermissionsDto All = new(true, true, true);
}

public sealed record QuizBriefDto(int Id, string Name, string? ProfileImage, int Rating, OrganizationBriefDto Organization);

public sealed record QuizDto(
    int Id,
    string Name,
    string? ProfileImage,
    int Rating,
    OrganizationBriefDto Organization,
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyList<LocationDto> Locations,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    UserBriefDto? UpdatedBy);

// a quiz the logged in user works on: owners and admins may do everything, hosts what they were given
public sealed record MyQuizDto(QuizBriefDto Quiz, OrganizationRole Role, QuizPermissionsDto Permissions);

public sealed record QuizHostDto(UserBriefDto User, QuizPermissionsDto Permissions, DateTime Since);

public sealed record CategoryDto(int Id, string Name, int? ParentId);

public sealed class QuizSearchRequest
{
    // words of the name, diacritics and letter case ignored
    public string? Search { get; set; }

    public int? OrganizationId { get; set; }

    // a category finds its subcategories' quizzes too
    public int? CategoryId { get; set; }
}

public class QuizRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = null!;

    [Required, MinLength(1), MaxLength(10)]
    public List<int> CategoryIds { get; set; } = null!;

    [Required, MinLength(1), MaxLength(20)]
    public List<int> LocationIds { get; set; } = null!;
}

public sealed class CreateQuizRequest : QuizRequest
{
    [Required]
    public int? OrganizationId { get; set; }
}

public sealed class CategoryRequest
{
    [Required, StringLength(60, MinimumLength = 2)]
    public string Name { get; set; } = null!;

    // null for a top level category
    public int? ParentId { get; set; }
}
