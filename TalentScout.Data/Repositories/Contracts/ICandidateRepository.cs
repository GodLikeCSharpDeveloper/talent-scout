using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface ICandidateRepository
{
    Task<Candidate?> FindAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<Candidate?> FindByExternalIdAsync(string externalId, CancellationToken ct, Guid? ownerId = null);
    Task<Candidate?> FindByIdentityAsync(string externalId, string profileUrl, CancellationToken ct, Guid? ownerId = null);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct, Guid? ownerId = null);
    Task<List<Candidate>> GetPageAsync(int skip, int take, CancellationToken ct, Guid? ownerId = null);
    void Add(Candidate candidate);
}