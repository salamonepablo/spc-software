# Security

## Identity store

- ASP.NET Core Identity, owned by `SPC.API`, in a separate `SPCIdentityDbContext`.
- Same database and connection string as the business `SPCDbContext`, schema `auth`,
  own migrations (`SPC.API/Data/Identity/Migrations`) and own history table `auth.__EFMigrationsHistory`.
- Migrations are applied at API startup (except environment `Testing`), then roles are seeded.
- Roles: `Admin`, `Ventas`, `Consulta` (`SPC.Shared/Security/Roles.cs`).

Add an Identity migration:

```bash
dotnet ef migrations add <Name> --context SPCIdentityDbContext --project SPC.API --output-dir Data/Identity/Migrations
```

## Password and lockout policy

Section `Security:Identity` (defaults shown):

| Key | Default |
|-----|---------|
| `PasswordRequiredLength` | 12 |
| `PasswordRequireUppercase` | true |
| `PasswordRequireLowercase` | true |
| `PasswordRequireDigit` | true |
| `PasswordRequireNonAlphanumeric` | false |
| `LockoutMaxFailedAttempts` | 5 |
| `LockoutMinutes` | 15 |

Lockout applies to new users. Email is optional and not unique (accounts use user names).

## First administrator

When the user store is empty and both settings are present, the API creates the user in role `Admin`
with `MustChangePassword = true`:

| Environment variable | Meaning |
|----------------------|---------|
| `Security__Bootstrap__AdminUserName` | User name of the first admin |
| `Security__Bootstrap__AdminPassword` | Initial password (must satisfy the policy) |
| `Security__Bootstrap__AdminDisplayName` | Optional display name (defaults to the user name) |

- If any user exists, the bootstrap does nothing.
- If no user exists and the settings are missing, the API only logs a warning.
- The password is never logged. Remove the variables after the first start; do not store them in `appsettings*.json`.
- If the password does not satisfy the policy, startup fails with the Identity error codes.
