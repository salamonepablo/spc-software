using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using SPC.Shared.Security;

namespace SPC.API.Services.Security;

/// <summary>
/// One user-facing error: the Spanish text (kept for backward compatibility), its stable <see cref="AuthErrorCodes"/>
/// code and, for parameterized messages, the number the text contains (minimum length, distinct characters).
/// </summary>
public sealed record ErrorDetail(string Text, string Code, int? Parameter = null);

/// <summary>
/// User-facing (Spanish) messages of the auth endpoints.
/// </summary>
public static class AuthMessages
{
    public const string InvalidCredentials = "Usuario o contraseña incorrectos";
    public const string LockedOut = "Cuenta bloqueada temporalmente. Intente más tarde.";
    public const string InvalidTwoFactorChallenge = "La verificación expiró o no es válida. Inicie sesión nuevamente.";
    public const string InvalidTwoFactorCode = "Código de verificación incorrecto.";
    public const string InvalidRecoveryCode = "Código de recuperación incorrecto.";
    public const string InvalidRefreshToken = "La sesión expiró. Inicie sesión nuevamente.";
    public const string MustChangePassword = "Debe cambiar la contraseña antes de continuar.";
    public const string PasswordChangeFailed = "No se pudo cambiar la contraseña.";
    public const string TwoFactorAlreadyEnabled = "La verificación en dos pasos ya está activa.";
    public const string TwoFactorNotEnabled = "La verificación en dos pasos no está activa.";
    public const string TwoFactorSetupRequired = "Primero genere la clave de verificación.";
    public const string TwoFactorConfirmationRequired = "Ingrese el código de verificación o la contraseña.";
    public const string UnsupportedLanguage = "Idioma no soportado. Use es-AR o en-US.";
    public const string InvalidPassword = "Contraseña incorrecta.";
    public const string UnknownError = "No se pudo completar la operación.";

    /// <summary>
    /// Text and code of a failed sign-in step.
    /// </summary>
    public static ErrorDetail Describe(AuthFailure failure) => failure switch
    {
        AuthFailure.LockedOut => new(LockedOut, AuthErrorCodes.LockedOut),
        AuthFailure.InvalidTwoFactorChallenge => new(InvalidTwoFactorChallenge, AuthErrorCodes.InvalidTwoFactorChallenge),
        AuthFailure.InvalidTwoFactorCode => new(InvalidTwoFactorCode, AuthErrorCodes.InvalidTwoFactorCode),
        AuthFailure.InvalidRecoveryCode => new(InvalidRecoveryCode, AuthErrorCodes.InvalidRecoveryCode),
        AuthFailure.InvalidRefreshToken => new(InvalidRefreshToken, AuthErrorCodes.InvalidRefreshToken),
        _ => new(InvalidCredentials, AuthErrorCodes.InvalidCredentials)
    };

    /// <summary>
    /// Maps Identity errors to a Spanish text and a stable code; an Identity error without a mapping gets the generic
    /// <see cref="AuthErrorCodes.Unknown"/> code instead of Identity's English description.
    /// </summary>
    public static IReadOnlyList<ErrorDetail> Describe(IEnumerable<IdentityError> errors, IdentityOptions options) =>
        errors.Select(error => DescribeError(error, options)).ToList();

    /// <summary>
    /// Like <see cref="Describe(IEnumerable{IdentityError}, IdentityOptions)"/>, and logs at Warning the original
    /// Identity error code of every error that has no mapping (the generic text hides it from the user, so support
    /// needs it to diagnose). Only the code is logged: not Identity's description and nothing the user typed.
    /// </summary>
    public static IReadOnlyList<ErrorDetail> Describe(IEnumerable<IdentityError> errors, IdentityOptions options, ILogger logger)
    {
        var details = new List<ErrorDetail>();
        foreach (var error in errors)
        {
            var detail = DescribeError(error, options);
            if (detail.Code == AuthErrorCodes.Unknown)
            {
                logger.LogWarning("Identity error {IdentityErrorCode} has no mapping and was reported as {AuthErrorCode}",
                    error.Code, AuthErrorCodes.Unknown);
            }

            details.Add(detail);
        }

        return details;
    }

    private static ErrorDetail DescribeError(IdentityError error, IdentityOptions options) => error.Code switch
    {
        "PasswordMismatch" => new ErrorDetail("La contraseña actual es incorrecta.", AuthErrorCodes.PasswordMismatch),
        "PasswordTooShort" => new ErrorDetail(
            $"La contraseña debe tener al menos {options.Password.RequiredLength} caracteres.",
            AuthErrorCodes.PasswordTooShort, options.Password.RequiredLength),
        "PasswordRequiresUpper" => new ErrorDetail("La contraseña debe contener al menos una mayúscula.", AuthErrorCodes.PasswordRequiresUpper),
        "PasswordRequiresLower" => new ErrorDetail("La contraseña debe contener al menos una minúscula.", AuthErrorCodes.PasswordRequiresLower),
        "PasswordRequiresDigit" => new ErrorDetail("La contraseña debe contener al menos un número.", AuthErrorCodes.PasswordRequiresDigit),
        "PasswordRequiresNonAlphanumeric" => new ErrorDetail("La contraseña debe contener al menos un símbolo.", AuthErrorCodes.PasswordRequiresNonAlphanumeric),
        "PasswordRequiresUniqueChars" => new ErrorDetail(
            $"La contraseña debe tener al menos {options.Password.RequiredUniqueChars} caracteres distintos.",
            AuthErrorCodes.PasswordRequiresUniqueChars, options.Password.RequiredUniqueChars),
        "DuplicateUserName" => new ErrorDetail(UserManagementMessages.DuplicateUserName, AuthErrorCodes.DuplicateUserName),
        "InvalidUserName" => new ErrorDetail("El nombre de usuario no es válido.", AuthErrorCodes.InvalidUserName),
        "InvalidEmail" => new ErrorDetail("El correo electrónico no es válido.", AuthErrorCodes.InvalidEmail),
        "DuplicateEmail" => new ErrorDetail("El correo electrónico ya está en uso.", AuthErrorCodes.DuplicateEmail),
        "ConcurrencyFailure" => new ErrorDetail("Otro usuario modificó el registro. Intente nuevamente.", AuthErrorCodes.ConcurrencyFailure),
        _ => new ErrorDetail(UnknownError, AuthErrorCodes.Unknown)
    };

    /// <summary>
    /// Spanish texts of <see cref="Describe(IEnumerable{IdentityError}, IdentityOptions)"/>.
    /// </summary>
    public static IReadOnlyList<string> Translate(IEnumerable<IdentityError> errors, IdentityOptions options) =>
        Describe(errors, options).Select(detail => detail.Text).ToList();
}
