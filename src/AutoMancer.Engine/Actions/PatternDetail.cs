// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
namespace AutoMancer.Engine.Actions;

// One UIA control pattern an element supports and its current values, e.g. Toggle with ToggleState=On.
public readonly record struct PatternDetail(string Name, IReadOnlyList<KeyValuePair<string, object>> Values);
