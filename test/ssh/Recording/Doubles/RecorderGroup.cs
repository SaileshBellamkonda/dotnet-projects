// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording.Doubles;

/// <summary>
/// The tests of the recorder. One measures what the process allocates, so they run while no other test does.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit takes a collection definition only from a public class.")]
public sealed class RecorderGroup
{
	public const string NAME = "Recorder";
}
