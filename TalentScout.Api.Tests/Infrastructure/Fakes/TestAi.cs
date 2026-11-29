using TalentScout.Api.Integrations.Ai.Abstractions;
using TalentScout.Api.Integrations.Ai.Models;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;

namespace TalentScout.Api.Tests.Infrastructure.Fakes;

public sealed class TestAi : IRecruitmentAi
{
    public int AssessmentCalls { get; private set; }
    public int ConnectionNoteCalls { get; private set; }
    public string ConnectionNote { get; set; } = "Hi, I have a developer role that may interest you. Let's connect?";
    public Interest Interest { get; set; } = Interest.Interested;
    public Vacancy? LastVacancy { get; private set; }
    public decimal Confidence { get; set; } = 0.99m;
    public bool MeetsRequirements { get; set; } = true;

    public Task<ProfileAssessment> AssessProfileAsync(Vacancy vacancy, CandidateProfile profile, CancellationToken ct)
    {
        AssessmentCalls++;
        LastVacancy = vacancy;

        return Task.FromResult(new ProfileAssessment(MeetsRequirements, 0.95m, "Relevant experience."));
    }

    public Task<string> WriteIntroductionAsync(Vacancy vacancy, CandidateProfile profile, CancellationToken ct)
    {
        LastVacancy = vacancy;

        return Task.FromResult($"Hello {profile.Name}, are you interested in {vacancy.Title}?");
    }

    public Task<string> WriteConnectionNoteAsync(Vacancy vacancy, CandidateProfile profile, CancellationToken ct)
    {
        LastVacancy = vacancy;
        ConnectionNoteCalls++;

        return Task.FromResult(ConnectionNote);
    }

    public Task<ReplyAssessment> ClassifyReplyAsync(Vacancy vacancy, IReadOnlyList<ConversationEntry> history, CancellationToken ct)
    {
        LastVacancy = vacancy;

        return Task.FromResult(new ReplyAssessment(Interest, Confidence, "Test assessment."));
    }
}