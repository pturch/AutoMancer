// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Collections.Concurrent;
using AutoMancer.Cli.Tui;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace AutoMancer.Cli.Tests.Tui;

// A TUI terminal for tests: keys are queued by the test, every drawn frame is kept as plain text, and nothing touches the real console.
internal sealed class FakeTerminal : ITuiTerminal
{
    private readonly ConcurrentQueue<ConsoleKeyInfo> _keys = new();
    private volatile string _frame = "";
    private int _frames, _entered, _exited, _clears;
    private volatile int _width = 120, _height = 40;

    // Not a real ANSI terminal, so the alternate screen isn't used.
    public bool Ansi => false;

    // Unicode, so the pointer badge is the glyph one.
    public bool Unicode => true;

    // Starts with full colour, so a test can see the runner switch it off and on.
    public ColorSystem Colours { get; set; } = ColorSystem.TrueColor;

    // The size the TUI draws for; a test sets it to simulate a resize.
    public int Width { get => _width; set => _width = value; }
    public int Height { get => _height; set => _height = value; }

    // The latest frame as plain text, and how many were drawn.
    public string Frame => _frame;
    public int Frames => _frames;

    // How many times the TUI entered, left and cleared the screen.
    public int Entered => _entered;
    public int Exited => _exited;
    public int Clears => _clears;

    // Whether a queued key is waiting.
    public bool KeyAvailable => !_keys.IsEmpty;

    // Takes the next queued key.
    public ConsoleKeyInfo ReadKey() => _keys.TryDequeue(out var key) ? key : throw new InvalidOperationException("no key queued");

    // Queues a printable character as a key press.
    public void Press(char c) => _keys.Enqueue(new ConsoleKeyInfo(c, ConsoleKey.A, false, false, false));

    // Queues every character of the text as a key press.
    public void Type(string text)
    {
        foreach (var c in text)
            Press(c);
    }

    // Queues a non-character key such as Enter or an arrow.
    public void Press(ConsoleKey key) => _keys.Enqueue(new ConsoleKeyInfo(key == ConsoleKey.Enter ? '\r' : '\0', key, false, false, false));

    // Counts the entry.
    public void Enter() => Interlocked.Increment(ref _entered);

    // Counts the exit.
    public void Exit() => Interlocked.Increment(ref _exited);

    // Counts the blanking.
    public void Clear() => Interlocked.Increment(ref _clears);

    // Renders the frame to plain text in a console of the size it was built for.
    public void Draw(IRenderable view, int viewWidth, int viewHeight, int caretX, int caretY)
    {
        var writer = new StringWriter();
        // Without the default enrichers, since under CI (GITHUB_ACTIONS) Spectre turns colour codes back on whatever the settings say.
        var console = AnsiConsole.Create(new AnsiConsoleSettings { Ansi = AnsiSupport.No, ColorSystem = ColorSystemSupport.NoColors, Out = new AnsiConsoleOutput(writer), Interactive = InteractionSupport.No, Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false } });
        console.Profile.Width = viewWidth;
        console.Profile.Height = viewHeight;
        console.Profile.Capabilities.Unicode = true;
        console.Write(view);
        _frame = writer.ToString();
        Interlocked.Increment(ref _frames);
    }

    // Waits until the latest frame satisfies the condition, failing with that frame if it never does.
    public async Task<string> WaitForFrameAsync(Func<string, bool> condition, int seconds = 15)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition(Frame))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"The screen never showed what was expected. The last frame was:{Environment.NewLine}{Frame}");
            await Task.Delay(15);
        }
        return Frame;
    }

    // Waits until a condition on anything else holds, such as the colour system.
    public static async Task WaitUntilAsync(Func<bool> condition, int seconds = 15)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The condition never became true.");
            await Task.Delay(15);
        }
    }
}
