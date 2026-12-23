using Microsoft.AspNetCore.Identity;

namespace SPC.API.Services.Security;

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

    /// <summary>
    /// Translates common Identity password errors to Spanish; unknown codes keep the Identity description.
    /// </summary>
    public static IReadOnlyList<string> Translate(IEnumerable<IdentityError> errors, IdentityOptions options) =>
        errors.Select(error => error.Code switch
        {
            "PasswordMismatch" => "La contraseña actual es incorrecta.",
            "PasswordTooShort" => $"La contraseña debe tener al menos {options.Password.RequiredLength} caracteres.",
            "PasswordRequiresUpper" => "La contraseña debe contener al menos una mayúscula.",
            "PasswordRequiresLower" => "La contraseña debe contener al menos una minúscula.",
            "PasswordRequiresDigit" => "La contraseña debe contener al menos un número.",
            "PasswordRequiresNonAlphanumeric" => "La contraseña debe contener al menos un símbolo.",
            "PasswordRequiresUniqueChars" =>
                $"La contraseña debe tener al menos {options.Password.RequiredUniqueChars} caracteres distintos.",
            _ => error.Description
        }).ToList();
}
