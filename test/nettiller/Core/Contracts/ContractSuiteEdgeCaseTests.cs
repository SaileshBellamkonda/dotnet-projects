// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of what the inventory source and secret decoder suites say about implementations that are broken in ways their own suites do not cover: a source or a decoder without a name, a listing that throws although the
/// source can list, a single entry, a value that only starts like the right one and a known secret that is empty.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractSuiteEdgeCaseTests
{
	private const string SOURCE_NAME = "Name_OfTheSource_IsInsideTheGrammarOfNames";

	private const string LISTS = "ListAsync_OfTheSource_GivesTheEntriesInTheOrderOfTheSource";

	private const string CANCELLED = "ListAsync_WithACancelledToken_EndsWithACancellation";

	private const string SCHEME = "Scheme_OfTheDecoder_IsInsideTheGrammarOfSchemes";

	private const string KNOWN = "DecodeAsync_OfAKnownReference_ReturnsTheValueExactly";

	private const string FAILING = "DecodeAsync_WhenTheInfrastructureFails_NamesNeitherTheReferenceNorTheValue";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a listing that throws after some entries, although the harness says the source can list, fails the scenario and counts them.
	/// </summary>
	/// <param name="listed">The entries handed over before the failure.</param>
	/// <param name="counted">How the message counts them.</param>
	[Theory]
	[InlineData(0, "0 entries")]
	[InlineData(1, "1 entry")]
	public async Task ListingScenario_OnASourceThatThrows_CountsWhatItHandedOver(int listed, string counted)
	{
		// Arrange
		await using InventoryHarness harness = new(new InventorySource("source", listed, fails: true));

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => DeviceInventorySourceContractScenarios.Find(LISTS).RunAsync(harness, Ct));

		// Assert
		Assert.Contains($"ListAsync threw IOException for a source that the harness lists with {counted}", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a source that ignores a cancelled token and lists one entry is told that it handed over one entry.
	/// </summary>
	[Fact]
	public async Task CancelledScenario_OnASourceOfOneEntryThatIgnoresTheToken_CountsOneEntry()
	{
		// Arrange
		await using InventoryHarness harness = new(new InventorySource("source", 1, fails: false));

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => DeviceInventorySourceContractScenarios.Find(CANCELLED).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("handed over 1 entry and ended without a cancellation", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a source without a name is not a name of a source.
	/// </summary>
	[Fact]
	public async Task NameScenario_OnASourceWithoutAName_Fails()
	{
		// Arrange
		await using InventoryHarness harness = new(new InventorySource(null!, 1, fails: false));

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => DeviceInventorySourceContractScenarios.Find(SOURCE_NAME).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("is not a name of a source", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a decoder without a scheme is outside the grammar of schemes.
	/// </summary>
	[Fact]
	public async Task SchemeScenario_OnADecoderWithoutAScheme_Fails()
	{
		// Arrange
		await using DecoderHarness harness = new(new Decoder(null!, "value-abcd", failure: null), "value-abcd");

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SecretDecoderContractScenarios.Find(SCHEME).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("is not inside the grammar of schemes", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a value that is the known one with more characters after it differs from it.
	/// </summary>
	[Fact]
	public async Task KnownScenario_OnADecoderThatAppendsToTheValue_Fails()
	{
		// Arrange
		await using DecoderHarness harness = new(new Decoder("vault", "value-abcd-more", failure: null), "value-abcd");

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SecretDecoderContractScenarios.Find(KNOWN).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("(expected length 10, actual length 15)", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an empty known secret is not looked for in the message of a failure, where the empty text would always be found.
	/// </summary>
	[Fact]
	public async Task FailingScenario_WithAnEmptyKnownSecret_Passes()
	{
		// Arrange
		await using DecoderHarness harness = new(new Decoder("vault", string.Empty, new IOException("the vault cannot be reached")), string.Empty);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => SecretDecoderContractScenarios.Find(FAILING).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	private sealed class InventorySource(string name, int listed, bool fails) : IDeviceInventorySource
	{
		public string Name => name;

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.Yield();
			for (int index = 0; index < listed; index++)
			{
				yield return new DeviceInventoryEntry { Name = "dc-core-1", Host = "device.example.com" };
			}

			if (fails)
			{
				throw new IOException("the inventory cannot be read");
			}
		}
	}

	private sealed class InventoryHarness(InventorySource source) : IDeviceInventorySourceContractHarness
	{
		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = false };

		public IDeviceInventorySource Source => source;

		public IReadOnlyList<DeviceInventoryEntry> Entries { get; } = [new DeviceInventoryEntry { Name = "dc-core-1", Host = "device.example.com" }];

		public IReadOnlyList<string> Sensitive { get; } = [];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) => ValueTask.FromResult<IDeviceInventorySource>(source);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Decoder(string scheme, string value, Exception? failure) : ISecretDecoder
	{
		public string Scheme => scheme;

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) =>
			failure is null ? ValueTask.FromResult<string?>(value) : ValueTask.FromException<string?>(failure);
	}

	private sealed class DecoderHarness(Decoder decoder, string known) : ISecretDecoderContractHarness
	{
		private readonly Decoder _failing = decoder;

		public SecretDecoderContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public ISecretDecoder Decoder => _failing;

		public IReadOnlyList<KnownSecret> Known { get; } = [new("ref-alpha-0001", known)];

		public IReadOnlyList<string> Unknown { get; } = [];

		public ValueTask<ISecretDecoder> CreateDecoderWithFailingInfrastructureAsync(CancellationToken cancellationToken) => ValueTask.FromResult<ISecretDecoder>(_failing);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
