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

## API authentication (JWT)

The API issues its own tokens; there is no cookie authentication in the API.

- **Access token**: JWT (HS256), sent as `Authorization: Bearer <token>`. Lifetime 15 minutes, clock skew 1 minute.
  Claims: `sub` (user id), `name` (user name), `display_name`, `role` (one per role),
  `must_change_password` (only when true, value `"true"`). Inbound claim mapping is disabled
  (`SPC.Shared/Security/SpcClaimTypes.cs`).
- **Refresh token**: random 32 bytes (base64url), stored only as SHA-256 in `auth.RefreshTokens`.
  Every `/refresh` rotates it. Presenting a token that was already rotated or revoked revokes the whole
  family (all tokens of that login) and returns 401 — theft detection. A session ends after 8 idle hours
  or 7 days after login, whichever comes first. Deactivated users cannot refresh.
- **Remembered device** ("recordar este equipo"): after a successful 2FA step with `rememberDevice: true`
  the API returns a `deviceToken` (random 32 bytes, stored as SHA-256 in `auth.RememberedDevices`,
  30 days). Sending it with `/login` for the same user skips the 2FA step. Disabling 2FA (and the admin
  2FA reset, `ITwoFactorManagementService.ResetAsync`) revokes all of the user's devices.
- **2FA challenge**: when 2FA is required, `/login` returns `twoFactorToken` (5 minutes, single use,
  bound to the user, stored as SHA-256 in `auth.TwoFactorChallenges`).

Section `Security:Jwt`:

| Key | Default | Notes |
|-----|---------|-------|
| `Issuer` | `SPC.API` | |
| `Audience` | `SPC` | |
| `SigningKey` | — | **Required**, at least 32 bytes. Startup fails when missing or shorter. |
| `AccessTokenMinutes` | 15 | |
| `RefreshTokenIdleHours` | 8 | Idle session timeout |
| `RefreshTokenAbsoluteDays` | 7 | Maximum session length |
| `RememberedDeviceDays` | 30 | |
| `TwoFactorChallengeMinutes` | 5 | |

The signing key comes only from environment variables or user-secrets:

| Environment variable | Meaning |
|----------------------|---------|
| `Security__Jwt__SigningKey` | HMAC key, 32+ random bytes (e.g. `openssl rand -base64 48`) |

`appsettings.Development.json` holds a development-only key; tests set their own key in
`SPCWebApplicationFactory`. Rotating the key invalidates all access tokens (users refresh or log in again).

### Endpoints (`/api/auth`)

| Method | Route | Auth | Result |
|--------|-------|------|--------|
| POST | `/login` `{userName, password, deviceToken?}` | anonymous, rate limited | 200 tokens, or 200 `{requiresTwoFactor: true, twoFactorToken}` |
| POST | `/login/2fa` `{twoFactorToken, code, rememberDevice}` | anonymous, rate limited | 200 tokens (+ `deviceToken`) |
| POST | `/login/recovery` `{twoFactorToken, recoveryCode}` | anonymous, rate limited | 200 tokens; each code works once |
| POST | `/refresh` `{refreshToken}` | anonymous | 200 new token pair |
| POST | `/logout` `{refreshToken}` | bearer | 204, revokes the session (token family) |
| POST | `/change-password` `{currentPassword, newPassword}` | bearer | 200 new token pair; clears `MustChangePassword`, revokes all previous refresh tokens |
| GET | `/me` | bearer | user, roles, `mustChangePassword`, `twoFactorEnabled` |
| POST | `/2fa/setup` | bearer | `{sharedKey, authenticatorUri}` (`otpauth://totp/SPC:{user}?secret=…&issuer=SPC&digits=6`) |
| POST | `/2fa/enable` `{code}` | bearer | `{recoveryCodes}` (10) |
| POST | `/2fa/disable` `{code}` or `{password}` | bearer | 204, revokes remembered devices |
| POST | `/2fa/recovery-codes` `{code}` | bearer | `{recoveryCodes}` (10 new, old ones invalid) |

Token response: `{accessToken, accessTokenExpiresAtUtc, refreshToken, mustChangePassword, user{id, userName, displayName, roles}, deviceToken, requiresTwoFactor: false}`.

Errors (`{error, errors?}`):

- Wrong password, unknown user or inactive user: 401 `Usuario o contraseña incorrectos` (no user enumeration).
- Locked out (5 failures, 15 minutes; wrong 2FA and recovery codes count too): 401
  `Cuenta bloqueada temporalmente. Intente más tarde.`
- Invalid/expired refresh token: 401. Password policy errors: 400 with Spanish messages in `errors`.
- While the token carries `must_change_password`, the `/2fa/*` endpoints return 403
  `Debe cambiar la contraseña antes de continuar.` Business endpoints return 403 (see Authorization).

## Authorization (roles)

Policies (`SPC.Shared/Security/Policies.cs`), registered by `AddSpcAuthorization`:

| Policy | Roles | Used by |
|--------|-------|---------|
| `ReadAccess` | Consulta, Ventas, Admin | every business GET; **fallback policy** for any endpoint without metadata |
| `WriteAccess` | Ventas, Admin | every business POST/PUT/PATCH/DELETE |
| `AdminOnly` | Admin | user management (`/api/users/*`, every method) |

Every policy also fails while the token carries `must_change_password`, so such a user only reaches `/api/auth/me`,
`/change-password` and `/logout` (they use the default policy: authenticated user).

All business routes, `/` and `/api/license` are mapped inside one route group in `Program.cs` with
`RequireBusinessAuthorization()` (`BusinessEndpointAuthorization`): GET/HEAD get `ReadAccess`, any other method
`WriteAccess`. New endpoint modules mapped on that group inherit the rule; a route can add a stricter policy
(e.g. `.RequireAuthorization(Policies.AdminOnly)`), which is combined with the group policy.

Anonymous routes: only `/api/auth/login`, `/login/2fa`, `/login/recovery` and `/refresh`.
Results: no or invalid token → 401; authenticated without the role, or must change the password → 403. The
request is rejected before the handler runs, so no data changes.

`AuthorizationMatrixTests` enumerates every endpoint from `EndpointDataSource` and fails if an endpoint is
anonymous outside that list, lacks authorization metadata, is a non-GET business route without `WriteAccess`, or
is a `/api/users` route without `AdminOnly`.

Tests: `SPCWebApplicationFactory` adds a test-only scheme (never in the app). Requests with a bearer token or to
`/api/auth/*` use the real JWT scheme; other requests are authenticated from headers: `X-Test-Role` (default
`Admin`), `X-Test-Anonymous: true` (no identity), `X-Test-MustChangePassword: true`.

Swagger (Development only) declares the `Bearer` scheme: log in, then paste the access token in "Authorize".

## User management

`/api/users` (`UsersEndpoints` → `IUserManagementService`) is mapped outside the business group with
`RequireAuthorization(Policies.AdminOnly)` on every method, including GET. Ventas/Consulta → 403, anonymous → 401,
Admin with `must_change_password` → 403. There is no delete: users are disabled so audit columns keep pointing at them.

| Method | Route | Body | Effect |
|--------|-------|------|--------|
| GET | `/api/users` | — | list ordered by user name |
| GET | `/api/users/{id}` | — | one user, 404 if unknown |
| POST | `/api/users` | `{userName, displayName, role, initialPassword, salesRepId?}` | 201 + `Location`; `mustChangePassword = true` |
| PUT | `/api/users/{id}` | `{displayName, role, salesRepId?}` | 200; `salesRepId` null clears the link; a role change revokes the user's refresh tokens |
| POST | `/api/users/{id}/disable` | — | `isActive = false`, revokes refresh tokens and remembered devices |
| POST | `/api/users/{id}/enable` | — | `isActive = true` (old sessions stay revoked) |
| POST | `/api/users/{id}/reset-password` | `{newPassword}` | sets the password, `mustChangePassword = true`, clears lockout, revokes refresh tokens |
| POST | `/api/users/{id}/reset-2fa` | — | `ITwoFactorManagementService.ResetAsync` (2FA off, key discarded, remembered devices revoked) and revokes refresh tokens |
| POST | `/api/users/{id}/unlock` | — | clears lockout and the failed-attempt counter |

User response: `{id, userName, displayName, roles, isActive, twoFactorEnabled, mustChangePassword,
lockedOutUntilUtc, salesRepId, createdAtUtc}` (`lockedOutUntilUtc` is null unless the lockout is still running).
Every action returns the updated user; unknown id → 404 `Usuario no encontrado`.

Validation (400 `{error, errors?}`, nothing is stored):

- Role not exactly one of `Admin`, `Ventas`, `Consulta` (case-sensitive): `Rol inválido`.
- User name already taken (case-insensitive): `El usuario ya existe`. Blank user name or display name: `El nombre de
  usuario es obligatorio` / `El nombre para mostrar es obligatorio`.
- `salesRepId` not an active business `SalesRep`: `Vendedor no encontrado`.
- Password policy: `La contraseña no cumple la política` with the Spanish rule messages in `errors` (same translation
  as `/api/auth/change-password`).

Safety rules:

- An Admin cannot disable itself (`No puede desactivar su propio usuario`) or remove its own Admin role
  (`No puede quitarse el rol de administrador`); renaming itself is allowed.
- Disabling or demoting the last active Admin → `Debe quedar al menos un administrador activo`. Inactive Admins do
  not count.

Changes take effect at the next token: refresh tokens are revoked, and an already issued access token stays valid
until it expires (15 minutes). Login and refresh already reject inactive users (401).

## Login rate limit

Fixed window per client IP, shared by `/login`, `/login/2fa` and `/login/recovery`; over the limit → 429.

| Key (`Security:RateLimit`) | Default |
|-----|---------|
| `LoginPermitLimit` | 10 |
| `LoginWindowSeconds` | 60 |

The partition key is the connection's remote IP. When the Web (BFF) calls the API server-side, all logins share
the Web server's IP until forwarded headers are configured.
