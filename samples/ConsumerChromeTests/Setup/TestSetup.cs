// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.CompilerServices;
using AutoMancer.Testing.XUnit;

namespace ConsumerChromeTests;

// Turns on failure screenshots once for the whole assembly, before any test runs.
internal static class TestSetup
{
    [ModuleInitializer]
    internal static void Configure() => AutoMancerTestOptions.CaptureScreenshotsOnFailure = true;
}
