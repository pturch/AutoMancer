// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using Spectre.Console;
using Spectre.Console.Rendering;

namespace AutoMancer.Cli.Tui;

// Everything the TUI needs from a terminal, so tests can drive keys and read frames without a real console.
internal interface ITuiTerminal
{
    // Whether the terminal understands ANSI escapes, which decides whether the alternate screen is used.
    bool Ansi { get; }

    // Whether the terminal can show Unicode box-drawing and the pointer glyph.
    bool Unicode { get; }

    // The colour support in use; setting it changes how the next frame is drawn.
    ColorSystem Colours { get; set; }

    // The terminal's current size in cells.
    int Width { get; }
    int Height { get; }

    // Whether a key is waiting to be read.
    bool KeyAvailable { get; }

    // Reads one waiting key without echoing it.
    ConsoleKeyInfo ReadKey();

    // Switches to the full-screen mode the TUI draws in.
    void Enter();

    // Puts the terminal back as it was before Enter.
    void Exit();

    // Blanks the screen.
    void Clear();

    // Draws one frame built for a viewWidth by viewHeight area and parks the cursor at the given cell.
    void Draw(IRenderable view, int viewWidth, int viewHeight, int caretX, int caretY);
}
