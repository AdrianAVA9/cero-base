using Asp.Versioning;
using Fintrack.Server.Infrastructure.Authorization;
using Fintrack.Server.Application.Dashboard.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Fintrack.Server.Api.Controllers.Dashboard
{
    [Authorize]
    [ApiController]
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/dashboard")]
    public class DashboardController : ControllerBase
    {
        private readonly ISender _sender;

        public DashboardController(ISender sender)
        {
            _sender = sender;
        }

        // Aggregates budgets, expenses and incomes, so it needs all three read permissions.
        [HttpGet("summary")]
        [HasPermission(Permissions.BudgetsRead)]
        [HasPermission(Permissions.ExpensesRead)]
        [HasPermission(Permissions.IncomesRead)]
        public async Task<IActionResult> GetSummary([FromQuery] DateTimeOffset? referenceDate, CancellationToken cancellationToken)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var query = new GetDashboardSummaryQuery(userId, referenceDate);
            var result = await _sender.Send(query, cancellationToken);
            
            return Ok(result);
        }
    }
}
