using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

// Quiz categories as a tree of any depth. Everyone reads them, admins manage them.
public sealed class CategoryService(PubDbContext db)
{
    public Task<List<CategoryDto>> AllAsync(CancellationToken ct) =>
        db.QuizCategories
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new CategoryDto(x.Id, x.Name, x.ParentId))
            .ToListAsync(ct);

    // the category and all categories below it, at any depth
    public async Task<List<int>> WithDescendantsAsync(int id, CancellationToken ct)
    {
        var children = (await db.QuizCategories
                .Where(x => x.ParentId != null)
                .Select(x => new { x.Id, ParentId = x.ParentId!.Value })
                .ToListAsync(ct))
            .ToLookup(x => x.ParentId, x => x.Id);

        var all = new List<int> { id };
        for (var i = 0; i < all.Count; i++)
            all.AddRange(children[all[i]]);

        return all;
    }

    public async Task<CategoryDto> CreateAsync(CategoryRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        await CheckParentAsync(null, request.ParentId, ct);
        await EnsureNameFreeAsync(request.ParentId, name, null, ct);

        var category = new QuizCategory { Name = name, ParentId = request.ParentId };
        db.QuizCategories.Add(category);
        await db.SaveChangesAsync(ct);

        return new CategoryDto(category.Id, category.Name, category.ParentId);
    }

    // renames it, or moves it with its subcategories under another parent
    public async Task<CategoryDto> UpdateAsync(int id, CategoryRequest request, CancellationToken ct)
    {
        var category = await FindAsync(id, ct);
        var name = request.Name.Trim();
        await CheckParentAsync(id, request.ParentId, ct);
        await EnsureNameFreeAsync(request.ParentId, name, id, ct);

        category.Name = name;
        category.ParentId = request.ParentId;
        await db.SaveChangesAsync(ct);

        return new CategoryDto(category.Id, category.Name, category.ParentId);
    }

    // only a category nothing uses: no subcategories and no quizzes
    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var category = await FindAsync(id, ct);

        if (await db.QuizCategories.AnyAsync(x => x.ParentId == id, ct)
            || await db.Quizzes.AnyAsync(q => q.Categories.Any(c => c.CategoryId == id), ct))
            throw new ConflictException("The category still has subcategories or quizzes.", "category_in_use");

        db.QuizCategories.Remove(category);
        await db.SaveChangesAsync(ct);
    }

    private async Task<QuizCategory> FindAsync(int id, CancellationToken ct) =>
        await db.QuizCategories.SingleOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new NotFoundException("Category not found.");

    // the parent must exist, and a category can not go under itself or one of its own subcategories
    private async Task CheckParentAsync(int? id, int? parentId, CancellationToken ct)
    {
        if (parentId is not { } parent)
            return;

        if (!await db.QuizCategories.AnyAsync(x => x.Id == parent, ct))
            throw new BadRequestException("The parent category does not exist.", "unknown_category");

        if (id is { } self && (await WithDescendantsAsync(self, ct)).Contains(parent))
            throw new BadRequestException("A category can not go under itself or its own subcategory.", "category_cycle");
    }

    private async Task EnsureNameFreeAsync(int? parentId, string name, int? exceptId, CancellationToken ct)
    {
        if (await db.QuizCategories.AnyAsync(x => x.ParentId == parentId && x.Name == name && x.Id != exceptId, ct))
            throw new ConflictException("There already is a category with that name here.", "name_taken");
    }
}
