using TalentScout.Data.Entities;

namespace TalentScout.Data.Repositories;

public interface IInterviewRepository
{
    Task<Interview?> FindBookingAsync(string provider, string externalId, CancellationToken ct, Guid? ownerId = null);
    Task<Interview?> FindForEnrollmentAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null);
    Task<bool> ExistsForEnrollmentAsync(Guid enrollmentId, CancellationToken ct, Guid? ownerId = null);
    Task<List<Interview>> GetPageAsync(Guid? campaignId, int skip, int take, CancellationToken ct, Guid? ownerId = null);
    void Add(Interview interview);
}