using JobProvider.Domain.DTO;
using JobProvider.Domain.Entities;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JobProvider.Core.Controllers;

[ApiController]
[Route("vacancies/")]
public class Vacancies (
    AppDbContext db
) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<Vacancy?> Get([FromRoute] Guid id, CancellationToken ct)
    {
        return await db.Vacancies.FindAsync(id, ct);
    }
    [HttpGet("{id:guid}/pretty")]
    public async Task<ActionResult<VacancyDto>> GetPretty([FromRoute] Guid id, CancellationToken ct)
    {
        var vacancyDto = await db.Vacancies
            .Where(v => v.Id == id)
            .Select(v => new VacancyDto
            {
                Id = v.Id,
                Title = v.Title,
                CompanyName = v.CompanyName,
                Location = v.Location,
                SalaryFrom = v.SalaryFrom,
                SalaryTo = v.SalaryTo,
                SalaryCurrency = v.SalaryCurrency,
                Url = v.Url,
                Description = v.Description,
                Experience = v.Experience,
                IsBlacklist = v.IsBlacklist,
                
                // Магия разделения флагов:
                BlacklistReasons = v.BlacklistReason == BlacklistReason.None
                    ? Array.Empty<string>()
                    : v.BlacklistReason.ToString()
                        .Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries)
            })
            .FirstOrDefaultAsync(ct);

        if (vacancyDto == null)
        {
            return NotFound(); // Тупо возвращать null некорректно для API, лучше давать 404
        }

        return Ok(vacancyDto);

    }
}