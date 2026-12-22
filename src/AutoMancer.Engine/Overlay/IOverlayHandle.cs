// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace AutoMancer.Engine.Overlay;

// A running highlight frame that can be moved, hidden and closed from any thread; disposing it removes the frame.
public interface IOverlayHandle : IDisposable
{
    // Moves the frame around the rectangle (physical screen pixels), showing it if hidden.
    void Show(Rect rect);

    // Hides the frame without closing it.
    void Hide();
}
