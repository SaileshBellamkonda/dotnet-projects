// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Tests for <see cref="OpaqueCodeMarkers"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpaqueCodeMarkersTests
{
	[Theory]
	[InlineData("using Process process = Process.Start(start)!;")]
	[InlineData("ProcessStartInfo start = new(program);")]
	[InlineData("builder.WithResourceMapping(path, target)")]
	[InlineData("new ImageFromDockerfileBuilder()")]
	[InlineData("await _container.CopyAsync(file, target);")]
	[InlineData("typeof(A).Assembly.GetExportedTypes()")]
	public void IsFound_CodeThatCoverageCannotFollow_IsTrue(string source) => Assert.True(OpaqueCodeMarkers.IsFound(source));

	[Theory]
	[InlineData("await stream.CopyToAsync(target);")]
	[InlineData("public TBuilder WithBindMount(string source) => this;")]
	public void IsFound_OrdinaryCode_IsFalse(string source) => Assert.False(OpaqueCodeMarkers.IsFound(source));
}
