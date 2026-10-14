using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace CvAccelerator.Api.Tests;

public sealed class CreateJobValidationTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new(new FakeLlmClient(_ => TestData.BaseCvJson), ApiFactory.LlmFree);
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestData.Ct;

    public ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task BaseCvAsBrokenJsonString_Returns400WithPosition()
    {
        var problem = await PostExpecting400(TestData.Body(baseCv: "{\"basics\": {\"name\": }"));

        problem.Detail.ShouldStartWith("baseCv: ");
        problem.Detail.ShouldContain("BytePositionInLine");
    }

    [Fact]
    public async Task BaseCvAsValidJsonString_IsAccepted()
    {
        var response = await _client.PostAsJsonAsync("/api/jobs", TestData.Body(baseCv: TestData.BaseCvJson), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task BaseCvWithWrongFieldType_Returns400WithPath()
    {
        var body = TestData.Body();
        body["baseCv"] = System.Text.Json.Nodes.JsonNode.Parse("""{ "work": "not an array" }""");

        var problem = await PostExpecting400(body);

        problem.Detail.ShouldStartWith("baseCv: ");
        problem.Detail.ShouldContain("$.work");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("[]")]
    public async Task BaseCvMissingOrOfWrongType_Returns400(string baseCv)
    {
        var body = TestData.Body();
        body["baseCv"] = System.Text.Json.Nodes.JsonNode.Parse(baseCv);

        var problem = await PostExpecting400(body);

        problem.Detail.ShouldStartWith("baseCv: ");
    }

    [Fact]
    public async Task BaseCvAbsent_Returns400()
    {
        var body = TestData.Body();
        body.Remove("baseCv");

        (await PostExpecting400(body)).Detail.ShouldStartWith("baseCv: ");
    }

    [Fact]
    public async Task UnknownAgent_Returns400()
    {
        var problem = await PostExpecting400(TestData.Body(agent: "codex"));

        problem.Detail.ShouldBe("Неизвестный агент 'codex'");
    }

    [Fact]
    public async Task UnknownModel_Returns400()
    {
        var problem = await PostExpecting400(TestData.Body(model: "gpt-5"));

        problem.Detail.ShouldBe("Модель 'gpt-5' недоступна для агента 'claude-code'");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\t ")]
    public async Task EmptyVacancy_IsAccepted(string vacancy)
    {
        var response = await _client.PostAsJsonAsync("/api/jobs", TestData.Body(vacancy: vacancy), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task TooLongVacancyUrl_Returns400()
    {
        var problem = await PostExpecting400(TestData.Body(url: new string('a', 1001)));

        problem.Detail.ShouldStartWith("vacancyUrl: ");
    }

    [Fact]
    public async Task TooLongCompanyName_Returns400()
    {
        var problem = await PostExpecting400(TestData.Body(company: new string('a', 201)));

        problem.Detail.ShouldStartWith("companyName: ");
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("", "  ", null, null)]
    [InlineData(" Contoso ", " https://contoso.example/jobs/1 ", "Contoso", "https://contoso.example/jobs/1")]
    [InlineData("Contoso", " hr@contoso.example ", "Contoso", "hr@contoso.example")]
    [InlineData("Contoso", "по рекомендации", "Contoso", "по рекомендации")]
    public async Task CompanyAndUrl_AreOptionalAndTrimmed(string? company, string? url, string? expectedCompany, string? expectedUrl)
    {
        var id = await _client.CreateJobAsync(TestData.Body(company: company, url: url));

        var job = await _client.GetJobAsync(id);
        job.CompanyName.ShouldBe(expectedCompany);
        job.VacancyUrl.ShouldBe(expectedUrl);
        job.ApplicationId.ShouldBeNull();
    }

    [Fact]
    public async Task MalformedBody_Returns400WithParserMessage()
    {
        var response = await _client.PostAsync(
            "/api/jobs", new StringContent("{\"vacancyText\": ", Encoding.UTF8, "application/json"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.ReadProblemAsync();
        problem.Detail.ShouldStartWith("Некорректный JSON в теле запроса: ");
        problem.Detail.ShouldContain("LineNumber");
    }

    [Fact]
    public async Task MissingBody_Returns400()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/jobs")
        {
            Content = new StringContent("", Encoding.UTF8, "application/json"),
        };

        var response = await _client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Detail.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task UnknownJob_Returns404()
    {
        foreach (var path in new[] { $"/api/jobs/{Guid.NewGuid():N}", $"/api/jobs/{Guid.NewGuid():N}/pdf", "/api/jobs/not-a-guid" })
        {
            var response = await _client.GetAsync(path, Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
            (await response.ReadProblemAsync()).Detail.ShouldBe("Задача не найдена");
        }
    }

    private async Task<Microsoft.AspNetCore.Mvc.ProblemDetails> PostExpecting400(System.Text.Json.Nodes.JsonObject body)
    {
        var response = await _client.PostAsJsonAsync("/api/jobs", body, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        var problem = await response.ReadProblemAsync();
        problem.Status.ShouldBe(400);
        return problem;
    }
}
