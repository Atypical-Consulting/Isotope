namespace Isotope.Tests;

public class SmokeTests
{
    [Test]
    public async Task Ok_records_are_equal()
        => await Assert.That(new Ok()).IsEqualTo(new Ok());
}
