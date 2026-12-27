using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SgfDevs.Members;
using SGFDevs.ViewModels;

namespace SGFDevs.Controllers;

[ApiController]
public sealed class DirectoryController(MemberDirectory directory, MemberSkills memberSkills) : ControllerBase
{
    [Route("api/tags/skills")]
    public async Task<IEnumerable<string>> GetAllSkills()
    {
        var skills = await memberSkills.GetSkillsAsync();
        return skills.Select(MemberSkills.Label);
    }

    [HttpGet("api/directory/filters/skills")]
    public async Task<ActionResult<IEnumerable<SkillFilter>>> GetSkillsFilters()
    {
        var skills = await memberSkills.GetSkillsAsync();
        return Ok(skills.Select(skill => new SkillFilter(skill.Id, MemberSkills.Label(skill))));
    }

    [HttpGet("api/directory/search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public ActionResult<DirectoryResponse> GetSearch([FromQuery] int[]? skills)
    {
        var result = directory.Search(skills);
        if (result == null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return result;
    }

    [HttpGet("api/directory/featured")]
    public ActionResult<DirectoryResponse> GetFeatured() => directory.GetFeatured();
}
