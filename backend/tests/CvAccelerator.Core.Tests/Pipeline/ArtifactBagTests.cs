using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Core.Tests.Pipeline;

public sealed class ArtifactBagTests
{
    [Fact]
    public void SetThenGet_ReturnsValue()
    {
        var bag = new ArtifactBag();
        var cv = new CvDocument();

        bag.Set(ArtifactKeys.AdaptedCv, cv);

        bag.Get(ArtifactKeys.AdaptedCv).ShouldBeSameAs(cv);
        bag.Contains(ArtifactKeys.AdaptedCv).ShouldBeTrue();
        bag.Contains(ArtifactKeys.Pdf).ShouldBeFalse();
    }

    [Fact]
    public void TryGet_ReturnsWhetherValueExists()
    {
        var bag = new ArtifactBag();
        bag.Set(ArtifactKeys.Pdf, [1, 2, 3]);

        bag.TryGet(ArtifactKeys.Pdf, out var pdf).ShouldBeTrue();
        pdf.ShouldBe(new byte[] { 1, 2, 3 });
        bag.TryGet(ArtifactKeys.AdaptedCv, out var cv).ShouldBeFalse();
        cv.ShouldBeNull();
    }

    [Fact]
    public void Set_OverwritesValue()
    {
        var bag = new ArtifactBag();
        bag.Set(ArtifactKeys.Pdf, [1]);
        bag.Set(ArtifactKeys.Pdf, [2]);

        bag.Get(ArtifactKeys.Pdf).ShouldBe(new byte[] { 2 });
    }

    [Fact]
    public void Get_MissingKey_ThrowsWithKeyName()
    {
        var bag = new ArtifactBag();

        var ex = Should.Throw<InvalidOperationException>(() => bag.Get(ArtifactKeys.AdaptedCv));

        ex.Message.ShouldContain("adapted-cv");
    }

    [Fact]
    public void Keys_AreEqualByName()
    {
        ArtifactKey a = new ArtifactKey<string>("latex");
        ArtifactKey b = new ArtifactKey<string>("latex");

        a.ShouldBe(b);
        (a == b).ShouldBeTrue();
        a.GetHashCode().ShouldBe(b.GetHashCode());
        a.ShouldNotBe(ArtifactKeys.Pdf);
        ArtifactKeys.Pdf.ValueType.ShouldBe(typeof(byte[]));
    }
}
