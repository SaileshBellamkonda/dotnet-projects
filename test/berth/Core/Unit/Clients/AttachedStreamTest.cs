#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Models;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace GoldBull.Berth.Tests.Clients;

/// <summary>
/// Covers the end of the copying of a container's output.
/// </summary>
public sealed class AttachedStreamTest
{
	/// <summary>
	/// Draining after a stop waits for a long rest of the output.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Draining disposes the instance.")]
	public async Task DrainWaitsForSlowOutput()
	{
		using CancellationTokenSource cancellation = new();
		Task copy = Task.Delay(TimeSpan.FromSeconds(3), cancellation.Token);

		await new AttachedStream(copy, cancellation, "id", NullLogger.Instance).DrainAsync();

		Assert.True(copy.IsCompletedSuccessfully);
	}

	[Theory]
	[InlineData("running", false)]
	[InlineData("paused", false)]
	[InlineData("exited", true)]
	[InlineData("dead", true)]
	public void OutputIsAwaitedToItsEndOfAContainerThatRunsNoMore(string status, bool ended)
		=> Assert.Equal(ended, AttachedStream.HasEnded(new State { Status = status }));
}
