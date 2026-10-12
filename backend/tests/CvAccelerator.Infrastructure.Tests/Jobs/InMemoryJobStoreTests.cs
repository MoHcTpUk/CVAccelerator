using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Infrastructure.Jobs;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CvAccelerator.Infrastructure.Tests.Jobs;

public sealed class InMemoryJobStoreTests
{
    private static readonly AdaptationRequest Request = new("vacancy", new CvDocument(), "claude", "sonnet");

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 12, 10, 0, 0, TimeSpan.Zero));
    private readonly InMemoryJobStore _store;

    public InMemoryJobStoreTests()
    {
        _store = new InMemoryJobStore(Options.Create(new JobsOptions { Ttl = TimeSpan.FromHours(2) }), _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateGetUpdate()
    {
        var snapshot = NewSnapshot();
        await _store.CreateAsync(snapshot, Request, Ct);

        (await _store.GetAsync(snapshot.Id, Ct)).ShouldBe(snapshot);
        (await _store.GetRequestAsync(snapshot.Id, Ct)).ShouldBeSameAs(Request);

        var updated = await _store.UpdateAsync(snapshot.Id, s => s with { Status = JobStatus.Running }, Ct);

        updated.Status.ShouldBe(JobStatus.Running);
        (await _store.GetAsync(snapshot.Id, Ct))!.Status.ShouldBe(JobStatus.Running);
    }

    [Fact]
    public async Task Get_Unknown_ReturnsNull()
    {
        (await _store.GetAsync(JobId.New(), Ct)).ShouldBeNull();
        (await _store.GetRequestAsync(JobId.New(), Ct)).ShouldBeNull();
        (await _store.GetPdfAsync(JobId.New(), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Create_Duplicate_Throws()
    {
        var snapshot = NewSnapshot();
        await _store.CreateAsync(snapshot, Request, Ct);

        await Should.ThrowAsync<InvalidOperationException>(() => _store.CreateAsync(snapshot, Request, Ct));
    }

    [Fact]
    public async Task Update_Unknown_ThrowsKeyNotFound() =>
        await Should.ThrowAsync<KeyNotFoundException>(() => _store.UpdateAsync(JobId.New(), s => s, Ct));

    [Fact]
    public async Task ParallelUpdates_AreNotLost()
    {
        var snapshot = NewSnapshot() with { Steps = [] };
        await _store.CreateAsync(snapshot, Request, Ct);

        await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() => _store.UpdateAsync(
            snapshot.Id,
            s => s with { Steps = [.. s.Steps, new JobStepSnapshot($"s{i}", JobStepStatus.Pending, null, null, null)] },
            Ct), Ct)));

        var result = await _store.GetAsync(snapshot.Id, Ct);
        result!.Steps.Count.ShouldBe(100);
        result.Steps.Select(s => s.Name).Distinct().Count().ShouldBe(100);
    }

    [Fact]
    public async Task Pdf_SaveAndGet()
    {
        var snapshot = NewSnapshot();
        await _store.CreateAsync(snapshot, Request, Ct);

        (await _store.GetPdfAsync(snapshot.Id, Ct)).ShouldBeNull();
        await _store.SavePdfAsync(snapshot.Id, [0x25, 0x50, 0x44, 0x46], Ct);

        (await _store.GetPdfAsync(snapshot.Id, Ct)).ShouldBe(new byte[] { 0x25, 0x50, 0x44, 0x46 });
    }

    [Fact]
    public async Task Ttl_EvictsOnlyFinishedJobsOlderThanTtl()
    {
        var finished = NewSnapshot() with { Status = JobStatus.Succeeded, FinishedAt = _time.GetUtcNow() };
        var failed = NewSnapshot() with { Status = JobStatus.Failed, FinishedAt = _time.GetUtcNow().AddMinutes(30) };
        var running = NewSnapshot() with { Status = JobStatus.Running, StartedAt = _time.GetUtcNow() };
        await _store.CreateAsync(finished, Request, Ct);
        await _store.CreateAsync(failed, Request, Ct);
        await _store.CreateAsync(running, Request, Ct);

        _time.Advance(TimeSpan.FromHours(2));
        _store.EvictExpired().ShouldBe(0);

        _time.Advance(TimeSpan.FromMinutes(1));

        // Expired but not yet evicted: already invisible.
        (await _store.GetAsync(finished.Id, Ct)).ShouldBeNull();
        (await _store.GetRequestAsync(finished.Id, Ct)).ShouldBeNull();
        (await _store.GetPdfAsync(finished.Id, Ct)).ShouldBeNull();

        _store.EvictExpired().ShouldBe(1);

        (await _store.GetAsync(failed.Id, Ct)).ShouldNotBeNull();
        (await _store.GetAsync(running.Id, Ct)).ShouldNotBeNull();

        _time.Advance(TimeSpan.FromDays(1));
        _store.EvictExpired().ShouldBe(1);
        (await _store.GetAsync(running.Id, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Ttl_ExpiresAbandonedReview()
    {
        var awaiting = NewSnapshot() with { Status = JobStatus.AwaitingReview, ReviewRequestedAt = _time.GetUtcNow() };
        await _store.CreateAsync(awaiting, Request, Ct);
        await _store.SaveProposedCvAsync(awaiting.Id, new CvDocument(), Ct);

        _time.Advance(TimeSpan.FromHours(2));
        (await _store.GetProposedCvAsync(awaiting.Id, Ct)).ShouldNotBeNull();

        _time.Advance(TimeSpan.FromMinutes(1));
        (await _store.GetAsync(awaiting.Id, Ct)).ShouldBeNull();
        _store.EvictExpired().ShouldBe(1);
    }

    private JobSnapshot NewSnapshot() =>
        JobSnapshot.CreateQueued(JobId.New(), Request, ["adapt", "render-latex", "export-pdf"], _time.GetUtcNow());
}
