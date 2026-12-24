// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace AutoMancer.Engine.Errors;

// Thrown by ElementResolver.WaitUntilGoneAsync when the implicit wait expires before every provider's search finishes without finding the element.
public sealed class ElementStillPresentError : Exception
{
    public Locator Locator { get; }
    public int ElapsedMs { get; }

    // True when the last search timed out without finding the element, so it may already be gone; false when it was really still there.
    public bool SearchTimedOut { get; init; }

    // Thrown by ElementResolver after the implicit wait expires with the element still found, or its absence never confirmed; hint, if given, is appended to explain a likely cause.
    public ElementStillPresentError(Locator locator, int elapsedMs, string? hint = null)
        : base($"Element still present: {locator.Strategy}={locator.Value} after {elapsedMs}ms{(hint is null ? "" : $". {hint}")}")
    {
        Locator = locator;
        ElapsedMs = elapsedMs;
    }
}
