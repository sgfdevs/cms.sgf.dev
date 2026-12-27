using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SgfDevs.Members;
using SgfDevs.Models;
using Umbraco.Cms.Core.Mapping;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AutoValidateAntiforgeryToken]
public sealed class RegistrationController(
    IMemberManager manager,
    SignInManager<MemberIdentityUser> signInManager,
    IMemberService members,
    IUmbracoMapper mapper,
    ICoreScopeProvider scopes) : ControllerBase
{
    private const string RegistrationRole = "SGF Devs";
    private const string DuplicateEmail = "A member with that email already exists.";
    private const string DuplicateUsername = "Ope. This username is already taken.";
    private const string RegistrationFailed = "Unable to register this account.";

    [HttpPost("register")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Register([FromBody] RegisterModel model)
    {
        if (await manager.FindByEmailAsync(model.Email) != null)
        {
            return RegistrationError(DuplicateEmail);
        }

        if (await manager.FindByNameAsync(model.Username) != null)
        {
            return RegistrationError(DuplicateUsername);
        }

        var member = members.CreateMember(model.Username, model.Email, $"{model.FirstName} {model.LastName}", "Member");
        member.IsApproved = true;
        member.SetValue("firstName", model.FirstName);
        member.SetValue("lastName", model.LastName);
        member.SetValue("username", model.Username);

        MemberIdentityUser? registered;
        // Umbraco's repository cache can retain a rolled-back username and reject an immediate retry.
        using (var scope = scopes.CreateCoreScope(repositoryCacheMode: RepositoryCacheMode.None))
        {
            var saved = members.Save(member);
            if (!saved.Success)
            {
                return RegistrationError(RegistrationFailed);
            }

            var identity = mapper.Map<MemberIdentityUser>(member);
            if (identity == null)
            {
                return RegistrationError(RegistrationFailed);
            }

            var password = await manager.AddPasswordAsync(identity, model.Password);
            if (!password.Succeeded)
            {
                return RegistrationError(CreationError(password));
            }

            members.AssignRole(member.Id, RegistrationRole);
            var roles = members.GetAllRoles(member.Id);
            if (!roles.Contains(RegistrationRole, StringComparer.OrdinalIgnoreCase))
            {
                return RegistrationError(RegistrationFailed);
            }

            // Umbraco can report success even when a saving notification cancels the password update.
            registered = await MemberAccess.GetFreshIdentityAsync(members, mapper, identity);
            if (!MemberAccess.MatchesStoredMember(identity, registered) || !MemberAccess.CanUseSession(registered))
            {
                return RegistrationError(RegistrationFailed);
            }

            var completed = scope.Complete();
            if (!completed)
            {
                return RegistrationError(RegistrationFailed);
            }
        }

        var signIn = await signInManager.PasswordSignInAsync(
            registered, model.Password, isPersistent: true, lockoutOnFailure: false);
        if (!signIn.Succeeded)
        {
            return RegistrationError(RegistrationFailed);
        }

        return NoContent();
    }

    internal static string CreationError(IdentityResult result)
    {
        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.DuplicateEmail)))
        {
            return DuplicateEmail;
        }

        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return DuplicateUsername;
        }

        if (result.Errors.Any(error => error.Code?.StartsWith("Password", StringComparison.Ordinal) == true))
        {
            return "Password too weak";
        }

        return RegistrationFailed;
    }

    private ActionResult RegistrationError(string message)
    {
        ModelState.AddModelError(string.Empty, message);
        return ValidationProblem(ModelState);
    }
}
