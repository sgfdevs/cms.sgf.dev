using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SgfDevs.Newsletter;

namespace SGFDevs.Controllers;

[ApiController]
public class NewsletterController(NewsletterHelper newsletterHelper) : ControllerBase
{
    [HttpPost]
    [Route("api/newsletter/signup")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> NewsletterSignUp([FromForm] string email, [FromForm(Name = "name")] string? honeypot)
    {
        if (!string.IsNullOrEmpty(honeypot))
        {
            return Ok();
        }

        var accepted = await newsletterHelper.Subscribe(email);
        if (!accepted)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Ok();
    }
}
