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
| GET | `/me` | bearer | user, roles, `mustChangePassword`, `twoFactorEnabled`, `preferredLanguage` (`null` = follow the browser) |
| PUT | `/me/language` `{language}` | bearer | 204; `es-AR` or `en-US` (any case), `null`/blank clears it; other values: 400 `Idioma no soportado. Use es-AR o en-US.` and nothing changes. Allowed while `must_change_password`, like `/me` |
| POST | `/2fa/setup` | bearer | `{sharedKey, authenticatorUri}` (`otpauth://totp/SPC:{user}?secret=…&issuer=SPC&digits=6`) |
| POST | `/2fa/enable` `{code}` | bearer | `{recoveryCodes}` (10) |
| POST | `/2fa/disable` `{code}` or `{password}` | bearer | 204, revokes remembered devices |
| POST | `/2fa/recovery-codes` `{code}` | bearer | `{recoveryCodes}` (10 new, old ones invalid) |

Token response: `{accessToken, accessTokenExpiresAtUtc, refreshToken, mustChangePassword, user{id, userName, displayName, roles, preferredLanguage}, deviceToken, requiresTwoFactor: false}`.

Errors (`{error, errors?}`):

- Wrong password, unknown user or inactive user: 401 `Usuario o contraseña incorrectos` (no user enumeration).
- Locked out (5 failures, 15 minutes; wrong 2FA and recovery codes count too): 401
  `Cuenta bloqueada temporalmente. Intente más tarde.`
- Invalid/expired refresh token: 401. Password policy errors: 400 with Spanish messages in `errors`.
- While the token carries `must_change_password`, the `/2fa/*` endpoints return 403
  `Debe cambiar la contraseña antes de continuar.` Business endpoints return 403 (see Authorization).

### Error codes (`/api/auth/*`, `/api/users/*`)

Every error body of these routes keeps its Spanish `error` (and `errors`) text and adds a stable machine `code`
(`SPC.Shared/Security/AuthErrorCodes.cs`). Validation lists add `codes` and `parameters`, parallel to `errors`
(`parameters[i]` is the number inside a parameterized message such as the minimum length, otherwise `null`). Codes never
change once released; clients translate by code and fall back to `error` when the code is unknown or missing. An Identity
error without a specific mapping gets `auth.unknown_error` and a Spanish text, never Identity's English description.
The original Identity error code of every unmapped error is logged at Warning (`Identity error {IdentityErrorCode} has no
mapping...`; only the code: not the description, not user input) by the user management service and by the change-password path in `AuthService`, so support can diagnose it.
The login rate limit (429) has no body; the Web maps it to `auth.too_many_attempts` itself.

| Code | Where (Spanish `error`) |
| --- | --- |
| `auth.invalid_credentials` | login: `Usuario o contraseña incorrectos` |
| `auth.locked_out` | 2FA/recovery step of a locked account: `Cuenta bloqueada temporalmente. Intente más tarde.` |
| `auth.invalid_two_factor_challenge` | `La verificación expiró o no es válida. Inicie sesión nuevamente.` |
| `auth.invalid_two_factor_code` | `Código de verificación incorrecto.` |
| `auth.invalid_recovery_code` | `Código de recuperación incorrecto.` |
| `auth.invalid_refresh_token` | `La sesión expiró. Inicie sesión nuevamente.` |
| `auth.must_change_password` | 403 on `/2fa/*`: `Debe cambiar la contraseña antes de continuar.` |
| `auth.password_change_failed` | change password: `No se pudo cambiar la contraseña.` (details in `codes`) |
| `auth.invalid_password` | disable 2FA: `Contraseña incorrecta.` |
| `auth.language_unsupported` | `Idioma no soportado. Use es-AR o en-US.` |
| `auth.two_factor_already_enabled` | `La verificación en dos pasos ya está activa.` |
| `auth.two_factor_not_enabled` | `La verificación en dos pasos no está activa.` |
| `auth.two_factor_setup_required` | `Primero genere la clave de verificación.` |
| `auth.two_factor_confirmation_required` | `Ingrese el código de verificación o la contraseña.` |
| `auth.password_mismatch` | item of `codes`: `La contraseña actual es incorrecta.` |
| `auth.password_too_short` | item of `codes`, `parameters` = minimum length |
| `auth.password_requires_upper` | item of `codes`: `La contraseña debe contener al menos una mayúscula.` |
| `auth.password_requires_lower` | item of `codes`: `La contraseña debe contener al menos una minúscula.` |
| `auth.password_requires_digit` | item of `codes`: `La contraseña debe contener al menos un número.` |
| `auth.password_requires_non_alphanumeric` | item of `codes`: `La contraseña debe contener al menos un símbolo.` |
| `auth.password_requires_unique_chars` | item of `codes`, `parameters` = distinct characters |
| `auth.invalid_email` | item of `codes` (Identity): `El correo electrónico no es válido.` |
| `auth.duplicate_email` | item of `codes` (Identity): `El correo electrónico ya está en uso.` |
| `auth.concurrency_failure` | item of `codes` (Identity): `Otro usuario modificó el registro. Intente nuevamente.` |
| `auth.unknown_error` | generic fallback: `No se pudo completar la operación.` |
| `auth.unavailable` | Web only: API unreachable |
| `auth.too_many_attempts` | Web only: login rate limit (429, no body) |
| `auth.challenge_expired` | Web only: expired 2FA challenge cookie |
| `auth.unexpected_error` | Web only: unreadable or failed answer |
| `auth.session_expired` | Web only: 401 without a body |
| `auth.forbidden` | Web only: 403 without a body |
| `users.not_found` | `Usuario no encontrado` (404) |
| `users.invalid_role` | `Rol inválido` |
| `users.duplicate_user_name` | `El usuario ya existe` |
| `users.invalid_user_name` | item of `codes` (Identity) |
| `users.sales_rep_not_found` | `Vendedor no encontrado` |
| `users.user_name_required` | `El nombre de usuario es obligatorio` |
| `users.display_name_required` | `El nombre para mostrar es obligatorio` |
| `users.password_policy` | `La contraseña no cumple la política` (details in `codes`) |
| `users.create_failed` | `No se pudo crear el usuario` |
| `users.update_failed` | `No se pudo actualizar el usuario` |
| `users.last_admin` | `Debe quedar al menos un administrador activo` |
| `users.cannot_disable_self` | `No puede desactivar su propio usuario` |
| `users.cannot_demote_self` | `No puede quitarse el rol de administrador` |

The Web shows these through `SharedResource` keys `ApiError_<code with dots as underscores>` (for example
`ApiError_auth_password_too_short`, with `{0}` for the parameter) in both languages; `SharedResourceConsistencyTests`
checks that every code has a key.

## Authorization (roles)

Policies (`SPC.Shared/Security/Policies.cs`), registered by `AddSpcAuthorization`:

| Policy | Roles | Used by |
|--------|-------|---------|
| `ReadAccess` | Consulta, Ventas, Admin | every business GET; **fallback policy** for any endpoint without metadata |
| `WriteAccess` | Ventas, Admin | every business POST/PUT/PATCH/DELETE |
| `AdminOnly` | Admin | user management (`/api/users/*`, every method); creating sales reps (`POST /api/vendedores`) |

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
`Admin`), `X-Test-Anonymous: true` (no identity), `X-Test-MustChangePassword: true`, `X-Test-UserId` (default
`test-user-id`) and `X-Test-UserName` (default `test.{role}`).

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

## Audit

Every create, void, allocate and reverse stores who did it and when (S6). The acting user comes from
`ICurrentUser` (`SPC.Shared/Security`), implemented by `HttpContextCurrentUser` (`SPC.API/Services/Security`) from
the access token claims `sub` (user id) and `name` (user name). Command services receive `ICurrentUser` by
injection and stamp the fields with `AuditStamp` right before saving; they never read claims. No authenticated user
(background work, direct service use) → user fields null.

| Entity (table) | Operation | Fields |
|--------|-----------|--------|
| `Payment` (Payments) | create / void | `CreatedByUserId`, `CreatedByUserName`, `CreatedAtUtc` / `VoidedByUserId`, `VoidedByUserName`, `VoidedAtUtc` |
| `Invoice` (Invoices), `CreditNote`, `DebitNote`, `Quote` | create / void | same as Payment |
| `DeliveryNote` (DeliveryNotes) | create | `CreatedByUserId`, `CreatedByUserName`, `CreatedAtUtc` |
| `PaymentAllocation` (PaymentAllocations) | allocate (with the payment or later) / reverse | `AllocatedByUserId`, `AllocatedByUserName`, `AllocatedAtUtc` / `ReversedByUserId`, `ReversedByUserName`, `ReversedAtUtc` |

Rules:

- User id up to 450 characters, user name up to 256 (Identity limits), timestamps in UTC (`DateTime.UtcNow`).
- Voiding a payment reverses its active allocations with reason `Anulación del pago`; those allocations record the
  payment voider as reverser with the same timestamp as the void.
- Existing business dates keep their meaning: `AllocatedAt` is the allocation date (payment date or today) and
  `ReversedAt` the local reversal time; the `*AtUtc` columns are the audit timestamps.
- The void reason is still appended to `Notes` (`AppliesToDescription` for payments); no separate column.
- Idempotent replays (same `Idempotency-Key`, voiding an already voided payment) keep the original audit values.
- Rejected operations (validation error, 403, 404) store nothing.
- Rows created before this change keep null (unknown, legacy). Migration `AddAuditFields` only adds nullable columns.
- Audit fields are stored only; API responses are unchanged.
- Not audited today: `InternalDebitNote` (no create/void operation in the API) and delivery note void (no void
  operation exists).

## Login rate limit

Fixed window per client IP, shared by `/login`, `/login/2fa` and `/login/recovery`; over the limit → 429.

| Key (`Security:RateLimit`) | Default |
|-----|---------|
| `LoginPermitLimit` | 10 |
| `LoginWindowSeconds` | 60 |

The partition key is the connection's remote IP. When the Web (BFF) calls the API server-side, all logins share
the Web server's IP until forwarded headers are configured. The Web sends the browser IP as `X-Forwarded-For` on
every auth call; the API starts trusting it once ForwardedHeaders with known proxies is configured (T7). Until then
the Web's own login rate limit (below) is the per-browser limit.

## Web session (BFF)

`SPC.Web` is a backend-for-frontend: the browser only talks to the Web; the Web calls the API server-side with
the user's bearer token. Code: `SPC.Web/Security/`.

### Cookie

- Scheme `Cookies` (cookie `.AspNetCore.Cookies`): HttpOnly, SameSite=Lax, `Secure` always outside Development
  (Development allows http://localhost), not persistent, sliding idle expiration `Security:Session:IdleHours` (8).
- The principal carries only `sub`, `name`, `display_name`, `role`, `must_change_password` (when true) and
  `spc_session` (random 32-byte session id). **No API token is ever in the cookie.**
- Every request validates the cookie against the server-side token store; when the entry is missing (logout in
  another tab, refresh rejected, Web restart) the cookie is rejected and signed out → `/login`.

### Server-side tokens

- `IUserTokenStore` keyed by session id; `MemoryUserTokenStore` (IMemoryCache, sliding `IdleHours`, capped by
  `AbsoluteDays` = 7). Swap for a distributed implementation when the Web runs on more than one node.
  Restarting the Web signs everybody out.
- `BearerTokenHandler` (on every typed `HttpClient` that calls the API) adds `Authorization: Bearer`.
  The current session comes from the circuit's `AuthenticationStateProvider` inside interactive circuits
  (`CircuitServicesAccessor`, set by a `CircuitHandler`) and from `HttpContext` otherwise.
- `SessionTokenService` refreshes when the access token expires in less than 60 s, serialized per session with a
  `SemaphoreSlim` (two refreshes with the same token would trip the API's reuse detection and revoke the session).
- API 401 → one refresh + retry. If the refresh is rejected or the retry is 401 again, the session is removed and,
  inside a circuit, the user is sent to `/login?returnUrl=…` with a full page load. A refresh that fails because the
  API is unreachable keeps the session.

### Pages and routes

| Route | Render | Access | Notes |
|-------|--------|--------|-------|
| `/login` | static SSR form + antiforgery | anonymous | Usuario / Contraseña; sends `spc_device` as `deviceToken`; honors a local-only `returnUrl` |
| `/login/2fa` | static SSR | anonymous, needs pending challenge | code + "Recordar este equipo por 30 días" |
| `/login/recovery` | static SSR | anonymous, needs pending challenge | one recovery code |
| `/account/change-password` | static SSR | authenticated | re-issues the cookie from the new tokens |
| `/account` ("Mi cuenta") | interactive | authenticated | 2FA enable (QR + manual key, confirm code, 10 recovery codes shown once), disable (code or password), regenerate codes |
| `POST /language` (form: `language`, `returnUrl`, antiforgery token) | endpoint | anonymous | language selector of the top bar and the login page: anonymous → sets the culture cookie; signed in → `PUT /api/auth/me/language` through the account client, then redirects to `/account/language`; unsupported languages and non-local `returnUrl` are ignored |
| `GET /account/language?returnUrl=` | endpoint | authenticated | after saving a language: re-reads `preferredLanguage` from the API, refreshes the `spc_lang` claim of the session cookie and the culture cookie, redirects to the local `returnUrl` |
| `/users` ("Usuarios") | interactive | role Admin | list, create, edit name/role/vendedor, disable/enable, reset password, reset 2FA, unlock; API 400 text shown as-is |
| `/access-denied` | static | anonymous | target of 403 |
| `POST /logout` | endpoint + antiforgery | any | API logout (revokes refresh family), removes the store entry, signs out; keeps `spc_device` |
| `GET /print/delivery-notes/{id}[?download=true]` | endpoint | authenticated | proxies `/api/delivery-notes/{id}/pdf[/download]` |
| `GET /print/payments/{id}/receipt?format=Official\|X[&download=true]` | endpoint | authenticated | proxies `/api/payments/{id}/receipt/pdf[/download]` |

- Login errors: wrong user/password → `Usuario o contraseña incorrectos`; API messages such as the lockout text are
  shown as-is; API unreachable → `No se pudo conectar con el servidor. Intente nuevamente.`
- 2FA challenge: kept in cookie `spc_2fa` (Data Protection, time-limited 5 minutes, HttpOnly, Secure,
  SameSite=Strict, path `/login`), never in the URL.
- Remembered device: cookie `spc_device` (HttpOnly, Secure, SameSite=Lax, `RememberedDeviceDays` = 30), set when the
  API returns a `deviceToken`; it survives logout.
- `returnUrl`: only paths that start with a single `/` (no `//`, `/\`, schemes or control characters); anything else
  becomes `/` (`LocalReturnUrl`).
- PDF proxy streams the API body with its `Content-Type` and `Content-Disposition`, adds `Cache-Control: no-store`;
  API 404 → 404, 401 → login, 403 → access denied. The browser never calls the API directly.

### Language (i18n)

- The user's `PreferredLanguage` (`auth.AspNetUsers`, nvarchar(10), nullable) is set in "Mi cuenta" through
  `PUT /api/auth/me/language`; supported: `es-AR` (default) and `en-US`.
- The Web culture (Culture and UICulture) of each request and of the interactive circuit is, in order: the user's
  stored language (claim `spc_lang` in the session cookie, set at login and refreshed by `/account/language`),
  the `.AspNetCore.Culture` cookie, `Accept-Language` (any `en-*` is en-US, any `es-*` is es-AR), then es-AR.
- Texts live in `SPC.Web/Resources/SharedResource.resx` (Spanish, default) and `SharedResource.en.resx`; components use
  `@L["Key"]`. Numbers and dates follow the culture (`1.234,56` / `23/12/2026` vs `1,234.56` / `12/23/2026`).
- Language selector: the top bar (every page, also the login page) shows one button per language of
  `SupportedLanguages.All` ("ES | EN"), a plain form post to `POST /language`; "Mi cuenta" keeps its own select. Both
  lists come from `SupportedLanguages.All` and show each language in its own name (`Language_<tag>`).
- Stale language: a language changed on another device is picked up on the next full page load after
  `Localization:LanguageRefreshSeconds` (default 300; `0` checks on every page load): `SessionLanguageRefreshMiddleware`
  reads `/api/auth/me` and re-issues the `spc_lang` claim and the culture cookie when they differ. Login without a
  stored preference deletes an existing culture cookie so the browser language applies.
- Errors by code: the account, change-password, login and users screens translate API errors through
  `ApiErrorTexts` (resource `ApiError_<code>`; see "Error codes") and show the API's own text when the code is missing
  or unknown.
- Language picked on the login page: `POST /language` for an anonymous visitor also sets the short-lived marker cookie
  `spc_lang_pick` (30 minutes). At sign-in a user without a stored preference gets that language saved through
  `PUT /api/auth/me/language` (with the new access token) and keeps it; if the save fails the culture cookie keeps the
  choice for this browser. A culture cookie without the marker (left by a previous user) is still deleted at login.
- Selector details: its return URL is the page the user sees (on a re-executed not-found page the original path and
  query, never `/not-found`); when a signed-in user's save fails, `POST /language` returns to the page with
  `languageSaveFailed=1` and the selector shows a short localized notice. Dates on Home use the culture's short date and
  time (`g`).
- Adding a language: (1) add `SharedResource.<lang>.resx` to `SPC.Web/Resources` with every key of
  `SharedResource.resx` (including its own `Language_<tag>` name and the `Language_<tag>` entry in every other resx);
  (2) add the tag to `SupportedLanguages.All` (`SPC.Shared/Security/SupportedLanguages.cs`). Selectors, `Accept-Language`
  matching by language prefix and request localization need no other change; `SharedResourceConsistencyTests` checks
  every language of `SupportedLanguages.All`.

### Authorization in the Web

- Fallback policy: authenticated user for every page and endpoint. Anonymous: login pages, access denied, error page,
  static assets.
- `must_change_password` → every protected route redirects to `/account/change-password` (logout still works).
- Policies `ReadAccess`, `WriteAccess` (Ventas, Admin), `AdminOnly` (Admin) mirror the API. Create/edit pages require
  `WriteAccess`; list/detail pages hide write actions (Nuevo…, Editar, Eliminar, Anular, Imputar, Revertir, Crear
  remito, Registrar pago) with `<AuthorizeView Policy="WriteAccess">`; the sidebar hides "Nuevo…" children for
  Consulta (`UserCapabilities`, `SidebarMenu.SalesBranchesFor`) and shows "Usuarios" only to Admin. The API remains the
  real enforcement.

### Web login rate limit

Fixed window per client IP on `POST /login`, `/login/2fa` and `/login/recovery`; over the limit → 429 page
"Demasiados intentos".

| Key (`Security:RateLimit`, Web) | Default |
|-----|---------|
| `LoginPermitLimit` | 10 |
| `LoginWindowSeconds` | 60 |

### Configuration (Web)

| Key | Default |
|-----|---------|
| `ApiSettings:BaseUrl` | `http://localhost:5233` |
| `Security:Session:IdleHours` | 8 |
| `Security:Session:AbsoluteDays` | 7 |
| `Security:Session:RememberedDeviceDays` | 30 |

Tests: `SpcWebFrontendFactory` hosts the Web with every API call answered by `StubApiHandler`
(`WebSessionTests`); unit tests cover the token store, refresh handler, return URL validator and capabilities
(`SPC.Tests/Unit/WebSecurity`).

## Accepted risks

Reviewed during the T8 security verification (2026-12-23); revisit when the deployment changes.

- **Access tokens outlive revocation for up to 15 minutes.** Logout, disabling a user or changing a role
  revokes refresh tokens immediately, but an already issued access token stays valid until it expires.
- **Web roles are read at login.** The Web keeps the user's roles in its cookie, so after an administrator
  changes a role the UI may still show the previous actions until the user signs in again. The API checks
  the current token's roles and returns 403 for writes the new role does not allow.
- **Web forwarded headers have no null-peer guard.** The API ignores forwarded headers when the peer IP is
  unknown; the Web does not. Kestrel over TCP always has a peer IP, so this is not reachable in the current
  hosting. Add the same guard before hosting the Web behind a transport without a peer address.
- **Last-administrator check is not concurrency-safe.** Two administrators demoting each other at the same
  moment could leave no administrator. The bootstrap only runs on an empty user set, so recovery needs a DBA
  to restore the Admin role directly in the `auth` schema.
