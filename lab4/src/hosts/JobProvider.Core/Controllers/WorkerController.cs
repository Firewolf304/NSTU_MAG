using JobProvider.Domain.DTO;
using JobProvider.Domain.Enums;
using JobProvider.Infrastructure.Persistence;
using JobProvider.Infrastructure.Persistence.Migrations;
using JobProvider.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace JobProvider.Core.Controllers;


[ApiController]
[Route("workers")]
public class WorkerController (AppDbContext db, CollectionOrchestrator orchestrator
) : ControllerBase
{
    [HttpGet]
    public async Task<List<ActiveRunsDTO>> GetActiveRuns() {
        return (await orchestrator.GetActiveRuns()).Select(runs => 
            new ActiveRunsDTO(runs.SearchQueryId, runs.Provider)).ToList();
    }
        
}