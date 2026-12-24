using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SPC.API.Contracts.Auth;
using SPC.API.Contracts.Users;
using SPC.API.Data.Identity;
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

    private sealed class CapturingLogger<T> : CapturingLogger, ILogger<T>;

    private class CapturingLogger : ILogger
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

    // ---- Call sites (polish S5): the Warning is emitted where each service describes Identity errors ----

    private static Mock<UserManager<ApplicationUser>> UserManagerFailingWith(string code, string description)
    {
        var manager = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);
        manager.Setup(m => m.FindByIdAsync(It.IsAny<string>())).ReturnsAsync(new ApplicationUser { Id = "u1", UserName = "ana", IsActive = true });
        var failure = IdentityResult.Failed(new IdentityError { Code = code, Description = description });
        manager.Setup(m => m.ChangePasswordAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(failure);
        manager.Setup(m => m.GeneratePasswordResetTokenAsync(It.IsAny<ApplicationUser>())).ReturnsAsync("token");
        manager.Setup(m => m.ResetPasswordAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(failure);
        return manager;
    }

    private static void ShouldHaveLoggedOnlyTheCode(CapturingLogger logger, string code)
    {
        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain(code)
            .And.NotContain("Secret description").And.NotContain("ana@example.com").And.NotContain("Secreta12345");
    }

    [Fact]
    public async Task AuthService_ChangePassword_WithAnUnmappedIdentityError_LogsItsCodeAtWarning()
    {
        var logger = new CapturingLogger<AuthService>();
        var manager = UserManagerFailingWith("ChangeWeirdError", "Secret description for ana@example.com");
        var service = new AuthService(
            manager.Object, Mock.Of<ITokenService>(), Mock.Of<IRefreshTokenStore>(), Mock.Of<IRememberedDeviceStore>(),
            Mock.Of<ITwoFactorChallengeStore>(), logger);

        var result = await service.ChangePasswordAsync("u1", new ChangePasswordRequest("Secreta12345", "Nueva12345"), null);

        result.Details.Should().ContainSingle().Which.Code.Should().Be(AuthErrorCodes.Unknown);
        ShouldHaveLoggedOnlyTheCode(logger, "ChangeWeirdError");
    }

    [Fact]
    public async Task UserManagementService_ResetPassword_WithAnUnmappedIdentityError_LogsItsCodeAtWarning()
    {
        var logger = new CapturingLogger<UserManagementService>();
        var manager = UserManagerFailingWith("ResetWeirdError", "Secret description for ana@example.com");
        var service = new UserManagementService(
            manager.Object, Mock.Of<IRefreshTokenStore>(), Mock.Of<IRememberedDeviceStore>(), Mock.Of<ITwoFactorManagementService>(),
            Mock.Of<ISalesRepLookup>(), TimeProvider.System, logger);

        var result = await service.ResetPasswordAsync("u1", new ResetPasswordRequest("Secreta12345"));

        result.Details.Should().ContainSingle().Which.Code.Should().Be(AuthErrorCodes.Unknown);
        ShouldHaveLoggedOnlyTheCode(logger, "ResetWeirdError");
    }

    [Fact]
    public void AuthService_RequiresItsLogger()
    {
        var loggerParameter = typeof(AuthService).GetConstructors().Single().GetParameters().Last();

        loggerParameter.ParameterType.Should().Be(typeof(ILogger<AuthService>));
        loggerParameter.HasDefaultValue.Should().BeFalse();
    }
}
