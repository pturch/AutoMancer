// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.CommandLine;
using System.Runtime.InteropServices;
using System.Text.Json;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;

namespace AutoMancer.Cli.Commands;

// A point with a window but nothing resolvable in it; reported like any other missing element.
internal sealed class NothingAtPointException(int x, int y) : CliCheckException("element_not_found", $"No element at {x},{y}.");

// CLI command: find one element, by locator or by screen point, and print its properties.
internal static class FindCommand
{
    // Builds the 'find' sub-command with its arguments, options, and handler.
    internal static Command Build()
    {
        var locatorOpts = new LocatorOptions(required: false);
        var pointOpts   = new PointOptions();
        var detailsOpt  = new Option<bool>("--details") { Description = "Also read the element's current value and control-pattern state." };
        var suggestOpt  = new Option<bool>("--suggest") { Description = "Also suggest the most stable locator for the element; reads the whole tree." };

        var command = new Command("find", "Find one element, by --by/--value or --at, and print its properties.");
        locatorOpts.AddTo(command);
        pointOpts.AddTo(command);
        command.Add(detailsOpt);
        command.Add(suggestOpt);
        command.SetAction((pr, token) => CliSession.RunAsync(pr, token, async ct =>
        {
            // Step 1: parse and validate every option before touching any app.
            var by         = pr.GetValue(locatorOpts.By);
            var value      = pr.GetValue(locatorOpts.Value);
            var scopeBy    = pr.GetValue(locatorOpts.Scope.By);
            var scopeValue = pr.GetValue(locatorOpts.Scope.Value);
            var details    = pr.GetValue(detailsOpt);
            var suggest    = pr.GetValue(suggestOpt);
            if (pr.GetValue(pointOpts.At) is not null && (by ?? value ?? scopeBy ?? scopeValue) is not null)
                throw new ArgumentException("--at names the element itself; drop --by/--value and --within-by/--within-value.");
            var point  = pointOpts.Parse(pr);
            var target = locatorOpts.Parse(pr);
            if (point is null && target is null)
                throw new ArgumentException("Give either --by and --value, or --at.");

            // Step 2: resolve the element; a point attaches only if a deeper read asks for it, with no wait since the element was just there.
            App? app = null;
            ElementHandle el;
            if (point is { } at)
            {
                var window = PointOptions.WindowAt(at);
                el = await Screen.ElementFromPointAsync(at.X, at.Y, ct) ?? throw new NothingAtPointException(at.X, at.Y);
                if (details || suggest)
                    app = await CliSession.AttachAsync(window, ct, implicitWaitMs: 0);
            }
            else
            {
                app = await CliSession.AttachAsync(CliSession.ResolveTarget(pr), ct);
                el = await target!.FindAsync(app, ct);
            }
            await using var owned = app;

            // Step 3: build the text and JSON views, including the locator that was used and a runtime-id one that works while the element lives.
            var text = new List<string> { DetailFormatter.Block(ElementDetail.From(el)) };
            var data = new Dictionary<string, object?>
            {
                ["name"] = el.Name, ["automationId"] = el.AutomationId, ["controlType"] = el.ControlType, ["className"] = el.ClassName,
                ["resolvedVia"] = el.ResolvedVia, ["id"] = el.Id, ["rect"] = el.BoundingRect, ["isEnabled"] = el.IsEnabled, ["isOffscreen"] = el.IsOffscreen,
                ["locator"] = by is null ? null : new { by = by.ToLowerInvariant(), value },
                ["scope"] = scopeBy is null ? null : new { by = scopeBy.ToLowerInvariant(), value = scopeValue },
                ["runtimeLocator"] = new { by = "runtime", value = el.Id },
            };
            if (point is { } shown)
                data["at"] = new { x = shown.X, y = shown.Y };

            // Step 4: the opt-in reads; an element that can't be re-read is reported as such and never turns a successful find into a failure.
            if (details)
            {
                try
                {
                    var runtime  = Locator.ByRuntimeId(el.Id);
                    var current  = await app!.GetValueAsync(runtime, ct);
                    var patterns = await app.GetPatternDetailsAsync(runtime, ct);
                    var properties = await app.GetPropertiesAsync(runtime, ct);
                    text.Add(DetailFormatter.Details(current, patterns, properties: properties));
                    data["properties"] = properties;
                    data["value"] = current;
                    data["patterns"] = patterns.Select(p => new { name = p.Name, values = p.Values.ToDictionary(v => JsonNamingPolicy.CamelCase.ConvertName(v.Key), v => v.Value) });
                }
                catch (Exception ex) when (ex is ElementNotFoundError or StaleElementError or COMException or TimeoutException)
                {
                    text.Add($"Value:        {DetailFormatter.Unavailable}{Environment.NewLine}Pattern:      {DetailFormatter.Unavailable}");
                    data["unavailable"] = "element could not be re-read";
                }
            }
            if (suggest)
            {
                try
                {
                    var suggestion = await app!.SuggestLocatorAsync(el, ct);
                    text.Add(DetailFormatter.Suggested(suggestion));
                    data["suggested"] = suggestion is null ? null : new { by = DetailFormatter.StrategyName(suggestion.Locator.Strategy), value = suggestion.Locator.Value, isStable = suggestion.IsStable };
                }
                catch (Exception ex) when (ex is ElementNotFoundError or StaleElementError)
                {
                    text.Add($"Suggested:    {DetailFormatter.Unavailable}");
                    data["unavailable"] = "element could not be re-read";
                }
                // The element itself was found, so a slow app only costs the suggestion.
                catch (TimeoutException)
                {
                    text.Add("Suggested:    (unavailable: the search timed out)");
                    data["unavailable"] = "the search for a suggestion timed out";
                }
            }
            return new CliResult(string.Join(Environment.NewLine, text), data);
        }));
        return command;
    }

    // Parses an optional --by/--value pair: null when both are absent, ArgumentException when only one is given.
    internal static Locator? ParseOptionalLocator(string? by, string? value, string byName = "--by", string valueName = "--value")
    {
        if (by is null && value is null)
            return null;
        if (by is null || value is null)
            throw new ArgumentException($"{byName} and {valueName} must be given together.");
        return ParseLocator(by, value);
    }

    // Converts a strategy name + value string into a Locator; throws ArgumentException for unknown strategies.
    internal static Locator ParseLocator(string by, string value) => value.Length == 0
        ? throw new ArgumentException("A locator value can't be empty; an unset variable would match an arbitrary element.")
        : ParseStrategy(by, value);

    // Maps the strategy name, or the property's full name for id, class, control and runtime, to a locator; split out so the empty-value check above runs first.
    private static Locator ParseStrategy(string by, string value) => by.ToLowerInvariant() switch
    {
        "name"    => Locator.ByName(value),
        "id" or "automationid"      => Locator.ByAutomationId(value),
        "class" or "classname"      => Locator.ByClassName(value),
        "control" or "controltype"  => Locator.ByControlType(value),
        "path"    => Locator.ByPath(value),
        "runtime" or "runtimeid"    => Locator.ByRuntimeId(value),
        "xpath"   => Locator.ByXPath(value),
        _         => throw new ArgumentException(
                         $"Unknown strategy '{by}'. Valid: name, id (AutomationId), class (ClassName), control (ControlType), path, runtime, xpath"),
    };
}
