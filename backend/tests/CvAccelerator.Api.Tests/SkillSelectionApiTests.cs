using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Api.Tests;

/// <summary>A job with the vacancy skill choice: extract-keywords → (choice) → adapt → compress → review → PDF.</summary>
public sealed class SkillSelectionApiTests
{
    private const string KeywordsJson =
        """{"role":"Dev","required_skills":["Terraform","Kubernetes"],"preferred_skills":["Kafka"],"keywords":[]}""";

    /// <summary>The agent writes the unselected "Kubernetes" in a highlight and in skills, and misses "Terraform".</summary>
    private static readonly CvDocument AdaptedWithKubernetes = new()
    {
        Basics = new CvBasics { Name = "Jane", Summary = "Backend developer" },
        Work = [new CvWork { Name = "Acme", Position = "Dev", Highlights = ["Ran Kubernetes clusters", "Built APIs with Kafka"] }],
        Skills = [new CvSkill { Name = "Cloud", Keywords = ["AWS", "Kubernetes"] }],
    };

    [Fact]
    public async Task Job_without_the_field_runs_without_a_choice()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: null);
        var job = await WaitForAsync(client, id, "AwaitingReview");

        var request = await factory.Services.GetRequiredService<IJobStore>().GetRequestAsync(ParseId(id));
        Assert.False(request!.SelectSkills);
        Assert.Equal(["extract-keywords", "adapt"], job["steps"]!.AsArray().Take(2).Select(s => (string?)s!["name"]));
        Assert.Null(job["skillSelection"]);
        Assert.Null(job["skillViolations"]);
        Assert.Contains("## ATS keywords to cover", AdaptPrompt(factory));
    }

    [Fact]
    public async Task Confirmed_choice_resumes_with_adaptation_and_the_user_can_remove_a_violation()
    {
        using var factory = new ApiFactory { FakePdf = true };
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: true);
        var awaiting = await WaitForAsync(client, id, "AwaitingSkills");

        Assert.Equal(["Terraform", "Kubernetes"], Strings(awaiting["jobKeywords"]!["requiredSkills"]));
        Assert.Equal(["Kafka"], Strings(awaiting["jobKeywords"]!["preferredSkills"]));
        Assert.DoesNotContain("adapted-cv.json", factory.Llm.Calls);

        var confirmed = await client.PostAsJsonAsync($"/api/jobs/{id}/skills", new { selected = new[] { "terraform", "Kafka" } });
        Assert.Equal(HttpStatusCode.Accepted, confirmed.StatusCode);

        var review = await WaitForAsync(client, id, "AwaitingReview");
        Assert.Equal(["Kubernetes"], Strings(review["skillSelection"]!["unselected"]));
        Assert.False((bool)review["skillSelection"]!["unselectedAllowed"]!);
        var extract = review["steps"]!.AsArray().Single(s => (string?)s!["name"] == "extract-keywords")!;
        Assert.Equal("Succeeded", (string?)extract["status"]);
        Assert.Matches("\"forbidden\":\\s*\\[\\s*\"Kubernetes\"\\s*\\]", AdaptPrompt(factory));

        // The skills section is fixed by the check, the highlight is only reported.
        var violation = Assert.Single(review["skillViolations"]!.AsArray())!;
        Assert.Equal("Kubernetes", (string?)violation["term"]);
        Assert.Equal("work[0].highlights[0]", (string?)violation["path"]);
        var proposed = CvJson.Parse((string)(await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}/review"))!["proposedCv"]!);
        Assert.Equal(["AWS", "Terraform"], proposed.Skills![0].Keywords);

        // "Снятый навык не снижает скор": Kubernetes is not among the missing terms.
        Assert.DoesNotContain("Kubernetes", Strings(review["atsScore"]!["missingKeywords"]));

        var edited = proposed with { Work = [proposed.Work![0] with { Highlights = ["Ran container clusters", "Built APIs with Kafka"] }] };
        var approved = await client.PostAsJsonAsync($"/api/jobs/{id}/approve", new { cv = CvJson.Serialize(edited) });
        Assert.Equal(HttpStatusCode.Accepted, approved.StatusCode);

        var done = await WaitForAsync(client, id, "Succeeded");
        Assert.Empty(done["skillViolations"]!.AsArray());
        Assert.NotNull(done["pdfUrl"]);
    }

    [Fact]
    public async Task Job_without_review_ends_with_the_pdf_and_the_violation()
    {
        using var factory = new ApiFactory { FakePdf = true };
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: false, selectSkills: true);
        await WaitForAsync(client, id, "AwaitingSkills");
        (await client.PostAsJsonAsync($"/api/jobs/{id}/skills", new { selected = new[] { "Terraform" } })).EnsureSuccessStatusCode();

        var done = await WaitForAsync(client, id, "Succeeded");
        Assert.NotNull(done["pdfUrl"]);
        var terms = done["skillViolations"]!.AsArray().Select(v => (string?)v!["term"]).Distinct().ToList();
        Assert.Equal(["Kubernetes", "Kafka"], terms);
    }

    [Fact]
    public async Task Excluded_skill_is_forbidden_even_when_skill_invention_is_on()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: true, inventSkills: true);
        await WaitForAsync(client, id, "AwaitingSkills");
        var confirmed = await client.PostAsJsonAsync(
            $"/api/jobs/{id}/skills", new { selected = new[] { "Terraform" }, excluded = new[] { "kubernetes" } });
        Assert.Equal(HttpStatusCode.Accepted, confirmed.StatusCode);

        var review = await WaitForAsync(client, id, "AwaitingReview");
        var selection = review["skillSelection"]!;
        Assert.True((bool)selection["unselectedAllowed"]!);
        Assert.Equal(["Kubernetes"], Strings(selection["excluded"]));
        Assert.Equal(["Kafka"], Strings(selection["unselected"]));
        var prompt = AdaptPrompt(factory);
        Assert.Matches(@"""secondary"":\s*\[\s*""Kafka""\s*\]", prompt);
        Assert.Matches(@"""forbidden"":\s*\[\s*""Kubernetes""\s*\]", prompt);

        var violation = Assert.Single(review["skillViolations"]!.AsArray())!;
        Assert.Equal("work[0].highlights[0]", (string?)violation["path"]);
        var extract = review["steps"]!.AsArray().Single(s => (string?)s!["name"] == "extract-keywords")!;
        Assert.Equal("Выбрано навыков: 1 из 3, исключено: 1", (string?)extract["message"]);
    }

    [Fact]
    public async Task Skill_both_selected_and_excluded_is_rejected()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = KeywordsJson;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: true);
        await WaitForAsync(client, id, "AwaitingSkills");

        var both = await client.PostAsJsonAsync($"/api/jobs/{id}/skills", new { selected = new[] { "Terraform" }, excluded = new[] { "terraform" } });
        var unknown = await client.PostAsJsonAsync($"/api/jobs/{id}/skills", new { selected = new[] { "Terraform" }, excluded = new[] { "Rust" } });

        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal("AwaitingSkills", (string?)(await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!["status"]);
    }

    [Fact]
    public async Task Choice_for_a_job_not_awaiting_it_is_a_conflict()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = KeywordsJson;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: false);
        await WaitForAsync(client, id, "AwaitingReview");

        var response = await client.PostAsJsonAsync($"/api/jobs/{id}/skills", new { selected = new[] { "Terraform" } });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var after = (await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!;
        Assert.Equal("AwaitingReview", (string?)after["status"]);
        Assert.Null(after["skillSelection"]);
    }

    [Fact]
    public async Task Skill_that_was_not_extracted_is_rejected()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = KeywordsJson;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: true);
        await WaitForAsync(client, id, "AwaitingSkills");

        var response = await client.PostAsJsonAsync($"/api/jobs/{id}/skills", new { selected = new[] { "Terraform", "Rust" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("AwaitingSkills", (string?)(await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!["status"]);
    }

    [Fact]
    public async Task Job_awaiting_the_choice_can_be_cancelled()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = KeywordsJson;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: true);
        await WaitForAsync(client, id, "AwaitingSkills");

        var response = await client.PostAsync($"/api/jobs/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Cancelled", (string?)(await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!["status"]);
    }

    [Fact]
    public async Task Abandoned_choice_expires()
    {
        var time = new ManualTime(DateTimeOffset.Parse("2026-12-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var store = new InMemoryJobStore(Options.Create(new JobsOptions { Ttl = TimeSpan.FromHours(2) }), time);
        var request = new AdaptationRequest("vacancy", new CvDocument(), "fake", null, "m", SelectSkills: true);
        var snapshot = JobSnapshot.CreateQueued(JobId.New(), request, ["extract-keywords"], time.GetUtcNow()) with
        {
            Status = JobStatus.AwaitingSkills,
            PausedAt = time.GetUtcNow(),
        };
        await store.CreateAsync(snapshot, request);

        time.Now += TimeSpan.FromHours(1);
        Assert.NotNull(await store.GetAsync(snapshot.Id));

        time.Now += TimeSpan.FromHours(1.5);
        Assert.Null(await store.GetAsync(snapshot.Id));
    }

    [Fact]
    public async Task Finished_job_without_a_choice_keeps_the_extracted_skills()
    {
        using var factory = new ApiFactory { FakePdf = true };
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: false, selectSkills: false);
        var done = await WaitForAsync(client, id, "Succeeded");

        Assert.Equal(["Terraform", "Kubernetes"], Strings(done["jobKeywords"]!["requiredSkills"]));
        Assert.Null(done["skillSelection"]);
    }

    [Fact]
    public async Task Regeneration_with_a_preset_choice_skips_the_extraction_and_the_pause()
    {
        using var factory = new ApiFactory { FakePdf = true };
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var created = await client.PostAsJsonAsync("/api/jobs", PresetBody(
            selected: ["terraform"], excluded: ["Kafka"]));
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var id = (string)(await created.Content.ReadFromJsonAsync<JsonObject>())!["jobId"]!;

        var review = await WaitForAsync(client, id, "AwaitingReview");
        Assert.DoesNotContain("job-keywords.json", factory.Llm.Calls);
        var selection = review["skillSelection"]!;
        Assert.Equal(["Terraform"], Strings(selection["selected"]));
        Assert.Equal(["Kubernetes"], Strings(selection["unselected"]));
        Assert.Equal(["Kafka"], Strings(selection["excluded"]));
        Assert.Equal(["Terraform", "Kubernetes"], Strings(review["jobKeywords"]!["requiredSkills"]));
        var extract = review["steps"]!.AsArray().Single(s => (string?)s!["name"] == "extract-keywords")!;
        Assert.Equal("Succeeded", (string?)extract["status"]);
        Assert.StartsWith("Навыки и выбор взяты из предыдущего запуска", (string?)extract["message"]);
        Assert.Matches(@"""forbidden"":\s*\[[^\]]*""Kafka""", AdaptPrompt(factory));
    }

    [Fact]
    public async Task Job_awaiting_the_choice_shows_the_checked_in_cv_marks()
    {
        using var factory = new ApiFactory();
        factory.Llm.KeywordsJson = """
            {"role":"Dev","required_skills":["Terraform","Kubernetes"],"preferred_skills":["Kafka"],"keywords":[],
             "in_cv":[{"term":"terraform","evidence":"Terraform"},{"term":"Kubernetes","evidence":"k8s"},
                      {"term":"Kafka","evidence":"Kafka"},{"term":"Go","evidence":"k8s"}]}
            """;
        var client = factory.CreateClient();

        var id = await CreateAsync(client, review: true, selectSkills: true, summary: "Ran Terraform and k8s");
        var job = await WaitForAsync(client, id, "AwaitingSkills");

        var inCv = job["jobKeywords"]!["inCv"]!.AsArray();
        Assert.Equal(["Terraform", "Kubernetes"], inCv.Select(m => (string?)m!["term"]));
        Assert.Equal(["Terraform", "k8s"], inCv.Select(m => (string?)m!["evidence"]));
        var extractPrompt = factory.Llm.Requests.Single(r => r.OutputFileName == "job-keywords.json");
        Assert.Contains(extractPrompt.Attachments, a => a.FileName == "base-cv.json");
    }

    [Fact]
    public async Task Regeneration_carries_the_in_cv_marks_over()
    {
        using var factory = new ApiFactory { FakePdf = true };
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();
        object[] inCv =
        [
            new { term = "kubernetes", evidence = "k8s" },
            new { term = "Go", evidence = "Golang" },
            new { term = "Kafka", evidence = "bad `evidence`" },
        ];

        var created = await client.PostAsJsonAsync("/api/jobs", PresetBody(selected: ["Kubernetes"], excluded: [], inCv));
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var id = (string)(await created.Content.ReadFromJsonAsync<JsonObject>())!["jobId"]!;

        var review = await WaitForAsync(client, id, "AwaitingReview");
        Assert.DoesNotContain("job-keywords.json", factory.Llm.Calls);
        var marks = review["jobKeywords"]!["inCv"]!.AsArray();
        var mark = Assert.Single(marks);
        Assert.Equal("Kubernetes", (string?)mark!["term"]);
        Assert.Equal("k8s", (string?)mark["evidence"]);
    }

    [Fact]
    public async Task Regeneration_without_in_cv_has_no_marks()
    {
        using var factory = new ApiFactory { FakePdf = true };
        factory.Llm.KeywordsJson = KeywordsJson;
        factory.Llm.AdaptedCv = AdaptedWithKubernetes;
        var client = factory.CreateClient();

        var created = await client.PostAsJsonAsync("/api/jobs", PresetBody(selected: ["Terraform"], excluded: []));
        var id = (string)(await created.Content.ReadFromJsonAsync<JsonObject>())!["jobId"]!;

        var review = await WaitForAsync(client, id, "AwaitingReview");
        Assert.Empty(review["jobKeywords"]!["inCv"]!.AsArray());
    }

    [Fact]
    public async Task Preset_choice_with_an_unknown_skill_is_rejected()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();

        var created = await client.PostAsJsonAsync("/api/jobs", PresetBody(selected: ["Go"], excluded: []));

        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
    }

    private static object PresetBody(string[] selected, string[] excluded, object[]? inCv = null) => new
    {
        vacancyText = "We need Terraform",
        baseCv = new { basics = new { name = "Jane" } },
        providerId = ApiFactory.ProviderId,
        modelId = ApiFactory.ModelId,
        review = true,
        onePage = false,
        selectSkills = true,
        skills = new
        {
            keywords = new
            {
                role = "Dev",
                requiredSkills = new[] { "Terraform", "Kubernetes" },
                preferredSkills = new[] { "Kafka" },
                keywords = Array.Empty<string>(),
                inCv,
            },
            selected,
            excluded,
        },
    };

    private static async Task<string> CreateAsync(
        HttpClient client, bool review, bool? selectSkills, bool inventSkills = false, string? summary = null)
    {
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            vacancyText = "We need Terraform",
            baseCv = new { basics = new { name = "Jane", summary } },
            providerId = ApiFactory.ProviderId,
            modelId = ApiFactory.ModelId,
            review,
            onePage = false,
            selectSkills,
            invention = new { skills = inventSkills },
        });
        created.EnsureSuccessStatusCode();
        return (string)(await created.Content.ReadFromJsonAsync<JsonObject>())!["jobId"]!;
    }

    private static async Task<JsonObject> WaitForAsync(HttpClient client, string id, string expected)
    {
        for (var i = 0; i < 200; i++)
        {
            var job = (await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!;
            var status = (string?)job["status"];
            if (status == expected)
                return job;
            Assert.True(status is "Queued" or "Running" or "AwaitingSkills" or "AwaitingReview", $"Job ended as {status}: {job["error"]}");
            await Task.Delay(50);
        }

        throw new TimeoutException($"The job did not reach {expected}.");
    }

    private static JobId ParseId(string id) => JobId.TryParse(id, out var jobId) ? jobId : throw new FormatException(id);

    private static string AdaptPrompt(ApiFactory factory) =>
        factory.Llm.Requests.Last(r => r.OutputFileName == "adapted-cv.json").Prompt;

    private static List<string?> Strings(JsonNode? array) => [.. array!.AsArray().Select(n => (string?)n)];

    private sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
