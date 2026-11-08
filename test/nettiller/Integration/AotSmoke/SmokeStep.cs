// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// One step of the smoke host: a name and the code that exercises one area of the libraries and prints what it found.
/// </summary>
/// <param name="Name">The name of the step.</param>
/// <param name="Run">The code of the step; it gets the application and the token that ends the run.</param>
internal sealed record SmokeStep(string Name, Func<SmokeHost, CancellationToken, Task> Run);
