using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SgfDevs.Members;
using SgfDevs.Models;
using Umbraco.Cms.Core;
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
    IUmbracoMapper mapper,
    IMemberService members,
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
        using var scope = scopes.CreateCoreScope();
        scope.EagerWriteLock(Constants.Locks.MemberTree);

        if (await manager.FindByEmailAsync(model.Email) != null)
        {
            return RegistrationError(DuplicateEmail);
        }

        if (await manager.FindByNameAsync(model.Username) != null)
        {
            return RegistrationError(DuplicateUsername);
        }

        var identity = MemberIdentityUser.CreateNew(
            username: model.Username,
            email: model.Email,
            memberTypeAlias: "Member",
            isApproved: true,
            name: $"{model.FirstName} {model.LastName}");
        identity.AddRole(RegistrationRole);

        var created = await manager.CreateAsync(identity, model.Password);
        if (!created.Succeeded)
        {
            return RegistrationError(CreationError(created));
        }

        var member = members.GetById(identity.Key);
        if (member is not { IsApproved: true })
        {
            return RegistrationError(RegistrationFailed);
        }

        member.SetValue("firstName", model.FirstName);
        member.SetValue("lastName", model.LastName);
        member.SetValue("username", model.Username);

        var saved = members.Save(member);
        if (!saved.Success || !member.IsApproved)
        {
            return RegistrationError(RegistrationFailed);
        }

        // Umbraco can cancel group creation without failing CreateAsync.
        if (!members.GetAllRoles(member.Id).Contains(RegistrationRole, StringComparer.OrdinalIgnoreCase))
        {
            return RegistrationError(RegistrationFailed);
        }

        var registered = await MemberAccess.GetApprovedIdentityAsync(members, mapper, identity);
        if (!MemberAccess.CanUseSession(registered))
        {
            return RegistrationError(RegistrationFailed);
        }

        MemberSignInCookies.Enlist(scopes.Context, Response);
        var result = await signInManager.PasswordSignInAsync(
            registered, model.Password, isPersistent: true, lockoutOnFailure: false);
        if (!result.Succeeded)
        {
            return RegistrationError(RegistrationFailed);
        }

        var completed = scope.Complete();
        if (!completed)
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
