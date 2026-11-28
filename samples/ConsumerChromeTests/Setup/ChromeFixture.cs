// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Testing.XUnit;

namespace ConsumerChromeTests;

// One isolated Chrome showing the fixture page, shared by a test class, as an AppFixture so tests get Expect() and failure screenshots.
public sealed class ChromeFixture : AppFixture
{
    private FixtureSite _site = null!;

    // The directory Chrome was told to use as its profile; tests that save files put them under it so teardown removes them.
    public string ProfileDir { get; private set; } = null!;

    // The fixture site's root address, e.g. http://localhost:51234/.
    public string Url => _site.Url;

    // The folder Chrome downloads and saves into by default, inside the profile.
    public string DownloadsDir => ChromeLauncher.DownloadsDir(ProfileDir);

    // Starts the local page server and launches Chrome on it in a fresh profile.
    protected override async Task<App> CreateAppAsync()
    {
        _site = new FixtureSite();
        ProfileDir = ChromeLauncher.CreateProfileDir();
        try
        {
            return await ChromeLauncher.LaunchAsync(ProfileDir, _site.Url);
        }
        catch
        {
            // AppFixture never receives an App that failed to launch, so its DisposeAsync can't clean these up.
            _site.Dispose();
            await ChromeLauncher.DeleteProfileAsync(ProfileDir);
            throw;
        }
    }

    // AppFixture has already killed Chrome's whole process tree, so only the server and profile are left.
    protected override async Task OnKilledAsync()
    {
        _site.Dispose();
        await ChromeLauncher.DeleteProfileAsync(ProfileDir);
    }
}
