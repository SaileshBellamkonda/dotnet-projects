// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>A refused container that could not be removed is named.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DockerLeftContainerTest
{
	/// <summary>The failure of the removal is told with the refusal.</summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task TheRefusalNamesTheContainerThatStayed()
	{
		FakeCliRunner runner = new(
			FakeCliRunner.Success("{\"Server\":{\"Os\":\"linux\"}}\n"),
			new(0, Encoding.UTF8.GetBytes("id\n"), Encoding.UTF8.GetBytes("WARNING: PIDs limit discarded.\n")),
			new(1, ReadOnlyMemory<byte>.Empty, Encoding.UTF8.GetBytes("Error response from daemon: busy\n")));

		RuntimeSettingNotSupportedException failure = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(
			() => new DockerRuntime(runner).Containers.CreateAsync(
				new() { Image = "alpine", HostConfig = new() { PidsLimit = 7 } }, TestContext.Current.CancellationToken));

		Assert.Equal("id", failure.LeftContainerId);
		Assert.Contains("'id' could not be removed", failure.Message, StringComparison.Ordinal);
	}
}
