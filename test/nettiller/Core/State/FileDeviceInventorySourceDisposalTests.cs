// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of what a consumer of <see cref="FileDeviceInventorySource"/> sees when it leaves the listing before the end (the loop breaks, or a token is cancelled, which disposes the enumerator while entries are left): the entries
/// it took are the first ones of the file, a cancellation stops the listing at the next step whichever of the two tokens it was, and the source stays usable.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileDeviceInventorySourceDisposalTests : IDisposable
{
	private const string JSON_FLEET = """[{"name":"edge-1","host":"10.0.0.1"},{"name":"edge-2","host":"10.0.0.2"},{"name":"edge-3","host":"10.0.0.3"}]""";

	private const string CSV_FLEET = "name,host\r\nedge-1,10.0.0.1\r\nedge-2,10.0.0.2\r\nedge-3,10.0.0.3\r\n";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private readonly TempDirectory _temp = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Root => _temp.Combine("inventory");

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private FileDeviceInventorySource NewSource(string fileName, string content)
	{
		_ = _temp.WriteFile(Path.Combine("inventory", fileName), _utf8.GetBytes(content));
		return new FileDeviceInventorySource(new DeviceInventoryFileOptions { Root = Root, Path = fileName });
	}

	/// <summary>
	/// Verifies that a consumer which leaves the loop early takes the first entries in the order of the file, raises nothing, and that the next listing of the source starts again and gives every entry, in either format.
	/// </summary>
	/// <param name="fileName">The name of the file, which decides the format.</param>
	/// <param name="content">The content of the file: three devices.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("fleet.json", JSON_FLEET)]
	[InlineData("fleet.csv", CSV_FLEET)]
	public async Task ListAsync_WhenTheConsumerStopsEarly_TakesTheFirstEntries_AndTheNextListingIsWhole(string fileName, string content)
	{
		// Arrange
		FileDeviceInventorySource source = NewSource(fileName, content);
		List<string> taken = [];

		// Act
		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			taken.Add(entry.Name);
			if (taken.Count == 2)
			{
				break;
			}
		}

		List<string> again = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			again.Add(entry.Name);
		}

		// Assert
		Assert.Equal(["edge-1", "edge-2"], taken);
		Assert.Equal(["edge-1", "edge-2", "edge-3"], again);
	}

	/// <summary>
	/// Verifies that a token given to the call and a different token given to the enumerator, both live, list the whole file.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WithATokenOnTheCallAndADifferentTokenOnTheEnumerator_ListsTheWholeFileWhileNeitherIsCancelled()
	{
		// Arrange
		FileDeviceInventorySource source = NewSource("fleet.json", JSON_FLEET);
		using CancellationTokenSource callSource = new();
		using CancellationTokenSource enumeratorSource = new();
		List<string> all = [];

		// Act
		await foreach (DeviceInventoryEntry entry in source.ListAsync(callSource.Token).WithCancellation(enumeratorSource.Token))
		{
			all.Add(entry.Name);
		}

		// Assert
		Assert.Equal(["edge-1", "edge-2", "edge-3"], all);
	}

	/// <summary>
	/// Verifies that cancelling the token of the call between two entries stops the listing at the next step, although the token of the enumerator is still live.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenTheTokenOfTheCallIsCancelledBetweenTwoEntries_StopsAtTheNextStep()
	{
		// Arrange
		FileDeviceInventorySource source = NewSource("fleet.json", JSON_FLEET);
		using CancellationTokenSource callSource = new();
		using CancellationTokenSource enumeratorSource = new();
		List<string> seen = [];

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in source.ListAsync(callSource.Token).WithCancellation(enumeratorSource.Token))
			{
				seen.Add(entry.Name);
				await callSource.CancelAsync();
			}
		});

		// Assert
		Assert.Equal(["edge-1"], seen);
	}

	/// <summary>
	/// Verifies that cancelling the token of the enumerator between two entries stops the listing at the next step, although the token of the call is still live.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenTheTokenOfTheEnumeratorIsCancelledBetweenTwoEntries_StopsAtTheNextStep()
	{
		// Arrange
		FileDeviceInventorySource source = NewSource("fleet.json", JSON_FLEET);
		using CancellationTokenSource callSource = new();
		using CancellationTokenSource enumeratorSource = new();
		List<string> seen = [];

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in source.ListAsync(callSource.Token).WithCancellation(enumeratorSource.Token))
			{
				seen.Add(entry.Name);
				await enumeratorSource.CancelAsync();
			}
		});

		// Assert
		Assert.Equal(["edge-1"], seen);
	}
}
