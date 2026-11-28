// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
namespace ConsumerChromeTests;

// Groups every test class in this sample into one sequential collection, since each drives a real Chrome window and the desktop has one foreground.
[CollectionDefinition("Chrome", DisableParallelization = true)]
public sealed class ChromeCollection { }
