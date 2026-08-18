using CmsSync.Api.Authentication;
using CmsSync.Core.Ingestion;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CmsSync.Api.Controllers;

[ApiController]
[Route("cms/events")]
[Authorize(Policy = AuthPolicies.CmsWriter)]
public sealed partial class CmsEventsController(
    ICmsEventValidator validator,
    ICmsEventProcessor processor,
    ILogger<CmsEventsController> logger) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(1024 * 1024)]
    [ProducesResponseType<CmsBatchProcessingResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CmsBatchProcessingResult>> ProcessEvents(
        [FromBody] IReadOnlyList<CmsEventRequest>? events,
        CancellationToken cancellationToken)
    {
        var validation = validator.Validate(events);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                LogRejectedEvent(
                    logger,
                    error.EventIndex,
                    error.Field,
                    error.Message);
            }

            return BadRequest(new
            {
                message = "The CMS event batch is invalid.",
                errors = validation.Errors
            });
        }

        var result = await processor.ProcessAsync(validation.Events, cancellationToken);
        return Ok(result);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Rejected CMS event at batch index {EventIndex}: field {Field}, reason {Reason}")]
    private static partial void LogRejectedEvent(
        ILogger logger,
        int eventIndex,
        string field,
        string reason);
}
