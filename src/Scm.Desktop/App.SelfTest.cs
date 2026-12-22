using System.IO;
using Scm.Core;

namespace Scm.Desktop;
public partial class App
{
    void PrepareSelfTestFixtures(bool light)
    {
        Pref.Dark = !light;
        Pref.Save(SettingsFile);
        var images = Path.Combine(DataDir, "SearchCollision012", "FixtureImages");
        Directory.CreateDirectory(images);
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABAAAAAYCAIAAAB8wupbAAAAHUlEQVR4nGPUyKtgIAUwkaR6VMOohlENoxpI1gAASQcBPnXU1KoAAAAASUVORK5CYII=");
        File.WriteAllBytes(Path.Combine(images, "001.png"), png);
        File.WriteAllBytes(Path.Combine(images, "002.webp"), Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvD8AFAAdQ1SKWuf+BiOh/AAA="));
        var fixtures = Enumerable.Range(0, 125).Select(i => new CatalogueItem { PrimaryTitle = $"Fixture {i:D3}", AlternativeTitles = [new($"作品 {i:D3}", ["Original", "Japanese"])], Creator = i % 2 == 0 ? "Artist A" : "Artist B", Type = i % 3 == 0 ? "Manga" : "Game", Date = $"{2020 + i % 5}-01-01", Tags = new() { "Test" } }).ToList();
        fixtures[0].Developer = "Developer A";
        fixtures[0].Circle = "Publisher A";
        var testArtwork = Path.Combine(images, "002.webp");
        Pref.Profiles[Preferences.ProfileKey("Creator", "Artist A")] = new PartyProfile
        {
            Portrait = testArtwork
        };
        Pref.Profiles[Preferences.ProfileKey("Developer", "Developer A")] = new PartyProfile
        {
            SmallLogo = testArtwork,
            FullLogo = testArtwork
        };
        Pref.Profiles[Preferences.ProfileKey("Circle", "Publisher A")] = new PartyProfile
        {
            SmallLogo = testArtwork,
            FullLogo = testArtwork
        };
        foreach (var artProfile in Pref.Profiles.Values)
            CollectArtwork(artProfile);
        CommitCatalogue(Array.Empty<CatalogueItem>(), Pref, "Fixture credit profiles");
        fixtures[0].Cover = Path.Combine(images, "002.webp");
        fixtures[0].Previews.Add(Path.Combine(images, "002.webp"));
        fixtures[0].Editions.Add(new Edition { Folder = images });
        CollectArtwork(fixtures[0]);
        Db.SaveMany(fixtures);
    }
}
