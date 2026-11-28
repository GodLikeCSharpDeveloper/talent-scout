using TalentScout.Data.Entities;

namespace TalentScout.Data.ReadModels;

public sealed record IntegrationConnectionRecord(IntegrationConnection Connection, LinkedInAccountRestriction? Restriction);
