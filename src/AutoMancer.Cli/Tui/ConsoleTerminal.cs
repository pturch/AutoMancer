// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using Spectre.Console;
using Spectre.Console.Rendering;

namespace AutoMancer.Cli.Tui;

// The real console as a TUI terminal: the alternate screen, key reads and Spectre output.
internal sealed class ConsoleTerminal : ITuiTerminal
{
    private bool _treatAsInput;

    // Whether the console understands ANSI escapes.
    public bool Ansi => AnsiConsole.Profile.Capabilities.Ansi;

    // Whether the console can show Unicode.
    public bool Unicode => AnsiConsole.Profile.Capabilities.Unicode;

    // The colour support Spectre draws with.
    public ColorSystem Colours
    {
        get => AnsiConsole.Profile.Capabilities.ColorSystem;
        set => AnsiConsole.Profile.Capabilities.ColorSystem = value;
    }

    // The console window's width in cells.
    public int Width => Console.WindowWidth;

    // The console window's height in cells.
    public int Height => Console.WindowHeight;

    // Whether a key is waiting.
    public bool KeyAvailable => Console.KeyAvailable;

    // Reads one key without echoing it.
    public ConsoleKeyInfo ReadKey() => Console.ReadKey(true);

    // Enters the alternate screen and takes Ctrl+C as a key.
    public void Enter()
    {
        _treatAsInput = Console.TreatControlCAsInput;
        Console.TreatControlCAsInput = true;
        if (Ansi)
            Console.Out.Write("\u001b[?1049h");
        Console.Clear();
    }

    // Leaves the alternate screen (or clears a console without one), shows the cursor and gives Ctrl+C back.
    public void Exit()
    {
        if (Ansi)
            Console.Out.Write("\u001b[?1049l");
        else
            Console.Clear();
        Console.CursorVisible = true;
        Console.TreatControlCAsInput = _treatAsInput;
    }

    // Blanks the console.
    public void Clear() => Console.Clear();

    // Draws the frame with the cursor hidden so it doesn't flicker across the screen, then parks it where a screen reader or magnifier should look.
    public void Draw(IRenderable view, int viewWidth, int viewHeight, int caretX, int caretY)
    {
        AnsiConsole.Profile.Width = viewWidth;
        AnsiConsole.Profile.Height = viewHeight;
        Console.CursorVisible = false;
        Console.SetCursorPosition(0, 0);
        AnsiConsole.Write(view);
        Console.SetCursorPosition(Math.Clamp(caretX, 0, Math.Max(Width - 1, 0)), Math.Clamp(caretY, 0, Math.Max(Height - 1, 0)));
        Console.CursorVisible = true;
    }
}
