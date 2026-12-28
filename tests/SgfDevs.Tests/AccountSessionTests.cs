using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Context;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using SgfDevs.Members;
using SGFDevs.Controllers;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core.Security;
using Xunit;

namespace SgfDevs.Tests;

public class AccountSessionTests
{
    [Fact]
    public void AnonymousSessionHasANullNameAndNoRequestToken()
    {
        var session = JsonSerializer.SerializeToElement(new MemberSession(), JsonSerializerOptions.Web);

        Assert.Equal(1, session.GetPropertyCount());
        Assert.Null(session.GetProperty("name").GetString());
    }

    [Fact]
    public void SignedInSessionOnlyReturnsTheNameAndRequestToken()
    {
        var signedIn = new MemberSession { Name = "Ada Example", RequestToken = "test-token" };
        var session = JsonSerializer.SerializeToElement(signedIn, JsonSerializerOptions.Web);

        Assert.Equal(2, session.GetPropertyCount());
        Assert.Equal("Ada Example", session.GetProperty("name").GetString());
        Assert.Equal("test-token", session.GetProperty("requestToken").GetString());
    }

    [Theory]
    [InlineData(true, -1, true)]
    [InlineData(true, 1, false)]
    [InlineData(true, null, true)]
    [InlineData(false, -1, false)]
    public void SessionRequiresApprovalAndRejectsOnlyUnexpiredLockouts(
        bool approved, int? minutesUntilExpiry, bool expected)
    {
        var identity = MemberIdentityUser.CreateNew("ada", "ada@example.test", "Member", approved, "Ada");
        identity.LockoutEnd = minutesUntilExpiry.HasValue
            ? DateTimeOffset.UtcNow.AddMinutes(minutesUntilExpiry.Value)
            : null;

        Assert.Equal(expected, MemberAccess.CanUseSession(identity));
    }

    [Fact]
    public void LoginLogExcludesRequestScopesAndTraceWithoutChangingSubsequentLogs()
    {
        var sink = new TestSink();
        using var log = new LoggerConfiguration().Enrich.FromLogContext().WriteTo.Sink(sink).CreateLogger();
        using var factory = new SerilogLoggerFactory(log);
        var logger = factory.CreateLogger<AccountSessionController>();
        using var activity = new Activity("request").Start();
        using var session = LogContext.PushProperty("HttpSessionId", "private");
        using var request = logger.BeginScope(new Dictionary<string, object> { ["RequestPath"] = "/private" });

        MemberLoginLog.Write(logger, "sign_in_failed", "server-id");

        var login = Assert.Single(sink.Events);
        Assert.Equal(LogEventLevel.Information, login.Level);
        Assert.Equal(["LoginOutcome", "RequestId", "SourceContext"], login.Properties.Keys.Order());
        Assert.Equal("sign_in_failed", Assert.IsType<ScalarValue>(login.Properties["LoginOutcome"]).Value);
        Assert.Equal("server-id", Assert.IsType<ScalarValue>(login.Properties["RequestId"]).Value);
        Assert.Null(login.TraceId);
        Assert.Null(login.SpanId);

        logger.LogInformation("Next event");
        var next = sink.Events.Last();
        Assert.Equal(activity.TraceId, next.TraceId);
        Assert.Contains("HttpSessionId", next.Properties.Keys);
        Assert.Contains("RequestPath", next.Properties.Keys);
    }

    [Fact]
    public void MissingCredentialsUseTheLoginFormFieldMessages()
    {
        var request = new MemberLoginRequest();
        var errors = new List<ValidationResult>();

        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);

        var fields = errors.ToDictionary(error => error.MemberNames.Single(), error => error.ErrorMessage);
        Assert.Equal("The User name field is required.", fields["Username"]);
        Assert.Equal("The Password field is required.", fields["Password"]);
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void LoginAcceptsUsernamesAndKeepsThePasswordLengthLimit(int length, bool expected)
    {
        var request = new MemberLoginRequest { Username = "ada", Password = new string('x', length) };

        var valid = Validator.TryValidateObject(request, new ValidationContext(request), null, validateAllProperties: true);

        Assert.Equal(expected, valid);
    }

    private sealed class TestSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
