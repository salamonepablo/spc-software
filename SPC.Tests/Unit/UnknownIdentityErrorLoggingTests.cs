using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using SPC.API.Services.Security;
using SPC.Shared.Security;

namespace SPC.Tests.Unit;

/// <summary>
/// An Identity error without a mapping is shown as the generic "unknown error" (i18n T3); the original Identity error
/// code is logged at Warning so support can diagnose it. Only the code is logged: not the description, not user input.
/// </summary>
public class UnknownIdentityErrorLoggingTests
{
    private sealed record Entry(LogLevel Level, string Message);

    private sealed class CapturingLogger : ILogger
    {
        public List<Entry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add(new Entry(logLevel, formatter(state, exception)));
    }

    [Fact]
    public void Describe_AnUnmappedIdentityError_LogsItsCodeAtWarningAndKeepsTheGenericDetail()
    {
        var logger = new CapturingLogger();
        var error = new IdentityError { Code = "UserLockoutNotEnabled", Description = "Secret description with user input ana@example.com" };

        var details = AuthMessages.Describe([error], new IdentityOptions(), logger);

        details.Should().ContainSingle().Which.Should().Be(new ErrorDetail(AuthMessages.UnknownError, AuthErrorCodes.Unknown));
        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain("UserLockoutNotEnabled").And.NotContain("Secret description").And.NotContain("ana@example.com");
    }

    [Fact]
    public void Describe_MappedIdentityErrors_LogNothing()
    {
        var logger = new CapturingLogger();
        var errors = new[]
        {
            new IdentityError { Code = "PasswordMismatch", Description = "x" },
            new IdentityError { Code = "DuplicateUserName", Description = "y" }
        };

        var details = AuthMessages.Describe(errors, new IdentityOptions(), logger);

        details.Select(detail => detail.Code).Should().Equal(AuthErrorCodes.PasswordMismatch, AuthErrorCodes.DuplicateUserName);
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Describe_MixedErrors_LogsOnlyTheUnmappedOnesAndKeepsTheOrder()
    {
        var logger = new CapturingLogger();
        var errors = new[]
        {
            new IdentityError { Code = "PasswordMismatch" },
            new IdentityError { Code = "WeirdOne" },
            new IdentityError { Code = "WeirdTwo" }
        };

        var details = AuthMessages.Describe(errors, new IdentityOptions(), logger);

        details.Select(detail => detail.Code).Should().Equal(AuthErrorCodes.PasswordMismatch, AuthErrorCodes.Unknown, AuthErrorCodes.Unknown);
        logger.Entries.Select(entry => entry.Message).Should().HaveCount(2)
            .And.Contain(message => message.Contains("WeirdOne")).And.Contain(message => message.Contains("WeirdTwo"));
    }
}
