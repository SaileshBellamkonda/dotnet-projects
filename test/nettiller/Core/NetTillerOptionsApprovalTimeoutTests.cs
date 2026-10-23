// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerOptions.ApprovalTimeout"/>: its default, the rule of <see cref="NetTillerOptionsValidator"/> for it, and its binding from configuration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsApprovalTimeoutTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		// The baseline is valid without addressing any device.
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the approval timeout defaults to 30 seconds and that positive values up to int.MaxValue milliseconds are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithApprovalTimeouts_AcceptsThePositiveRange()
	{
		// Act & Assert
		Assert.Equal(TimeSpan.FromSeconds(30), new NetTillerOptions().ApprovalTimeout);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(o => o.ApprovalTimeout = TimeSpan.FromMilliseconds(1)).Succeeded);
		Assert.True(Validate(o => o.ApprovalTimeout = TimeSpan.FromMinutes(5)).Succeeded);
		Assert.True(Validate(o => o.ApprovalTimeout = TimeSpan.FromMilliseconds(int.MaxValue)).Succeeded);
	}

	/// <summary>
	/// Verifies that a zero, negative, infinite or oversized approval timeout is rejected and named in the failure, prefixed with a keyed domain: an approval must always be bounded, because a hook that never answers denies.
	/// </summary>
	/// <param name="milliseconds">The invalid timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(-5000)]
	[InlineData((long)int.MaxValue + 1)]
	public void Validate_WithInvalidApprovalTimeout_Fails(long milliseconds)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(o => o.ApprovalTimeout = TimeSpan.FromMilliseconds(milliseconds));
		ValidateOptionsResult keyed = Validate(o => o.ApprovalTimeout = TimeSpan.FromMilliseconds(milliseconds), "lab");

		// Assert
		string failure = Assert.Single(FailuresOf(unkeyed));
		Assert.StartsWith("ApprovalTimeout must be positive", failure, StringComparison.Ordinal);
		Assert.StartsWith("[lab] ApprovalTimeout", Assert.Single(FailuresOf(keyed)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an infinite approval timeout is rejected, since a wait that never ends cannot fail closed.
	/// </summary>
	[Fact]
	public void Validate_WithAnInfiniteApprovalTimeout_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.ApprovalTimeout = Timeout.InfiniteTimeSpan);

		// Assert
		Assert.StartsWith("ApprovalTimeout must be positive", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the approval timeout binds from configuration like its sibling timeouts, and keeps the default for a key that is not set.
	/// </summary>
	[Fact]
	public void ApprovalTimeout_BindsFromConfiguration()
	{
		// Arrange
		ServiceCollection bound = new();
		_ = bound.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:ApprovalTimeout"] = "00:00:12" }).Build());
		_ = bound.AddNetTiller("NetTiller");
		ServiceCollection unbound = new();
		_ = unbound.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Port"] = "2222" }).Build());
		_ = unbound.AddNetTiller("NetTiller");
		using ServiceProvider boundProvider = bound.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
		using ServiceProvider unboundProvider = unbound.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

		// Act
		NetTillerOptions fromKey = boundProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerOptions fromDefault = unboundProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(12), fromKey.ApprovalTimeout);
		Assert.Equal(TimeSpan.FromSeconds(30), fromDefault.ApprovalTimeout);
	}
}
