using CatalogService.Application.Catalog.GetCatalogPage;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence;

public class EfCatalogPageReader : ICatalogPageReader
{
    private readonly CatalogDbContext _context;

    public EfCatalogPageReader(CatalogDbContext context)
    {
        _context = context;
    }

    public async Task<GetCatalogPageResult?> GetBySlugAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        var page = await _context.CatalogPages
            .SingleOrDefaultAsync(page => page.Slug == slug, cancellationToken);
        if (page is null)
        {
            return null;
        }

        var presets = await _context.SearchPresets
            .Where(preset => preset.PageId == page.Id)
            .OrderBy(preset => preset.Position)
            .ThenBy(preset => preset.Id)
            .Select(preset => new CatalogPresetItem
            {
                Id = preset.Id,
                Title = preset.Title,
                Filters = preset.Filters,
                Sort = preset.Sort,
                Position = preset.Position
            })
            .ToListAsync(cancellationToken);
        return new GetCatalogPageResult
        {
            PageId = page.Id,
            Title = page.Title,
            Presets = presets
        };
    }
}