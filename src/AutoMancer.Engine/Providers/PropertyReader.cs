// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using System.Windows.Automation;
using AutoMancer.Engine.Core;

namespace AutoMancer.Engine.Providers;

// Reads one live element's properties one at a time, so a property the provider fails leaves only that one at its fallback; after a UIA timeout the rest are skipped, since a hung provider would make each one wait it out too.
internal sealed class PropertyReader
{
    // UIA_E_TIMEOUT: UIA3 raises it as a COMException carrying this code, UIA2 as a TimeoutException, whose HResult is the same code.
    private const int UiaTimeout = unchecked((int)0x80131505);

    // True once a read has timed out, so the reads after it were skipped.
    public bool TimedOut { get; private set; }

    // True when ex is a UIA call that ran out of time, which says nothing about whether the element is there.
    public static bool IsTimeout(Exception ex) => ex.HResult == UiaTimeout;

    // Wraps every match that can still be read, skipping the rest; rethrows the first timeout only when that leaves nothing, since the match may be in what was skipped.
    public static List<ElementHandle> WrapReadable<T>(IEnumerable<T> matches, Func<T, ElementHandle?> wrap, List<Exception> timeouts)
    {
        var results = new List<ElementHandle>();
        foreach (var match in matches)
        {
            try
            {
                var wrapped = wrap(match);
                if (wrapped is not null)
                    results.Add(wrapped);
            }
            catch (Exception ex) when (IsTimeout(ex))
            {
                timeouts.Add(ex);
            }
        }

        if (results.Count == 0 && timeouts.Count > 0)
            throw timeouts[0];
        return results;
    }

    // Returns read(), or fallback if the provider fails it or an earlier read timed out.
    public T Read<T>(Func<T> read, T fallback)
    {
        if (TimedOut)
            return fallback;
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ElementNotAvailableException or TimeoutException)
        {
            TimedOut = IsTimeout(ex);
            return fallback;
        }
    }
}
