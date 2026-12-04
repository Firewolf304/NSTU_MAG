using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JobProvider.Core.Controllers;

[ApiController]
[Route("search-queries")]
public class SearchQueriesController (
    SearchQueryScheduler scheduler, 
    AppDbContext db
) : ControllerBase
{
    /// <summary>Полностью заменить чёрный список фраз поискового запроса.</summary>
    [HttpPut("{id:guid}/blacklist")]
    public async Task<IResult> ReplaceBlacklist(
        [FromRoute] Guid id,
        [FromBody] ReplaceBlacklistRequest request,
        CancellationToken ct)
    {
        var query = await db.SearchQueries
            .Include(q => q.BlacklistPhrases)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
        if (query is null) return Results.NotFound();

        var phrases = (request.Phrases ?? [])
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (phrases.Any(p => p.Length > 500))
            return Results.BadRequest("Длина фразы не должна превышать 500 символов.");

        db.SearchQueryBlacklistPhrases.RemoveRange(query.BlacklistPhrases);
        query.BlacklistPhrases = phrases.Select(p => new SearchQueryBlacklistPhrase
        {
            Id = Guid.NewGuid(),
            SearchQueryId = id,
            Phrase = p
        }).ToList();
        query.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Results.Ok(query.BlacklistPhrases.Select(p => p.Phrase));
    }

    [HttpPost("{id:guid}/force")]
    public async Task<IResult> Force(
        [FromRoute] Guid id, 
        [FromQuery] ProviderType? provider,
        CancellationToken ct)
    {
        var exists = await db.SearchQueries.AnyAsync(q => q.Id == id, ct);
        if (!exists) return Results.NotFound();

        await scheduler.EnqueueForceAsync(id, provider, ct);
        return Results.Accepted();
    }

    [HttpGet]
    public async Task<List<SearchQueryDto>> Get(CancellationToken ct)
    {
        return await db.SearchQueries
            .AsNoTracking()
            .Select(q => new SearchQueryDto(
                q.Id,
                q.Text,
                q.IsActive,
                q.RefreshInterval,
                q.Region,
                q.FilterParametersJson,
                q.CreatedAt,
                q.UpdatedAt,
                q.LastRunAt,
                q.NextRunAt,
                q.BlacklistPhrases.Select(p => p.Phrase).ToArray()))
            .ToListAsync(ct);
    }
    
    [HttpGet("{id:guid}")]
    public async Task<SearchQuery?> Get(CancellationToken ct,  Guid id)
    {
        return await db.SearchQueries.FindAsync(id, ct);
    }

    public sealed record ReplaceBlacklistRequest(string[]? Phrases);

    public sealed record SearchQueryDto(
        Guid Id,
        string Text,
        bool IsActive,
        TimeSpan RefreshInterval,
        string? Region,
        string? FilterParametersJson,
        DateTimeOffset CreatedAt,
        DateTimeOffset? UpdatedAt,
        DateTimeOffset? LastRunAt,
        DateTimeOffset NextRunAt,
        string[] BlacklistPhrases);
}