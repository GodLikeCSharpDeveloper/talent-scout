using TalentScout.Api.Integrations.LinkedIn.Models;

namespace TalentScout.Api.Tests.Infrastructure.Fakes;

public sealed record TestProfileSearchPage(IReadOnlyList<CandidateProfile> Profiles, string? NextCursor);