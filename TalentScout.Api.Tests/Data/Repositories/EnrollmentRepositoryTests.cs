using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Data.Repositories;

public sealed class EnrollmentRepositoryTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Incoming_reply_is_ready_for_analysis_despite_outreach_delay_and_blocks_new_messages()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);
        await AdvanceAsync(app, enrollment);
        await ReplyAsync(client, enrollment);

        // Act
        var (replies, messages) = await InScopeAsync(
            app,
            async services =>
            {
                var repository = services.GetRequiredService<IEnrollmentRepository>();
                await repository.ScheduleNextAttemptAsync(enrollment, DateTimeOffset.UtcNow.AddHours(6), CancellationToken.None);

                return (await repository.GetPendingReplyIdsAsync(10000, CancellationToken.None), await repository.GetPendingMessageIdsAsync(10000, CancellationToken.None));
            });

        // Assert
        Assert.Contains(enrollment, replies);
        Assert.DoesNotContain(enrollment, messages);
    }

    [Fact]
    public async Task Found_enrollment_is_pending_for_screening_only()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);

        // Act
        var (profiles, messages) = await PendingAsync(app);

        // Assert
        Assert.Contains(enrollment, profiles);
        Assert.DoesNotContain(enrollment, messages);
    }

    [Fact]
    public async Task Screened_enrollment_is_pending_for_sending_only()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (_, enrollment) = await SetupAsync(client);
        await ScreenProfileAsync(client, enrollment);

        // Act
        var (profiles, messages) = await PendingAsync(app);

        // Assert
        Assert.DoesNotContain(enrollment, profiles);
        Assert.Contains(enrollment, messages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinkedIn_status_is_computed_and_sorted_before_pagination(bool descending)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);
        await InDatabaseAsync(
            app,
            async db =>
            {
                var rows = await db.Enrollments.Include(x => x.Candidate).Where(x => x.CampaignId == campaign).OrderBy(x => x.Candidate.Name).ToListAsync();
                var states = new[]
                {
                    LinkedInConnectionState.Unknown, LinkedInConnectionState.Unknown, LinkedInConnectionState.Pending, LinkedInConnectionState.Connected,
                    LinkedInConnectionState.Connected, LinkedInConnectionState.Withdrawn, LinkedInConnectionState.Declined, LinkedInConnectionState.Inactive, LinkedInConnectionState.ActionRequired
                };
                for (var i = 1; i < states.Length; i++)
                {
                    rows[i].HasSentInitialMessage = i == 4;
                    db.LinkedInConversations.Add(
                        new LinkedInConversation
                        {
                            EnrollmentId = rows[i].Id, AccountId = TestConstants.LinkedInAccountId, RecipientId = rows[i].Candidate.ExternalId,
                            ConnectionState = states[i], ConnectionRequestDelivery = i == 1 ? DeliveryStatus.Sending : i is 5 or 6 or 8 ? DeliveryStatus.Unknown : DeliveryStatus.Sent
                        });
                }

                await db.SaveChangesAsync();
            });

        // Act
        var pages = await GetPagesAsync(client, $"/api/campaigns/{campaign}/candidates/page?sortBy=LinkedInStatus&descending={descending}&pageSize=3&page=", 4);

        // Assert
        var rows = pages.SelectMany(Items).ToList();
        var statuses = rows.Select(row => row["linkedInStatus"]!.ToString()).ToList();
        var order = new[] { "NotStarted", "Sending", "Pending", "Connected", "Conversation", "Withdrawn", "Declined", "Inactive", "Failed" };
        var ranks = statuses.Select(x => Array.IndexOf(order, x)).ToArray();
        Assert.All(pages, page => Assert.Equal(10, page["total"]!.GetValue<int>()));
        Assert.Equal(descending ? ranks.OrderDescending() : ranks.Order(), ranks);
        Assert.Equal(10, rows.Select(row => row["id"]!.ToString()).Distinct().Count());
        Assert.All(order, state => Assert.Contains(state, statuses));
    }

    [Fact]
    public async Task Candidate_reads_expose_failure_and_next_attempt_without_changing_the_schedule()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client, false);
        var failedAt = new DateTimeOffset(2026, 11, 26, 20, 13, 17, TimeSpan.Zero);
        var nextAt = failedAt.AddHours(6);
        await InDatabaseAsync(
            app,
            async db =>
            {
                (await db.Enrollments.FindAsync(enrollment))!.NextContactAt = nextAt;
                db.AuditEvents.Add(new AuditEvent { CampaignId = campaign, EnrollmentId = enrollment, Action = "ProcessingFailed", Details = "ApiException", OccurredAt = failedAt });
                await db.SaveChangesAsync();
            });

        // Act
        var result = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page"));

        // Assert
        var row = Assert.Single(Items(result));
        Assert.Equal(failedAt, DateTimeOffset.Parse(row["lastFailedAttemptAt"]!.ToString()));
        Assert.Equal(nextAt, DateTimeOffset.Parse(row["nextContactAt"]!.ToString()));
        Assert.Equal(nextAt, await InDatabaseAsync(app, async db => (await db.Enrollments.FindAsync(enrollment))!.NextContactAt));
        Assert.Empty(app.LinkedIn.Sent);
        Assert.Empty(app.LinkedIn.Invitations);
    }

    [Fact]
    public async Task Name_sort_returns_the_requested_page()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);

        // Act
        var page = await JsonAsync(await client.GetAsync(NamePagePath(campaign, 2)));

        // Assert
        Assert.Equal(new[] { "N03", "N04", "N05" }, Names(page));
    }

    [Fact]
    public async Task Refetching_a_sorted_page_places_a_new_candidate_on_its_correct_page()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);
        await AddCandidateAsync(app, campaign, "N04a");

        // Act
        var secondPage = await JsonAsync(await client.GetAsync(NamePagePath(campaign, 2)));
        var firstPage = await JsonAsync(await client.GetAsync(NamePagePath(campaign, 1)));

        // Assert
        Assert.Equal(11, secondPage["total"]!.GetValue<int>());
        Assert.Equal(new[] { "N03", "N04", "N04a" }, Names(secondPage));
        Assert.DoesNotContain("N04a", Names(firstPage));
    }

    [Fact]
    public async Task Refetching_a_sorted_page_moves_a_renamed_candidate_off_the_page()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);
        var added = await AddCandidateAsync(app, campaign, "N04a");
        await InDatabaseAsync(
            app,
            async db =>
            {
                (await db.Candidates.FindAsync(added))!.Name = "Zzz";
                await db.SaveChangesAsync();
            });

        // Act
        var page = await JsonAsync(await client.GetAsync(NamePagePath(campaign, 2)));

        // Assert
        Assert.Equal(new[] { "N03", "N04", "N05" }, Names(page));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Score_sort_is_stable_across_pages_and_missing_scores_are_last(bool descending)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);
        await TieScoresAsync(app, campaign);

        // Act
        var pages = await GetPagesAsync(client, ScorePagePath(campaign, descending), 4);

        // Assert
        var rows = pages.SelectMany(Items).ToList();
        var ids = rows.Select(row => row["id"]!.ToString()).ToList();
        var scores = rows.Select(row => row["fitScore"]?.GetValue<decimal>()).ToList();
        var tiedIds = ids.Where((_, index) => scores[index] == 0.3m).ToArray();
        var scored = scores.Take(9).ToArray();
        Assert.Equal(10, ids.Distinct().Count());
        Assert.Null(scores.Last());
        Assert.Equal(2, tiedIds.Length);
        Assert.Equal(tiedIds.Order(StringComparer.Ordinal), tiedIds);
        Assert.Equal(descending ? scored.OrderDescending() : scored.Order(), scored);
    }

    [Fact]
    public async Task Page_beyond_the_last_is_clamped_to_the_last_page()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);

        // Act
        var page = await JsonAsync(await client.GetAsync(ScorePagePath(campaign, true) + "999"));

        // Assert
        Assert.Equal(4, page["page"]!.GetValue<int>());
        Assert.Single(Items(page));
    }

    [Fact]
    public async Task Filtering_and_total_are_applied_before_pagination()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);

        // Act
        var page = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page?status=Screened&needsDecision=true&search=n0&pageSize=2&sortBy=Name&descending=false"));

        // Assert
        Assert.Equal(5, page["total"]!.GetValue<int>());
        Assert.Equal(new[] { "N00", "N02" }, Names(page));
    }

    [Theory]
    [InlineData("Status", true)]
    [InlineData("Status", false)]
    [InlineData("FirstContact", true)]
    [InlineData("FirstContact", false)]
    public async Task Stage_and_contact_columns_sort_in_both_directions(string field, bool descending)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var campaign = await SeedCandidatePageAsync(app, client);
        await InDatabaseAsync(
            app,
            async db =>
            {
                var rows = await db.Enrollments.Where(x => x.CampaignId == campaign).OrderBy(x => x.Candidate.Name).ToListAsync();
                for (var i = 0; i < rows.Count; i++)
                {
                    rows[i].ApprovalStatus = (OutreachApprovalStatus)(i % 4);
                    rows[i].HasSentInitialMessage = i % 5 == 0;
                }

                await db.SaveChangesAsync();
            });

        // Act
        var page = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}/candidates/page?sortBy={field}&descending={descending}&pageSize=100"));

        // Assert
        var ranks = Items(page).Select(row => field == "Status" ? (int)Enum.Parse<CandidateStatus>(row["status"]!.ToString()) : FirstContactRank(row)).ToArray();
        Assert.Equal(descending ? ranks.OrderDescending() : ranks.Order(), ranks);
    }

    [Fact]
    public async Task Enrollments_of_a_disabled_owner_are_not_scheduled()
    {
        // Arrange
        await using var app = CreateApi();
        var (user, client) = await SignInConnectedAsync(app);
        var (_, enrollment) = await SetupAsync(client);

        // Act
        await app.UpdateUserAsync(user.Id, x => x.DisabledAt = DateTimeOffset.UtcNow);

        // Assert
        Assert.False(await IsScheduledAsync(app, enrollment));
    }

    private static async Task<Guid> SeedCandidatePageAsync(TestApi app, HttpClient client)
    {
        var (campaign, enrollment) = await SetupAsync(client, false);
        await InDatabaseAsync(
            app,
            async db =>
            {
                var first = await db.Enrollments.Include(x => x.Candidate).SingleAsync(x => x.Id == enrollment);
                first.Candidate.Name = "N00";
                first.FitScore = 0;
                first.Status = CandidateStatus.Screened;
                for (var i = 1; i < 10; i++)
                {
                    var candidate = NewCandidate($"N{i:00}");
                    db.Candidates.Add(candidate);
                    db.Enrollments.Add(
                        new Enrollment
                        {
                            CampaignId = campaign, Candidate = candidate, CandidateId = candidate.Id,
                            FitScore = i == 9 ? null : i / 10m, Status = i == 9 ? CandidateStatus.Found : i % 2 == 0 ? CandidateStatus.Screened : CandidateStatus.Rejected
                        });
                }

                await db.SaveChangesAsync();
            });

        return campaign;
    }

    private static async Task<Guid> AddCandidateAsync(TestApi app, Guid campaign, string name)
    {
        var candidate = NewCandidate(name);
        await InDatabaseAsync(
            app,
            async db =>
            {
                db.Candidates.Add(candidate);
                db.Enrollments.Add(new Enrollment { CampaignId = campaign, CandidateId = candidate.Id });
                await db.SaveChangesAsync();
            });

        return candidate.Id;
    }

    private static Task TieScoresAsync(TestApi app, Guid campaign)
    {
        return InDatabaseAsync(
            app,
            db => db.Enrollments
                .Where(x => x.CampaignId == campaign && x.Candidate.Name == "N02")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.FitScore, 0.3m)));
    }

    private static Candidate NewCandidate(string name)
    {
        return new Candidate { Name = name, ExternalId = Guid.NewGuid().ToString(), ProfileUrl = $"https://www.linkedin.com/in/{Guid.NewGuid()}" };
    }

    private static async Task<List<JsonNode>> GetPagesAsync(HttpClient client, string pathWithPageParameter, int count)
    {
        var pages = new List<JsonNode>();
        for (var page = 1; page <= count; page++)
            pages.Add(await JsonAsync(await client.GetAsync(pathWithPageParameter + page)));

        return pages;
    }

    private static string NamePagePath(Guid campaign, int page)
    {
        return $"/api/campaigns/{campaign}/candidates/page?sortBy=Name&descending=false&page={page}&pageSize=3";
    }

    private static string ScorePagePath(Guid campaign, bool descending)
    {
        return $"/api/campaigns/{campaign}/candidates/page?sortBy=FitScore&descending={descending}&pageSize=3&page=";
    }

    private static IEnumerable<JsonNode> Items(JsonNode page)
    {
        return page["items"]!.AsArray().Select(row => row!);
    }

    private static string[] Names(JsonNode page)
    {
        return Items(page).Select(row => row["name"]!.ToString()).ToArray();
    }

    private static int FirstContactRank(JsonNode row)
    {
        if (row["hasSentInitialMessage"]!.GetValue<bool>())
            return 3;

        return row["approvalStatus"]!.ToString() switch
        {
            "Pending" => 0, "Automatic" => 1, "Approved" => 2, _ => 4
        };
    }

    private static Task<(List<Guid> Profiles, List<Guid> Messages)> PendingAsync(TestApi app)
    {
        return InScopeAsync(
            app,
            async services =>
            {
                var repository = services.GetRequiredService<IEnrollmentRepository>();

                return (await repository.GetPendingProfileIdsAsync(10000, CancellationToken.None), await repository.GetPendingMessageIdsAsync(10000, CancellationToken.None));
            });
    }
}