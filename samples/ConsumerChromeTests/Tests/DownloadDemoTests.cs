// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Follows a download link and checks both what lands on disk and what Chrome's own toolbar shows, the half a page-level tool can't see.
[Collection("Chrome")]
public sealed class DownloadDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    // The profile is seeded to download straight into its own folder with no prompt, so the click alone produces the file; the toolbar grows a download button.
    [Fact]
    public async Task ClickDownloadLink_WritesFile_AndToolbarShowsDownload()
    {
        var downloaded = Path.Combine(Chrome.DownloadsDir, "report.txt");

        await Browser.ClickAsync(Locator.ByAutomationId("download"));

        await Expect(() => Task.FromResult(File.Exists(downloaded))).ToSatisfyAsync(exists => exists, $"'{downloaded}' to be downloaded");
        await Expect(Locator.ByName("New download available")).ToBeVisibleAsync();
        Assert.Equal(await File.ReadAllTextAsync(Path.Combine(FixtureSite.SiteDir, "report.txt")), await File.ReadAllTextAsync(downloaded));
    }
}
