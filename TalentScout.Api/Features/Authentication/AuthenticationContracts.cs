namespace TalentScout.Api.Features.Authentication;

public sealed record SignInRequest(string ReturnUrl, string ProofChallenge);

public sealed record ExchangeSignInRequest(string Code, string Verifier);

public sealed record AccountResponse(Guid Id, string Name, string? Email, bool LinkedInConnected, bool LinkedInConnectionRequired, bool IsAdmin = false);

public sealed record SignInStart(string Url, string FlowState);

public sealed record SignInSession(string SessionToken, DateTimeOffset ExpiresAt, SignedInUser User, bool LinkedInConnected, bool LinkedInConnectionRequired);