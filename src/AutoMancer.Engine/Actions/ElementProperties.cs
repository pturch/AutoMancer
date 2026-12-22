// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
namespace AutoMancer.Engine.Actions;

// The identity, focus and flag properties an inspector shows for one element, plus every control pattern it supports; a null field means the provider doesn't report it.
public readonly record struct ElementProperties(
    int? ProcessId, long? WindowHandle, string? FrameworkId, string? LocalizedControlType,
    bool? HasKeyboardFocus, bool? IsKeyboardFocusable, string? AccessKey, string? AcceleratorKey,
    string? HelpText, string? ItemStatus, bool? IsPassword, bool? IsContentElement, bool? IsControlElement,
    string? Orientation, IReadOnlyList<string> SupportedPatterns);
