// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionSourceExtensionsTests
{
	[Fact]
	public async Task GetForStepAsync_UnknownName_IsRefused()
	{
		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(
			() => new Source(null).GetForStepAsync("crm", "Mail/Send", TestContext.Current.CancellationToken).AsTask());

		Assert.Equal(ConnectionFailureReason.UnknownConnection, exception.Reason);
		Assert.Equal("crm", exception.ConnectionName);
	}

	// A list refuses a step it does not name and a caller without a name. A guarded type without a list refuses a step that does not own it.
	[Theory]
	[InlineData("Mail/Send", null, "Http/Get")]
	[InlineData("Mail/Send", null, null)]
	[InlineData(null, "Ssh/", "Http/Get")]
	[InlineData(null, "Ssh/", null)]
	public async Task GetForStepAsync_RefusedStep_IsRefused(string? allowed, string? ownerPrefix, string? stepName)
	{
		Source source = new(Definition(allowed, ownerPrefix));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(
			() => source.GetForStepAsync("crm", stepName, TestContext.Current.CancellationToken).AsTask());

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, exception.Reason);
		Assert.Equal("crm", exception.ConnectionName);
	}

	[Theory]
	[InlineData(null, null, null)]
	[InlineData("Mail/Send", null, "Mail/Send")]
	[InlineData(null, "Ssh/", "Ssh/Run")]
	[InlineData("Http/Get", "Ssh/", "Http/Get")]
	public async Task GetForStepAsync_AllowedStep_GetsTheDefinition(string? allowed, string? ownerPrefix, string? stepName)
	{
		ConnectionDefinition definition = Definition(allowed, ownerPrefix);

		Assert.Same(definition, await new Source(definition).GetForStepAsync("crm", stepName, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task GetForStepAsync_PassesTheNameAndTheTokenToTheSource()
	{
		using CancellationTokenSource cancellation = new();
		Source source = new(Definition(null, null));

		_ = await source.GetForStepAsync("crm", null, cancellation.Token);

		Assert.Equal(("crm", cancellation.Token), source.Asked);
	}

	private static ConnectionDefinition Definition(string? allowed, string? ownerPrefix) => new()
	{
		Name = "crm",
		Type = "http",
		AllowedSteps = allowed is null ? [] : [allowed],
		OwnerStepPrefixes = ownerPrefix is null ? [] : [ownerPrefix],
	};

	private sealed class Source(ConnectionDefinition? definition) : IConnectionSource
	{
		public (string Name, CancellationToken Token) Asked { get; private set; }

		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		{
			Asked = (name, cancellationToken);
			return ValueTask.FromResult(definition);
		}
	}
}
