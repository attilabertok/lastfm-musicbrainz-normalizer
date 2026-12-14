namespace LastFmNormalizer.Core.Tests.Integration;

public sealed class InventoryTests
{
    [Test]
    public async Task Fixture_distinguishes_row_coverage_from_unique_key_coverage_for_each_entity()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "scrobbles.json");
        var input = await InputLoader.ImportAsync(path);
        var inventory = Inventory.Create(input.Events);

        await Assert.That(inventory.Occurrences).IsEqualTo(3);
        await Assert.That(inventory.Artists.Rows).IsEqualTo(new RowCoverage(3, 2, 1, 0));
        await Assert.That(inventory.Artists.Keys).IsEqualTo(new KeyCoverage(1, 1, 0));
        await Assert.That(inventory.Albums.Rows).IsEqualTo(new RowCoverage(3, 3, 0, 0));
        await Assert.That(inventory.Albums.Keys).IsEqualTo(new KeyCoverage(1, 1, 0));
        await Assert.That(inventory.Tracks.Rows).IsEqualTo(new RowCoverage(3, 2, 1, 0));
        await Assert.That(inventory.Tracks.Keys).IsEqualTo(new KeyCoverage(2, 1, 0));
        await Assert.That(inventory.Tracks.DistinctValidMbids).IsEqualTo(1);
    }
}
