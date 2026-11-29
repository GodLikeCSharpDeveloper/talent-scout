# Authentication and request identity

`TalentScout.Api/Application/Abstractions/ICurrentUser.cs` is the application contract for the authenticated request user. Its scoped implementation, `HttpCurrentUser`, reads the validated ASP.NET Core principal. It is not part of `TalentScout.Data` and repositories do not depend on it.

`SessionAuthenticationHandler` reads the TalentScout bearer credential and delegates session validation to `SessionService`. The repository loads stored session data; the application checks expiry and revocation. Successful authentication produces claims used by `ICurrentUser`.

`UseAuthentication` runs before `UseAuthorization`. API controllers declare `[Authorize]`; sign-in endpoints and OAuth callbacks explicitly declare `[AllowAnonymous]`. A fallback authorization policy protects endpoints that lack explicit access metadata.

The Session policy allows signed-in users to inspect their account and connect LinkedIn. The default policy additionally requires a LinkedIn connection. The ConnectAccount policy allows the initial LinkedIn connection while keeping other integrations behind the connection requirement. Unipile webhooks use a separate authentication scheme and a shared-secret policy. Calendly webhook signatures are checked against the received body before processing.

Application services use `ICurrentUser.Id` to assign ownership and pass it explicitly to repository methods. Campaign pagination requires an owner ID. Shared worker operations accept an optional `ownerId`; user-facing handlers always supply the authenticated owner's ID, while dedicated queue queries deliberately operate across owners. OAuth callbacks use the owner stored in their verified one-use login record. Calendly operations also carry the campaign or login owner's ID when selecting the account.

Persistence contains no current-user service, request scope, system-access switch or global EF query filters. Ownership restrictions are ordinary `Where` conditions inside the requested repository operation. Background work uses specific queue methods and record identifiers; it does not enable a global bypass. API account lists return only the signed-in user's connected accounts.

TalentScout session tokens are opaque, revocable server sessions. LinkedIn's ID token is separately verified with Microsoft IdentityModel during sign-in. Session authentication does not require introducing JWT bearer tokens or another signing-key configuration.
