// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Text.Json;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Launches an isolated Chrome (its own user-data-dir, so it never hands off to a Chrome the developer already has open) and wraps it as an App, entirely through AutoMancer's public API.
internal static class ChromeLauncher
{
    // Creates a fresh throwaway profile whose download and Save As folder is its "downloads" subfolder, so tests never write to the real Downloads; delete it with DeleteProfileAsync.
    internal static string CreateProfileDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ConsumerChromeTests", Guid.NewGuid().ToString("N"));
        var downloads = DownloadsDir(dir);
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(Path.Combine(dir, "Default"));
        var preferences = new { download = new { default_directory = downloads, prompt_for_download = false }, savefile = new { default_directory = downloads } };
        File.WriteAllText(Path.Combine(dir, "Default", "Preferences"), JsonSerializer.Serialize(preferences));
        return dir;
    }

    // The folder under profileDir that Chrome downloads and saves into.
    internal static string DownloadsDir(string profileDir) => Path.Combine(profileDir, "downloads");

    // Launches Chrome on url in the isolated profile, waits for its own new window, then waits for the address bar so the UI Automation tree is built before any input is sent.
    internal static async Task<App> LaunchAsync(string profileDir, string url, CancellationToken ct = default)
    {
        // --force-renderer-accessibility, like VS Code's editor.accessibilitySupport, builds the page's accessibility tree up front instead of waiting for a screen reader Chrome never sees.
        var arguments = $"--new-window --user-data-dir=\"{profileDir}\" --no-first-run --no-default-browser-check --force-renderer-accessibility {url}";

        var app = await App.LaunchAsync(
            FindChromeExe(),
            new AppOptions { Arguments = arguments, LaunchTimeoutMs = 30_000, ImplicitWaitMs = 15_000, PollIntervalMs = 300, KillEntireProcessTree = true },
            windowMatch: new WindowMatchOptions { RequireNewWindow = true },
            ct: ct);

        try
        {
            await app.FindAsync(Locator.ByName("Address and search bar"), ct);
        }
        catch
        {
            // The caller never gets an App to clean up if this warmup fails, so the process is ours to kill.
            await app.KillAsync();
            await app.DisposeAsync();
            throw;
        }
        return app;
    }

    // Best-effort deletes the profile once Chrome has exited, retrying briefly while its helper processes release their file locks.
    internal static async Task DeleteProfileAsync(string profileDir)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try { Directory.Delete(profileDir, recursive: true); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 4)
                {
                    Console.Error.WriteLine($"Warning: could not delete profile directory '{profileDir}': {ex.Message}");
                    return;
                }
                // Nothing signals when a helper process releases its lock, so retrying is the only option.
                await Task.Delay(500);
            }
        }
    }

    // Checks the install locations the official installer uses: machine-wide under Program Files, per-user under LocalAppData.
    private static string FindChromeExe()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe"),
        ];
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException("Google Chrome was not found at any known install location. Install it from https://www.google.com/chrome to run this suite.");
    }
}
