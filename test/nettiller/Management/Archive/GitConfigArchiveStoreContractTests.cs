// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Runs <see cref="ConfigArchiveStoreContractScenarios"/> against the Git store over a real <c>git</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitConfigArchiveStoreContractTests
{
	[Theory]
	[MemberData(nameof(ConfigArchiveStoreContractTests.Scenarios), MemberType = typeof(ConfigArchiveStoreContractTests))]
	public async Task RunAsync_OfTheGitStore_Passes(string scenario)
	{
		// Arrange
		await using Harness harness = new();

		// Act and Assert
		await ConfigArchiveStoreContractScenarios.Find(scenario).RunAsync(harness, TestContext.Current.CancellationToken);
	}

	private sealed class Harness : IConfigArchiveStoreContractHarness
	{
		private const int CAP = 1024;

		private readonly GitStoreSandbox _sandbox = new();

		public Harness() => Store = _sandbox.CreateStore(maxTextChars: CAP);

		public IConfigArchiveStore Store { get; }

		public int MaxTextChars => CAP;

		// The form of a commit id, which no commit of an empty archive has.
		public string UnknownVersionId => "0123456789abcdef0123456789abcdef01234567";

		public ValueTask DisposeAsync()
		{
			_sandbox.Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
